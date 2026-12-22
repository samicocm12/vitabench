// Vitabench: starts Vita3K on a program with the layer in it, and reads what the
// layer and the program say. C# 5 on purpose: built by the compiler in Windows.
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

class Options {
    public int MainKb = -1;      // -1: the profile's
    public bool Delays = true, SelfTest;
    public int Pictures = -1;    // seconds between two pictures, -1: the profile's
}

// The same limit met several times is one line with a count.
class Limit { public double Time; public string Kind, Text; public int Count = 1; }
class Sample { public double Time; public int Main, Video, Heap, PoolMain, PoolVideo; }

class Bench {
    public readonly List<Limit> Limits = new List<Limit>();
    public readonly List<Sample> Memory = new List<Sample>(); // once a second
    public readonly List<string> Logs = new List<string>();   // text files the program wrote
    public readonly List<string> Events = new List<string>(), Missing = new List<string>(), Pictures = new List<string>(), Journal = new List<string>(), Warnings = new List<string>();
    public readonly Dictionary<string, string> State = new Dictionary<string, string>(); // last STATE line, and START under "start."
    public readonly Dictionary<string, double> Values = new Dictionary<string, double>(); // [measures]
    public readonly List<KeyValuePair<double, double>> Counted = new List<KeyValuePair<double, double>>(); // the measure used by [time]
    public readonly List<KeyValuePair<string, double>> Reached = new List<KeyValuePair<string, double>>(); // [steps]
    public string Crash = "", Stopped = "", LastLine = "", SelfTest = "", Mode = "", Version = "", Folder;
    public bool Asked, EndedAlone; // stopped by us, or by itself
    public string ExitCode = ""; DateTime left; string closing, crashed; bool finished, inVita3K;
    public double Length;
    public Vpk Program;
    public DateTime Started;
    public int MainKb; public bool Delays;
    public Profile Game;
    readonly ConcurrentQueue<string> output = new ConcurrentQueue<string>();
    readonly Dictionary<string, string> lastJournal = new Dictionary<string, string>();
    List<Pattern> steps, measures, stops, journal;
    readonly List<string[]> modules = new List<string[]>();
    readonly List<uint[]> segments = new List<uint[]>(); // of the program itself: loaded from, to, linked at
    Process proc; StreamWriter copy; string exe, fs, logFile, rest = "", timeCount; long pos; double clock0 = double.NaN;

    public bool LayerSeen { get { return Mode != ""; } }
    // Vita3K may hang once the program has left: it gets three seconds.
    public bool Running { get { return proc != null && !proc.HasExited && !(ExitCode != "" && (DateTime.Now - left).TotalSeconds > 3); } }
    public double Seconds { get { return (DateTime.Now - Started).TotalSeconds; } }
    public int Int(string k) { string s; int n; return State.TryGetValue(k, out s) && int.TryParse(s.Split('/')[0], out n) ? n : 0; }
    public int Max(string k) { string s; int n; return State.TryGetValue(k, out s) && s.Contains("/") && int.TryParse(s.Split('/')[1], out n) ? n : 0; }

