// Vitabench: the windows, and the command line (vitabench-cli.exe --help).
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

class Gauge : Control {
    public string Title = ""; int free, total;
    public Gauge() { DoubleBuffered = true; Height = 38; Dock = DockStyle.Fill; }
    public void Set(int freeKb, int totalKb) { free = freeKb; total = totalKb; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; var bar = new Rectangle(0, 20, Width - 1, 12);
        double f = total > 0 ? Math.Max(0, Math.Min(1.0, (double)(total - free) / total)) : 0;
        string v = total > 0 ? free / 1024 + L.T(" MB free of ", " Mo libres sur ") + total / 1024 : L.T("not known yet", "pas encore connu");
        g.DrawString(Title, Font, Brushes.Black, 0, 1);
        g.DrawString(v, Font, Brushes.DimGray, Width - g.MeasureString(v, Font).Width - 1, 1);
        g.FillRectangle(Brushes.Gainsboro, bar);
        using (var b = new SolidBrush(f >= 0.97 ? Color.Firebrick : f >= 0.85 ? Color.DarkOrange : Color.SteelBlue)) g.FillRectangle(b, bar.X, bar.Y, (int)(bar.Width * f), bar.Height);
    }
}

class Choice { public string Text, Path; public override string ToString() { return Text; } }

// Finds Vita3K, checks it, offers to prepare it. Changes nothing without a click.
class SetupForm : Form {
    readonly TextBox exe = new TextBox { Dock = DockStyle.Fill };
    readonly ComboBox language = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    readonly TextBox checks = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, BackColor = Color.White, ScrollBars = ScrollBars.Vertical };
    readonly Button copy = new Button { AutoSize = true }, fix = new Button { AutoSize = true };
    static Button Make(string text, EventHandler click) { var b = new Button { Text = text, AutoSize = true }; b.Click += click; return b; }
    public SetupForm() {
        Text = "Vitabench - " + L.T("Setup", "Réglages"); Font = new Font("Segoe UI", 9f); ClientSize = new Size(700, 460); MinimumSize = new Size(560, 420); StartPosition = FormStartPosition.CenterParent;
        var s = Program.Settings();
        var all = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
        var where = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        where.Controls.Add(Make(L.T("Browse...", "Parcourir..."), delegate { using (var d = new OpenFileDialog { Filter = "Vita3K.exe|Vita3K.exe" }) if (d.ShowDialog(this) == DialogResult.OK) exe.Text = d.FileName; }));
        where.Controls.Add(Make(L.T("Search this PC", "Chercher sur ce PC"), delegate { Find(); }));
        copy.Text = L.T("Make a copy for tests (recommended)", "Faire une copie pour les tests (conseillé)"); fix.Text = L.T("Correct this Vita3K", "Corriger ce Vita3K");
        copy.Click += delegate { Do(() => { exe.Text = Vita3K.PrivateCopy(exe.Text, Program.Root); }); };
        fix.Click += delegate { Do(() => Vita3K.Fix(exe.Text, "")); };
        var act = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill }; act.Controls.AddRange(new Control[] { copy, fix });
        language.Items.AddRange(new object[] { L.T("Language of Windows", "Langue de Windows"), "English", "Français" });
        string l = s.Get("vitabench", "language", ""); language.SelectedIndex = l == "en" ? 1 : l == "fr" ? 2 : 0;
        var low = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        low.Controls.AddRange(new Control[] { language, Make(L.T("Save", "Enregistrer"), delegate { Save(); }), Make(L.T("Cancel", "Annuler"), delegate { Close(); }) });
        Func<string, Label> say = t => new Label { Text = t, AutoSize = true, MaximumSize = new Size(660, 0), Margin = new Padding(3, 8, 3, 4) };
        all.Controls.AddRange(new Control[] { say(L.T("Where is Vita3K.exe? Vitabench does not come with it: download it from vita3k.org. Checked with version ", "Où est Vita3K.exe ? Vitabench ne le fournit pas : le télécharger sur vita3k.org. Vérifié avec la version ") + Vita3K.Tested + "."), exe, where,
            checks, say(L.T("The copy goes in the vita3k folder of Vitabench; yours stays untouched. Correcting keeps the old settings beside the new ones.", "La copie va dans le dossier vita3k de Vitabench ; le vôtre reste intact. La correction garde les anciens réglages à côté des nouveaux.")), act, low });
        for (int i = 0; i < 7; i++) all.RowStyles.Add(i == 3 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
        Controls.Add(all);
        exe.TextChanged += delegate { Look(); };
        exe.Text = s.Get("vita3k", "exe", ""); Look();
        Shown += delegate { if (exe.Text == "") Find(); };
    }
    void Find() {
        Cursor = Cursors.WaitCursor; var found = Vita3K.Search(Program.Root); Cursor = Cursors.Default;
        if (found.Count > 0) exe.Text = found[0];
        if (found.Count > 1) checks.AppendText("\r\n\r\n" + L.T("Others found:", "Autres trouvés :") + "\r\n" + string.Join("\r\n", found.Skip(1)));
        if (found.Count == 0) checks.Text = L.T("No Vita3K.exe found in the usual places.", "Aucun Vita3K.exe trouvé aux endroits habituels.");
    }
    void Look() {
        var r = Vita3K.Look(exe.Text, "", Program.Root); bool there = File.Exists(exe.Text);
        checks.Text = string.Join("\r\n", r.Select(c => (c.Ok ? "\u2713  " : "\u2717  ") + c.Text));
        copy.Enabled = there && !Directory.Exists(Path.Combine(Program.Root, "vita3k")); fix.Enabled = there && r.Any(c => !c.Ok);
    }
    void Do(Action a) {
        Cursor = Cursors.WaitCursor;
        try { a(); Look(); } catch (Exception e) { MessageBox.Show(this, e.Message, "Vitabench", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        Cursor = Cursors.Default;
    }
    void Save() {
        Do(() => { Program.Change("vita3k", "exe", exe.Text.Trim()); Program.Change("vitabench", "language", language.SelectedIndex == 1 ? "en" : language.SelectedIndex == 2 ? "fr" : ""); DialogResult = DialogResult.OK; });
    }
}

class CompareForm : Form {
    public CompareForm() {
        Text = "Vitabench - " + L.T("Compare two runs", "Comparer deux essais"); Font = new Font("Segoe UI", 9f); ClientSize = new Size(860, 600); StartPosition = FormStartPosition.CenterParent;
        var a = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 400 }; var b = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 400 };
        var text = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Font = new Font("Consolas", 9f), BackColor = Color.White };
        var top = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(6) }; top.Controls.AddRange(new Control[] { a, b });
        Controls.Add(text); Controls.Add(top);
        foreach (string f in Program.Runs()) { a.Items.Add(Path.GetFileName(f)); b.Items.Add(Path.GetFileName(f)); }
        EventHandler show = delegate { if (a.SelectedIndex >= 0 && b.SelectedIndex >= 0) try { text.Text = Report.Compare(Path.Combine(Program.Reports, a.Text), Path.Combine(Program.Reports, b.Text)); } catch (Exception e) { text.Text = e.Message; } };
        a.SelectedIndexChanged += show; b.SelectedIndexChanged += show;
        if (a.Items.Count < 2) { text.Text = L.T("Two finished runs are needed.", "Il faut deux essais terminés."); return; }
        a.SelectedIndex = 1; b.SelectedIndex = 0; // the last but one, then the last
    }
}