    // "ux0:data/x" -> the file in Vita3K's folders. Profiles can be shared, so they only
    // reach the data folder of the emulated memory card, never the rest of the PC.
    string OnCard(string s) {
        string path = s.Trim().Replace('\\', '/');
        if (!path.StartsWith("ux0:data/") && !path.StartsWith("ux0:/data/")) throw new SetupError(L.T("Only ux0:data/ can be used here: ", "Seul ux0:data/ est permis ici : ") + s);
        string root = Path.GetFullPath(Path.Combine(fs, @"ux0\data")) + "\\", to = Path.GetFullPath(Path.Combine(root, path.Substring(path.IndexOf("data/") + 5)));
        if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase) || to == root) throw new SetupError(L.T("Path refused: ", "Chemin refusé : ") + s);
        return to;
    }
    static void Remove(string f) { if (File.Exists(f)) File.Delete(f); }
    static void Put(string to, string text) { Directory.CreateDirectory(Path.GetDirectoryName(to)); File.WriteAllText(to, text, new UTF8Encoding(false)); }

    public void Start(Profile g, Ini settings, Options o, string root) {
        Game = g;
        exe = settings.Get("vita3k", "exe", "");
        if (exe == "" || !File.Exists(exe)) throw new SetupError(L.T("Vita3K is not set yet: start Vitabench.exe and choose Setup, or run vitabench-cli --setup", "Vita3K n'est pas encore réglé : lancer Vitabench.exe et choisir Réglages, ou lancer vitabench-cli --setup"));
        exe = Path.GetFullPath(exe); string home = Path.GetDirectoryName(exe);
        fs = Vita3K.Card(exe, settings.Get("vita3k", "fs", ""));
        if (Vita3K.Busy(exe)) throw new SetupError(L.T("This Vita3K is already running. Close it first.", "Ce Vita3K tourne déjà. Le fermer d'abord."));
        if (!Directory.Exists(Path.Combine(fs, "ux0"))) throw new SetupError(L.T("The emulated memory card was not found. Setup can create it.", "La carte mémoire émulée est introuvable. Les réglages peuvent la créer."));
        string vpk = g.Get("game", "vpk");
        if (vpk == null) throw new SetupError(L.T("The profile names no program: [game] vpk = ...", "Le profil ne nomme aucun programme : [game] vpk = ..."));
        Program = Vpk.Open(g.LocalFile(vpk)); vpk = Program.FilePath;
        steps = g.Patterns("steps"); measures = g.Patterns("measures"); stops = g.Patterns("stops"); journal = g.Patterns("journal"); g.References();
        timeCount = g.Get("time", "count");
        foreach (var c in Vita3K.Look(exe, fs, root)) if (!c.Ok) Warnings.Add(L.T("To fix in Setup, or pictures may be wrong: ", "À corriger dans les réglages, sinon les images risquent d'être fausses : ") + c.Text);

        foreach (var kv in g.P.Section("need")) if (!File.Exists(OnCard(g.Expand(kv.Key)))) throw new SetupError(L.T("Missing in the emulated memory card: ", "Absent de la carte mémoire émulée : ") + kv.Key);
        foreach (var kv in g.P.Section("clean")) Remove(OnCard(g.Expand(kv.Key)));
        foreach (var kv in g.P.Section("copy")) {
            string to = OnCard(g.Expand(kv.Key)), from = g.LocalFile(kv.Value);
            if (!File.Exists(from)) throw new SetupError(L.T("File to copy not found: ", "Fichier à copier introuvable : ") + from);
            Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(from, to, true);
        }
        foreach (var kv in g.P.Section("write")) Put(OnCard(g.Expand(kv.Key)), g.Expand(kv.Value));
        string log = g.Get("game", "log"); logFile = log == null ? null : OnCard(log);
        if (logFile != null) Remove(logFile);

        MainKb = o.MainKb >= 0 ? o.MainKb : (int)g.Number("limits", "main_kb", 0); Delays = o.Delays;
        string mine = OnCard("ux0:data/vitabench/layer.cfg"), dir = Path.GetDirectoryName(mine);
        Directory.CreateDirectory(dir);
        foreach (string f in Directory.GetFiles(dir, "image-*.raw")) File.Delete(f);
        Put(mine, "main_kb=" + MainKb + "\nopen_us=" + g.Number("card", "open_us", 1500) + "\nread_kbs=" + g.Number("card", "read_kbs", 13800) + "\nwrite_us=" + g.Number("card", "write_us", 8000)
            + "\ndelays=" + (Delays ? 1 : 0) + "\nshot_s=" + (o.Pictures >= 0 ? o.Pictures : (int)g.Number("game", "pictures", 10)) + "\nselftest=" + (o.SelfTest ? 1 : 0) + "\n");

        Plugin.Install(fs, Program.TitleId, Plugin.Find(root));
        Started = DateTime.Now;
        Folder = Path.Combine(root, "reports", Started.ToString("yyyyMMdd-HHmmss") + "-" + Regex.Replace(g.Id + (g.Run == "" ? "" : "-" + g.Run), @"[^\w.-]", "_"));
        Directory.CreateDirectory(Folder);
        copy = new StreamWriter(Path.Combine(Folder, "vita3k.log"), false, new UTF8Encoding(false));
        var si = new ProcessStartInfo(exe, "--frontend sdl \"" + vpk + "\"") { WorkingDirectory = home, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        proc = new Process { StartInfo = si };
        proc.OutputDataReceived += (s, e) => { if (e.Data != null) output.Enqueue(e.Data); };
        proc.ErrorDataReceived += (s, e) => { if (e.Data != null) output.Enqueue(e.Data); };
        proc.Start(); proc.BeginOutputReadLine(); proc.BeginErrorReadLine();
    }
    public void Stop() { // only the Vita3K started here
        Asked = true;
        try { if (proc != null && !proc.HasExited) { proc.Kill(); proc.WaitForExit(5000); } } catch (Exception) { }
    }
    public void Finish() {
        if (copy == null) return;
        Length = Seconds; EndedAlone = !Asked;
        if (EndedAlone) Stop();
        try { proc.WaitForExit(2000); } catch (Exception) { }
        Poll();
        copy.Dispose(); copy = null;
        try { Plugin.Remove(fs); } catch (IOException e) { Warnings.Add(e.Message); }
        try { if (logFile != null && File.Exists(logFile)) File.Copy(logFile, Path.Combine(Folder, "game.log"), true); } catch (IOException) { }
        if (logFile == null) FindLogs();
    }
    void FindLogs() { // a hint for the profile: which text files changed during the run?
        string data = Path.Combine(fs, @"ux0\data");
        try {
            foreach (var f in new DirectoryInfo(data).GetFiles("*", SearchOption.AllDirectories))
                if (f.LastWriteTime >= Started && Regex.IsMatch(f.Extension, @"^\.(txt|log)$", RegexOptions.IgnoreCase) && !f.FullName.Contains(@"\vitabench\") && Logs.Count < 5)
                    Logs.Add("ux0:data/" + f.FullName.Substring(data.Length + 1).Replace('\\', '/'));
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    public void Poll() {
        string l;
        while (output.TryDequeue(out l)) { if (copy != null) copy.WriteLine(l); FromVita3K(l); }
        foreach (string s in NewLines()) FromGame(s);
    }
    IEnumerable<string> NewLines() {
        var r = new List<string>();
        if (logFile == null || !File.Exists(logFile)) return r;
        using (var f = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
            if (f.Length < pos) pos = 0; // the program started its log again
            f.Position = pos;
            var b = new byte[Math.Min(f.Length - pos, 8 << 20)];
            int n = f.Read(b, 0, b.Length); pos += n;
            string[] parts = (rest + Encoding.UTF8.GetString(b, 0, n)).Split('\n');
            rest = parts[parts.Length - 1];
            for (int i = 0; i < parts.Length - 1; i++) r.Add(parts[i].TrimEnd('\r'));
        }
        return r;
    }

    void FromVita3K(string l) {
        // Vita3K may crash while the program leaves: that is not the program's doing. Its two
        // outputs can arrive out of order, so the time written on each line decides.
        string at = l.Length > 14 && l[0] == '[' ? l.Substring(1, 12) : "";
        if (closing == null && (l.Contains("Shutting down game") || Regex.IsMatch(l, @"\[BENCH\] \d+ EXIT "))) { closing = at; finished = l.Contains(" EXIT "); Leaving(); }
        int g = l.IndexOf("[BENCH] ");
        if (g >= 0) { FromLayer(l.Substring(g + 8)); return; }
        var m = Regex.Match(l, @"Loaded module segment \d+ @ \[0x([0-9A-Fa-f]+) - 0x([0-9A-Fa-f]+) / 0x([0-9A-Fa-f]+)\].* app0:eboot\.bin");
        if (m.Success) segments.Add(new[] { Convert.ToUInt32(m.Groups[1].Value, 16), Convert.ToUInt32(m.Groups[2].Value, 16), Convert.ToUInt32(m.Groups[3].Value, 16) });
        m = Regex.Match(l, @"The app exited with code (-?\d+)"); if (m.Success) { ExitCode = m.Groups[1].Value; left = DateTime.Now; }
        if (closing != null && string.CompareOrdinal(at, closing) >= 0) return;
        m = Regex.Match(l, @"Vita3K v(\S+) (\S+)"); if (m.Success && Version == "") Version = m.Groups[1].Value + " " + m.Groups[2].Value;
        m = Regex.Match(l, @"(Unimplemented|Stubbed) (\w+) import called");
        if (m.Success && !Missing.Contains(m.Groups[2].Value)) Missing.Add(m.Groups[2].Value);
        m = Regex.Match(l, @"(Invalid (?:read|write|fetch)[^(]*)\(pc 0x([0-9a-f]+)\)", RegexOptions.IgnoreCase);
        if (m.Success) { Crash = m.Groups[1].Value.Trim() + ", " + Where(m.Groups[2].Value); crashed = at; inVita3K = false; }
        m = Regex.Match(l, @"ExceptionRaised\]: PC is 0x([0-9a-f]+)");
        if (m.Success) Crash = L.T("impossible instruction, ", "instruction impossible, ") + Where(m.Groups[1].Value);
        else if (Crash == "" && l.Contains("violation at address")) { Crash = l.Substring(l.LastIndexOf("]: ") + 3) + L.T(" (in Vita3K or in a system call)", " (dans Vita3K ou dans un appel système)"); crashed = at; inVita3K = true; Leaving(); }
        if (logFile == null) FromGame(l);
    }
    // Not the program's crash: after it left, or in Vita3K alone just before the program
    // reached its own normal end all the same. Said in the report, never hidden.
    void Leaving() {
        TimeSpan a, z;
        if (Crash == "" || closing == null || !TimeSpan.TryParse(crashed, CultureInfo.InvariantCulture, out a) || !TimeSpan.TryParse(closing, CultureInfo.InvariantCulture, out z)) return;
        if (a < z && !(finished && inVita3K && (z - a).TotalMilliseconds < 200)) return;
        Warnings.Add(L.T("Vita3K itself failed while the program was closing; not counted as a crash of the program: ", "Vita3K a échoué lui-même pendant la fermeture du programme ; non compté comme un plantage du programme : ") + Crash);
        Crash = "";
    }
    void FromLayer(string s) {
        var p = s.Split(new[] { ' ' }, 3); int ms;
        if (p.Length < 2 || !int.TryParse(p[0], out ms)) return;
        double t = ms / 1000.0; string kind = p[1], text = p.Length > 2 ? p[2] : "";
        if (double.IsNaN(clock0)) clock0 = Seconds - t;
        if (kind == "LAYER") { Mode = Arg(text, "mode"); if (Mode == "link" || Mode == "plugin") Events.Add(Stamp(t) + kind + " " + text); return; }
        if (kind == "STATE" || kind == "START") foreach (Match m in Regex.Matches(text, @"(\w+)=(\S+)")) State[(kind == "START" ? "start." : "") + m.Groups[1].Value] = m.Groups[2].Value;
        if (kind == "STATE") Memory.Add(new Sample { Time = t, Main = Int("main_kb"), Video = Int("cdram_kb"), Heap = Int("heap_kb"), PoolMain = Int("gpu_main_kb"), PoolVideo = Int("gpu_cdram_kb") });
        if (kind == "STATE") { if (timeCount != null && timeCount.StartsWith("state.")) Count(t, Int(timeCount.Substring(6))); return; }
        if (kind == "SELFTEST") SelfTest = text;
        if (kind == "MODULE") modules.Add(new[] { Arg(text, "at"), Arg(text, "bytes"), Arg(text, "name") });
        if (kind == "PICTURE") { Picture(text, t); return; }
        text = Regex.Replace(text, @"\bcaller=0x([0-9a-f]+)", x => "caller=0x" + Linked(Convert.ToUInt32(x.Groups[1].Value, 16)).ToString("x"));
        string line = Stamp(t) + kind + " " + text;
        Events.Add(line);
        if (kind != "LIMIT" && kind != "ERROR") return;
        string key = Regex.Replace(kind + " " + text, @"\b(wanted_kb|free_kb|used_kb|bytes)=\S+", ""); // the amounts may change
        var same = Limits.FirstOrDefault(x => Regex.Replace(x.Text, @"\b(wanted_kb|free_kb|used_kb|bytes)=\S+", "") == key);
        if (same != null) same.Count++; else Limits.Add(new Limit { Time = t, Kind = kind, Text = kind + " " + text });
    }
    static string Stamp(double t) { return t.ToString("0.000", CultureInfo.InvariantCulture).PadLeft(8) + " s  "; }
    void Count(double t, double v) { if (Counted.Count == 0 || t - Counted[Counted.Count - 1].Key >= 4) Counted.Add(new KeyValuePair<double, double>(t, v)); }

    void FromGame(string l) {
        LastLine = l;
        double t = double.IsNaN(clock0) ? 0 : Seconds - clock0;
        try {
            foreach (var p in steps) if (!Reached.Any(x => x.Key == p.Name) && p.Rx.IsMatch(l)) Reached.Add(new KeyValuePair<string, double>(p.Name, t));
            foreach (var p in stops) if (Stopped == "" && p.Rx.IsMatch(l)) Stopped = l.Trim();
            foreach (var p in measures) {
                var m = p.Rx.Match(l); double v;
                if (!m.Success || (p.First && Values.ContainsKey(p.Name)) || !double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                Values[p.Name] = v;
                if (p.Name == timeCount) Count(t, v);
            }
            foreach (var p in journal) {
                var m = p.Rx.Match(l); string before;
                if (!m.Success) continue;
                string now = m.Groups.Count > 1 ? string.Join(", ", m.Groups.Cast<Group>().Skip(1).Where(x => x.Success).Select(x => x.Value)) : m.Value;
                if (lastJournal.TryGetValue(p.Name, out before) && before == now) continue;
                lastJournal[p.Name] = now; Journal.Add(t.ToString("0", CultureInfo.InvariantCulture).PadLeft(6) + " s  " + p.Name + " : " + now);
            }
        } catch (RegexMatchTimeoutException) { }
    }
    // A measure of the profile, or the layer's: "start.main_kb", "state.draws"...
    public bool Measured(string name, out double v) {
        if (Values.TryGetValue(name, out v)) return true;
        string s;
        return State.TryGetValue(name.StartsWith("state.") ? name.Substring(6) : name, out s) && double.TryParse(s.Split('/')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out v);
    }
    public static string Arg(string l, string k) { var m = Regex.Match(l, k == "name" ? @"\bname=(.*)$" : @"\b" + k + @"=(\S+)"); return m.Success ? m.Groups[1].Value : "?"; }

    // ---- pictures: raw from the game's video memory -> png
    void Picture(string text, double t) {
        int pitch = int.Parse(Arg(text, "pitch")), height = int.Parse(Arg(text, "height")), width = Math.Min(pitch, 960);
        string raw = Path.Combine(fs, @"ux0\data\vitabench\image-" + int.Parse(Arg(text, "n")) + ".raw");
        if (!File.Exists(raw)) return;
        var d = File.ReadAllBytes(raw); File.Delete(raw);
        if (d.Length < pitch * height * 4 || width <= 0 || height <= 0) return;
        for (int i = 0; i < d.Length; i += 4) { byte r = d[i]; d[i] = d[i + 2]; d[i + 2] = r; d[i + 3] = 255; }
        string to = Path.Combine(Folder, ((int)t).ToString("0000") + "s.png");
        using (var b = new Bitmap(width, height, PixelFormat.Format32bppArgb)) {
            var l = b.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (int y = 0; y < height; y++) Marshal.Copy(d, y * pitch * 4, l.Scan0 + y * l.Stride, width * 4);
            b.UnlockBits(l); b.Save(to, ImageFormat.Png);
        }
        if (!Pictures.Contains(to)) Pictures.Add(to);
    }

    // Vita3K may load a program elsewhere than where it was linked: back to the address in the .elf.
    uint Linked(uint a) { foreach (var s in segments) if (a >= s[0] && a < s[1]) return a - s[0] + s[2]; return a; }

    // ---- "module+0x123 (function)" for an address
    string Where(string hex) {
        uint pc = Convert.ToUInt32(hex, 16), at, size;
        foreach (var m in modules) {
            if (!uint.TryParse(m[1], out size)) continue;
            at = Convert.ToUInt32(m[0].Substring(2), 16);
            if (pc < at || pc - at >= size) continue;
            string b = Game.Get("crash", "module_base"), f = Game.Get("crash", "symbols"); uint origin = b == null ? at : Convert.ToUInt32(b.Replace("0x", ""), 16);
            if (pc < origin) return "0x" + hex + " (" + m[2] + ")";
            string name = f == null ? "" : Symbol(Game.LocalFile(f), pc - origin);
            return "module+0x" + (pc - origin).ToString("x") + (name == "" ? "" : " (" + name + ")");
        }
        bool ours = segments.Any(x => pc >= x[0] && pc < x[1]); if (ours) hex = Linked(pc).ToString("x");
        return "0x" + hex + (ours ? L.T(" in the program itself: arm-vita-eabi-addr2line -f -e program.elf 0x", " dans le programme lui-même : arm-vita-eabi-addr2line -f -e programme.elf 0x") + hex : "");
    }
    static string Symbol(string file, uint off) { // lines of "arm-vita-eabi-nm -C"
        string name = ""; uint best = 0;
        if (!File.Exists(file)) return "";
        foreach (string l in File.ReadLines(file)) {
            var m = Regex.Match(l, @"^\s*(?:0x)?([0-9a-fA-F]{6,8})\s+(?:\w\s+)?(.+)$"); uint a;
            if (m.Success && uint.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, null, out a) && (a & ~1u) <= off && (a & ~1u) >= best) { best = a & ~1u; name = m.Groups[2].Value.Trim(); }
        }
        return name;
    }

    // 0 nothing to report, 1 limit exceeded, 2 setup (elsewhere), 3 crash or stop, 4 expected step not reached, 5 differs from the console
    public int Code(bool selfTest) {
        if (selfTest) { int all; return int.TryParse(Arg(SelfTest, "rules"), out all) && SelfTestRules() == all && SelfTest.Contains("exact_video=accepted") ? 0 : 1; }
        if (Crash != "" || Stopped != "") return 3;
        string must = Game.Get("game", "must_reach");
        if (!LayerSeen || (must != null && !Reached.Any(x => x.Key == must))) return 4;
        if (Limits.Count > 0) return 1;
        double v;
        return Game.References().Any(r => !Measured(r.Name, out v) || Math.Abs(v - r.Value) > r.Margin) ? 5 : 0;
    }
    public int SelfTestRules() {
        return new[] { "memory pool=cdram", "memory pool=main", "memory pool=phycont", "alignment", "priority", "core", "heap", "free" }.Count(k => Limits.Any(l => l.Text.StartsWith("LIMIT " + k)));
    }
}