class MainForm : Form {
    readonly ComboBox program = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 }, run = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    readonly Button browse = new Button(), profile = new Button(), go = new Button(), stop = new Button { Enabled = false }, page = new Button { Enabled = false }, compare = new Button(), setup = new Button();
    readonly CheckBox card = new CheckBox { Checked = true, AutoSize = true }, self = new CheckBox { AutoSize = true };
    readonly Label stage = new Label { AutoSize = false, Height = 22, Dock = DockStyle.Fill };
    readonly Gauge main = new Gauge(), video = new Gauge(), gmain = new Gauge(), gvideo = new Gauge();
    readonly TextBox text = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new Font("Consolas", 9f), BackColor = Color.White };
    readonly PictureBox picture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black };
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 400 };
    Bench bench; Options opt; int shown, pictures; string last;

    public MainForm() {
        Text = "Vitabench"; Font = new Font("Segoe UI", 9f); ClientSize = new Size(1000, 700); MinimumSize = new Size(780, 540); AllowDrop = true;
        var low = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(900, 400), SplitterDistance = 540 }; low.Panel1.Controls.Add(text); low.Panel2.Controls.Add(picture);
        var top = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(8, 8, 8, 0) }; top.Controls.AddRange(new Control[] { program, run, browse, profile });
        var opts = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(8, 0, 8, 0) }; opts.Controls.AddRange(new Control[] { go, stop, page, compare, setup, card, self });
        foreach (var b in new[] { browse, profile, go, stop, page, compare, setup }) { b.AutoSize = true; b.MinimumSize = new Size(86, 28); }
        var gauges = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true, Padding = new Padding(8, 0, 8, 0) };
        for (int i = 0; i < 2; i++) gauges.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        gauges.Controls.AddRange(new Control[] { main, video, gmain, gvideo });
        stage.Margin = new Padding(11, 4, 11, 0); stage.Font = new Font(Font, FontStyle.Bold);
        var all = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 }; all.Controls.AddRange(new Control[] { top, opts, stage, gauges, low });
        for (int i = 0; i < 4; i++) all.RowStyles.Add(new RowStyle(SizeType.AutoSize)); all.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(all);
        program.SelectedIndexChanged += delegate {
            string f = Chosen; run.Items.Clear(); run.Items.Add(L.T("(default run)", "(essai par défaut)"));
            profile.Enabled = f != null && !f.EndsWith(".ini");
            if (f != null && f.EndsWith(".ini")) try { foreach (string r in new Ini(f).Runs) run.Items.Add(r); } catch (Exception e) { stage.Text = e.Message; }
            run.SelectedIndex = 0; run.Enabled = run.Items.Count > 1;
        };
        browse.Click += delegate { using (var d = new OpenFileDialog { Filter = L.T("Vita program", "Programme Vita") + " (*.vpk)|*.vpk" }) if (d.ShowDialog(this) == DialogResult.OK) Add(d.FileName); };
        profile.Click += delegate { NewProfileFor(Chosen); };
        go.Click += delegate { Launch(); }; stop.Click += delegate { bench.Stop(); };
        page.Click += delegate { Process.Start(last); }; compare.Click += delegate { using (var f = new CompareForm()) f.ShowDialog(this); };
        setup.Click += delegate { Setup(); };
        DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        DragDrop += (s, e) => Add(((string[])e.Data.GetData(DataFormats.FileDrop))[0]);
        timer.Tick += delegate { Tick(); };
        FormClosing += delegate { if (bench != null) { bench.Stop(); bench.Finish(); } };
        Shown += delegate { if (!Program.Ready()) Setup(); };
        Words(); Fill(null);
    }
    string Chosen { get { var c = program.SelectedItem as Choice; return c == null ? null : c.Path; } }
    void Words() {
        browse.Text = L.T("Open a .vpk...", "Ouvrir un .vpk..."); profile.Text = L.T("Make a profile", "Créer un profil");
        go.Text = L.T("Start", "Lancer"); stop.Text = L.T("Stop", "Arrêter"); page.Text = L.T("Full report", "Rapport complet"); compare.Text = L.T("Compare...", "Comparer..."); setup.Text = L.T("Setup...", "Réglages...");
        card.Text = L.T("Slow memory card, as on the console", "Carte mémoire lente, comme sur la console"); self.Text = L.T("Self-test (breaks the rules on purpose)", "Auto-test (enfreint les règles exprès)");
        main.Title = L.T("Main memory", "Mémoire principale"); video.Title = L.T("Video memory", "Mémoire vidéo"); gmain.Title = L.T("Graphics pool, main", "Réserve graphique principale"); gvideo.Title = L.T("Graphics pool, video", "Réserve graphique vidéo");
        stage.Text = L.T("Ready. Drop a .vpk here, or choose a profile.", "Prêt. Déposer un .vpk ici, ou choisir un profil.");
        foreach (Control c in new Control[] { main, video, gmain, gvideo }) c.Invalidate();
    }
    void Setup() { using (var f = new SetupForm()) if (f.ShowDialog(this) == DialogResult.OK) { Program.Settings(); Words(); } }
    void Fill(string choose) {
        var vpks = program.Items.Cast<Choice>().Where(c => !c.Path.EndsWith(".ini")).ToList(); program.Items.Clear();
        foreach (var c in vpks) program.Items.Add(c);
        if (Directory.Exists(Program.Profiles)) foreach (string f in Directory.GetFiles(Program.Profiles, "*.ini")) program.Items.Add(new Choice { Text = Path.GetFileNameWithoutExtension(f), Path = f });
        var pick = program.Items.Cast<Choice>().FirstOrDefault(c => c.Path == choose);
        if (pick != null) program.SelectedItem = pick; else if (program.Items.Count > 0) program.SelectedIndex = 0;
    }
    void Add(string path) { // a .vpk, or a build folder
        try {
            var v = Vpk.Open(path); var c = program.Items.Cast<Choice>().FirstOrDefault(x => x.Path == v.FilePath);
            if (c == null) program.Items.Insert(0, c = new Choice { Text = Path.GetFileName(v.FilePath) + " (" + v.TitleId + ")", Path = v.FilePath });
            program.SelectedItem = c; stage.Text = L.T("Ready: ", "Prêt : ") + v.Title;
        } catch (Exception e) { stage.Text = e.Message; }
    }
    void NewProfileFor(string vpk) {
        try {
            var v = Vpk.Open(vpk); string log = bench != null && bench.Program != null && bench.Program.FilePath == vpk && bench.Logs.Count > 0 ? bench.Logs[0] : "";
            string f = NewProfile.Write(Program.Profiles, Path.GetFileNameWithoutExtension(vpk), v, log);
            Fill(f); Process.Start("notepad.exe", "\"" + f + "\""); stage.Text = L.T("Profile made: ", "Profil créé : ") + Path.GetFileName(f);
        } catch (Exception e) { stage.Text = e.Message; }
    }
    void Launch() {
        if (Chosen == null) { stage.Text = L.T("Open a .vpk first.", "Ouvrir d'abord un .vpk."); return; }
        opt = new Options { Delays = card.Checked, SelfTest = self.Checked }; var b = new Bench();
        try { b.Start(Program.Load(Chosen, run.SelectedIndex <= 0 ? "" : (string)run.SelectedItem), Program.Settings(), opt, Program.Root); }
        catch (Exception e) { stage.Text = text.Text = e.Message; return; }
        bench = b; shown = pictures = 0; text.Clear(); go.Enabled = page.Enabled = setup.Enabled = false; stop.Enabled = true; timer.Start();
    }
    void Tick() {
        bool over = !bench.Running;
        if (over) bench.Finish(); else bench.Poll();
        stage.Text = (bench.Reached.Count > 0 ? bench.Reached[bench.Reached.Count - 1].Key : bench.LayerSeen ? L.T("running", "en cours") : L.T("starting", "démarrage")) + "   " + bench.Seconds.ToString("0") + " s" + (bench.Limits.Count > 0 ? L.T("   limits exceeded: ", "   limites dépassées : ") + bench.Limits.Count : "");
        main.Set(bench.Int("main_kb"), bench.Int("start.main_kb")); video.Set(bench.Int("cdram_kb"), bench.Int("start.cdram_kb"));
        gmain.Set(bench.Int("gpu_main_kb"), bench.Max("gpu_main_kb")); gvideo.Set(bench.Int("gpu_cdram_kb"), bench.Max("gpu_cdram_kb"));
        var t = new StringBuilder(); for (; shown < bench.Events.Count; shown++) { string e = bench.Events[shown]; int at = e.IndexOf(" s  ") + 4; t.AppendLine(e.Substring(0, at) + Report.What(e.Substring(at))); } if (t.Length > 0) text.AppendText(t.ToString());
        if (bench.Pictures.Count > pictures) { pictures = bench.Pictures.Count; using (var s = new MemoryStream(File.ReadAllBytes(bench.Pictures[pictures - 1]))) using (var i = Image.FromStream(s)) { var old = picture.Image; picture.Image = new Bitmap(i); if (old != null) old.Dispose(); } }
        if (!over) return;
        timer.Stop(); stop.Enabled = false; go.Enabled = setup.Enabled = true;
        try { last = Report.Save(bench, opt); page.Enabled = true; text.Text = Report.Text(bench, opt); stage.Text = L.T("Done. ", "Terminé. ") + Report.Verdict(bench, opt); }
        catch (Exception e) { stage.Text = e.Message; }
    }
}

static class Program {
    public static readonly string Root = Path.GetDirectoryName(Path.GetFullPath(Application.ExecutablePath));
    public static readonly string Reports = Path.Combine(Root, "reports"), Profiles = Path.Combine(Root, "profiles");
    static string settingsFile = Path.Combine(Root, "settings.ini");
    public static Ini Settings() {
        var s = new Ini(File.Exists(settingsFile) ? settingsFile : null); string l = s.Get("vitabench", "language", "");
        L.French = l == "" ? L.Windows : l == "fr";
        return s;
    }
    public static bool Ready() { return File.Exists(Settings().Get("vita3k", "exe", "")); }
    public static void Change(string section, string key, string value) { Ini.Change(settingsFile, section, key, value); }
    public static List<string> Runs() { return Directory.Exists(Reports) ? Directory.GetDirectories(Reports).Where(d => File.Exists(Path.Combine(d, "result.json"))).OrderByDescending(d => d).ToList() : new List<string>(); }
    // A profile by name or by file, a .vpk, or a build folder.
    public static Profile Load(string what, string run) {
        var s = Settings(); string named = Path.Combine(Profiles, what.EndsWith(".ini") ? what : what + ".ini");
        if (what.EndsWith(".ini") && File.Exists(what)) return new Profile(Path.GetFullPath(what), run, s);
        if (File.Exists(named)) return new Profile(named, run, s);
        if (what.EndsWith(".ini") || (!File.Exists(what) && !Directory.Exists(what) && !what.EndsWith(".vpk"))) throw new SetupError(L.T("No such profile, .vpk or folder: ", "Ni profil, ni .vpk, ni dossier de ce nom : ") + what);
        if (run != "") throw new SetupError(L.T("--run needs a profile.", "--run demande un profil."));
        return new Profile(Vpk.Open(what), s);
    }
    static string ReportFolder(string s) { return Directory.Exists(s) ? s : Path.Combine(Reports, s); }

    static string Help { get { return L.T(@"vitabench-cli PROGRAM [--run RUN] [--seconds 60]
  PROGRAM          a .vpk, a build folder, or the name of a profile
  --main-kb N      main memory at start, instead of the profile's
  --pictures N     one picture every N seconds, 0 for none
  --no-delays      memory card at the PC's speed
  --selftest       break every rule on purpose
  --settings FILE  other settings than settings.ini
  --json           print result.json instead of the summary
vitabench-cli --compare [A B]              two runs side by side, the last two without A B
vitabench-cli --new-profile NAME PROGRAM   writes profiles\NAME.ini
vitabench-cli --setup [Vita3K.exe] [--copy | --fix]
                   finds and checks Vita3K; --copy makes one for tests only, --fix
                   corrects its settings and keeps the old ones
Exit code: 0 no limit reached, 1 limit exceeded, 2 setup problem, 3 crash or stop,
4 did not get as far as expected, 5 differs from the console's values.",
@"vitabench-cli PROGRAMME [--run ESSAI] [--seconds 60]
  PROGRAMME        un .vpk, un dossier de compilation, ou le nom d'un profil
  --main-kb N      mémoire principale au départ, au lieu de celle du profil
  --pictures N     une image toutes les N secondes, 0 pour aucune
  --no-delays      carte mémoire à la vitesse du PC
  --selftest       enfreint toutes les règles exprès
  --settings F     autres réglages que settings.ini
  --json           affiche result.json au lieu du résumé
vitabench-cli --compare [A B]              deux essais côte à côte, les deux derniers sans A B
vitabench-cli --new-profile NOM PROGRAMME  écrit profiles\NOM.ini
vitabench-cli --setup [Vita3K.exe] [--copy | --fix]
                   trouve et contrôle Vita3K ; --copy en fait un pour les tests, --fix
                   corrige ses réglages et garde les anciens
Code de sortie : 0 aucune limite atteinte, 1 limite dépassée, 2 réglage, 3 plantage ou
arrêt, 4 pas allé aussi loin que prévu, 5 différent des valeurs de la console."); } }

    static int Setup(string exe, bool copy, bool fix) {
        if (exe == null) exe = Settings().Get("vita3k", "exe", "");
        if (!File.Exists(exe)) { var found = Vita3K.Search(Root); foreach (string f in found) Console.WriteLine(f); exe = found.FirstOrDefault(); }
        if (exe == null) throw new SetupError(L.T("No Vita3K.exe found. Download it from vita3k.org, then: vitabench-cli --setup path\\Vita3K.exe", "Aucun Vita3K.exe trouvé. Le télécharger sur vita3k.org, puis : vitabench-cli --setup chemin\\Vita3K.exe"));
        exe = Path.GetFullPath(exe);
        if (copy) exe = Vita3K.PrivateCopy(exe, Root); else if (fix) Vita3K.Fix(exe, "");
        var checks = Vita3K.Look(exe, "", Root);
        Console.WriteLine(exe); foreach (var c in checks) Console.WriteLine((c.Ok ? "  ok  " : "  NO  ") + c.Text);
        Change("vita3k", "exe", exe);
        if (checks.All(c => c.Ok)) return 0;
        Console.WriteLine(L.T("Add --copy (recommended) or --fix to correct the settings.", "Ajouter --copy (conseillé) ou --fix pour corriger les réglages."));
        return 2;
    }

    [STAThread] static int Main(string[] a) {
        if (a.Length == 0) {
            Settings(); Application.EnableVisualStyles(); Application.Run(new MainForm()); return 0;
        }
        string run = "", mode = ""; int seconds = 60; bool json = false, copy = false, fix = false; var o = new Options(); var names = new List<string>();
        try {
            Console.OutputEncoding = new UTF8Encoding(false); Settings();
            for (int i = 0; i < a.Length; i++) {
                Func<string> next = () => { if (++i >= a.Length) throw new SetupError(L.T("A value is missing after ", "Il manque une valeur après ") + a[i - 1]); return a[i]; };
                Func<int> number = () => { int n; string s = next(); if (!int.TryParse(s, out n) || n < 0) throw new SetupError(a[i - 1] + L.T(": not a number: ", " : pas un nombre : ") + s); return n; };
                switch (a[i]) {
                    case "--profile": names.Add(next()); break;
                    case "--run": run = next(); break;
                    case "--seconds": seconds = number(); break;
                    case "--main-kb": o.MainKb = number(); break;
                    case "--pictures": o.Pictures = number(); break;
                    case "--no-delays": o.Delays = false; break;
                    case "--selftest": o.SelfTest = true; break;
                    case "--settings": settingsFile = Path.GetFullPath(next()); if (!File.Exists(settingsFile)) throw new SetupError(L.T("Settings not found: ", "Réglages introuvables : ") + settingsFile); Settings(); break;
                    case "--json": json = true; break;
                    case "--copy": copy = true; break;
                    case "--fix": fix = true; break;
                    case "--compare": case "--new-profile": case "--setup": mode = a[i]; break;
                    case "--help": case "-h": case "/?": Settings(); Console.WriteLine(Help); return 0;
                    default: if (a[i].StartsWith("-")) throw new SetupError(L.T("Unknown option: ", "Option inconnue : ") + a[i] + "\n" + Help); names.Add(a[i]); break;
                }
            }
            if (mode == "--setup") return Setup(names.FirstOrDefault(), copy, fix);
            if (mode == "--compare") {
                if (names.Count == 0) names = Runs().Take(2).Reverse().ToList();
                if (names.Count != 2) throw new SetupError(L.T("Two finished runs are needed.", "Il faut deux essais terminés."));
                Console.Write(Report.Compare(ReportFolder(names[0]), ReportFolder(names[1]))); return 0;
            }
            if (mode == "--new-profile") {
                if (names.Count != 2) throw new SetupError("vitabench-cli --new-profile " + L.T("NAME PROGRAM", "NOM PROGRAMME"));
                Console.WriteLine(NewProfile.Write(Profiles, names[0], Vpk.Open(names[1]), "")); return 0;
            }
            if (names.Count != 1) throw new SetupError(Help);
            var bench = new Bench(); bench.Start(Load(names[0], run), Settings(), o, Root);
            Console.CancelKeyPress += (s, e) => { e.Cancel = true; bench.Stop(); }; // Ctrl+C still gives a report
            while (bench.Running && bench.Seconds < seconds) { Thread.Sleep(300); bench.Poll(); }
            if (bench.Running) bench.Stop();
            bench.Finish();
            string page = Report.Save(bench, o); int code = bench.Code(o.SelfTest);
            if (json) { Console.Write(File.ReadAllText(Path.Combine(bench.Folder, "result.json"))); return code; }
            Console.WriteLine(Report.Verdict(bench, o)); foreach (var f in Report.Findings(bench, o).Take(10)) Console.WriteLine("* " + f.What + (f.Count > 1 ? " (x" + f.Count + ")" : ""));
            Console.WriteLine(page);
            return code;
        } catch (Exception e) { Console.Error.WriteLine(e is SetupError || e is IOException || e is UnauthorizedAccessException ? e.Message : e.ToString()); return 2; }
    }
}
