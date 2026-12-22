// Vitabench: what surrounds a run. Reads a .vpk, puts the plugin in Vita3K and
// takes it away, checks or prepares Vita3K, writes a first profile.
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// A finished program, as installed on a console: only its identity is read.
class Vpk {
    public string FilePath, TitleId = "", Title = "";
    // A .vpk, or a build folder: its most recent .vpk is taken.
    public static Vpk Open(string path) {
        if (Directory.Exists(path)) {
            var found = new DirectoryInfo(path).GetFiles("*.vpk", SearchOption.AllDirectories).OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
            if (found == null) throw new SetupError(L.T("No .vpk in this folder: ", "Aucun .vpk dans ce dossier : ") + path);
            path = found.FullName;
        }
        if (!File.Exists(path)) throw new SetupError(L.T("Program not found: ", "Programme introuvable : ") + path);
        var v = new Vpk { FilePath = Path.GetFullPath(path) };
        try {
            using (var f = File.OpenRead(path)) using (var z = new ZipArchive(f, ZipArchiveMode.Read)) {
                if (!z.Entries.Any(e => e.FullName == "eboot.bin")) throw new SetupError(L.T("This .vpk holds no program (eboot.bin): ", "Ce .vpk ne contient pas de programme (eboot.bin) : ") + path);
                var sfo = z.Entries.FirstOrDefault(e => e.FullName == "sce_sys/param.sfo");
                if (sfo == null) throw new SetupError(L.T("This .vpk has no identity (sce_sys/param.sfo): ", "Ce .vpk n'a pas d'identité (sce_sys/param.sfo) : ") + path);
                using (var s = sfo.Open()) using (var m = new MemoryStream()) { s.CopyTo(m); v.Read(m.ToArray()); }
            }
        } catch (InvalidDataException) { throw new SetupError(L.T("Not a .vpk file, or a damaged one: ", "Pas un fichier .vpk, ou fichier abîmé : ") + path); }
        if (!Regex.IsMatch(v.TitleId, "^[A-Z0-9]{9}$")) throw new SetupError(L.T("This .vpk has an unusual title id: ", "Ce .vpk a un identifiant inhabituel : ") + v.TitleId);
        return v;
    }
    void Read(byte[] b) { // param.sfo: a table of names, a table of values
        if (b.Length < 20 || BitConverter.ToInt32(b, 0) != 0x46535000) throw new InvalidDataException();
        int names = BitConverter.ToInt32(b, 8), values = BitConverter.ToInt32(b, 12), n = BitConverter.ToInt32(b, 16);
        for (int i = 0; i < n; i++) {
            int e = 20 + i * 16; if (e + 16 > b.Length) throw new InvalidDataException();
            string name = Text(b, names + BitConverter.ToUInt16(b, e), 64), value = Text(b, values + BitConverter.ToInt32(b, e + 12), BitConverter.ToInt32(b, e + 4));
            if (name == "TITLE_ID") TitleId = value; else if (name == "TITLE") Title = value.Replace('\n', ' ');
        }
    }
    static string Text(byte[] b, int at, int most) {
        if (at < 0 || at >= b.Length) throw new InvalidDataException();
        int n = 0; while (n < most && at + n < b.Length && b[at + n] != 0) n++;
        return Encoding.UTF8.GetString(b, at, n);
    }
}

// Vita3K loads the plugins listed in tai/config.txt. During a run the list holds
// ours alone; the user's list, if any, comes back afterwards.
static class Plugin {
    public const string OnCard = "ux0:data/vitabench/vitabench.suprx";
    const string Mark = "# Written by Vitabench for the time of a test";
    static IEnumerable<string> Lists(string fs) { yield return Path.Combine(fs, @"ux0\tai\config.txt"); yield return Path.Combine(fs, @"ur0\tai\config.txt"); }
    public static string Find(string root) {
        foreach (string f in new[] { "vitabench.suprx", @"plugin\vitabench.suprx" }) if (File.Exists(Path.Combine(root, f))) return Path.Combine(root, f);
        throw new SetupError(L.T("vitabench.suprx is missing. It comes with the release, or is built by build.ps1 when VitaSDK is installed.", "vitabench.suprx est absent. Il est fourni avec la version publiée, ou construit par build.ps1 si VitaSDK est installé."));
    }
    public static void Install(string fs, string titleId, string plugin) {
        Remove(fs);
        foreach (string l in Lists(fs)) if (File.Exists(l)) { File.Delete(l + ".before-vitabench"); File.Move(l, l + ".before-vitabench"); }
        string list = Lists(fs).First(), to = Path.Combine(fs, @"ux0\data\vitabench\vitabench.suprx");
        Directory.CreateDirectory(Path.GetDirectoryName(list)); Directory.CreateDirectory(Path.GetDirectoryName(to));
        File.Copy(plugin, to, true);
        File.WriteAllText(list, Mark + "\n*" + titleId + "\n" + OnCard + "\n");
    }
    public static void Remove(string fs) { // also repairs after a run that was cut short
        foreach (string l in Lists(fs)) {
            if (File.Exists(l) && File.ReadAllText(l).StartsWith(Mark)) File.Delete(l);
            if (File.Exists(l + ".before-vitabench") && !File.Exists(l)) File.Move(l + ".before-vitabench", l);
        }
    }
}

class Check { public bool Ok; public string Text; public Check(bool ok, string text) { Ok = ok; Text = text; } }

static class Vita3K {
    public const string Tested = "0.2.1 4713";
    static readonly string[] Wanted = { "backend-renderer: OpenGL", "disable-surface-sync: false" };
    public static string Config(string exe) {
        string home = Path.GetDirectoryName(exe);
        foreach (string f in new[] { Path.Combine(home, @"portable\config.yml"), Path.Combine(home, "config.yml"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Vita3K\Vita3K\config.yml") }) if (File.Exists(f)) return f;
        return null;
    }
    public static string Card(string exe, string given) { // the folder that holds ux0
        if (given != "") return given;
        string own = Path.Combine(Path.GetDirectoryName(exe), @"portable\fs"), c = Config(exe);
        if (c != null) { var m = Regex.Match(File.ReadAllText(c), @"(?m)^pref-path:\s*[""']?(.+?)[""']?\s*$"); if (m.Success && Directory.Exists(m.Groups[1].Value)) return m.Groups[1].Value; }
        return own;
    }
    static bool Has(string text, string line) { return Regex.IsMatch(text, "(?m)^" + Regex.Escape(line) + "\\s*$"); }
    public static List<Check> Look(string exe, string given, string root) {
        var r = new List<Check>();
        if (!File.Exists(exe)) { r.Add(new Check(false, L.T("Vita3K.exe not found", "Vita3K.exe introuvable"))); return r; }
        r.Add(new Check(true, L.T("Vita3K found", "Vita3K trouvé")));
        string fs = Card(exe, given), c = Config(exe), t = c == null ? "" : File.ReadAllText(c);
        r.Add(new Check(Directory.Exists(Path.Combine(fs, "ux0")), L.T("Emulated memory card (ux0)", "Carte mémoire émulée (ux0)")));
        foreach (string w in Wanted) r.Add(new Check(Has(t, w), L.T("Vita3K setting ", "Réglage de Vita3K ") + w));
        try { Plugin.Find(root); r.Add(new Check(true, L.T("Vitabench plugin (vitabench.suprx)", "Greffon Vitabench (vitabench.suprx)"))); } catch (SetupError e) { r.Add(new Check(false, e.Message)); }
        bool shaders = File.Exists(Path.Combine(fs, @"ur0\data\libshacccg.suprx"));
        r.Add(new Check(true, shaders ? L.T("Shader compiler (libshacccg.suprx) found", "Compilateur de shaders (libshacccg.suprx) trouvé") : L.T("No libshacccg.suprx: only needed by programs that compile shaders while running, such as many vitaGL ports", "Pas de libshacccg.suprx : utile seulement aux programmes qui compilent des shaders en route, comme beaucoup de portages vitaGL")));
        return r;
    }
    public static bool Busy(string exe) {
        foreach (var p in Process.GetProcessesByName("Vita3K")) try { if (string.Equals(p.MainModule.FileName, Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase)) return true; } catch (Exception) { }
        return false;
    }
    // Sets the two settings, and makes the folders a Vita3K never started would lack.
    public static void Fix(string exe, string given) {
        if (Busy(exe)) throw new SetupError(L.T("Close Vita3K first.", "Fermer d'abord Vita3K."));
        string c = Config(exe) ?? Path.Combine(Path.GetDirectoryName(exe), @"portable\config.yml"), t = "";
        if (File.Exists(c)) { t = File.ReadAllText(c); if (!File.Exists(c + ".before-vitabench")) File.Copy(c, c + ".before-vitabench"); }
        foreach (string w in Wanted) {
            string line = "(?m)^" + Regex.Escape(w.Substring(0, w.IndexOf(':'))) + @":[^\r\n]*";
            t = Regex.IsMatch(t, line) ? Regex.Replace(t, line, w) : t == "" ? w + "\n" : t.StartsWith("---") ? Regex.Replace(t, @"\A---\r?\n", m => m.Value + w + "\n") : w + "\n" + t;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(c)); File.WriteAllText(c, t, new UTF8Encoding(false));
        Directory.CreateDirectory(Path.Combine(Card(exe, given), @"ux0\data"));
    }
    // A copy for tests only: the Vita3K one plays with keeps its settings and its games.
    public static string PrivateCopy(string exe, string root) {
        string from = Path.GetDirectoryName(Path.GetFullPath(exe)), to = Path.Combine(root, "vita3k");
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) return exe;
        if (Directory.Exists(to)) throw new SetupError(L.T("There is already a private copy: ", "Il y a déjà une copie privée : ") + to);
        string shaders = Path.Combine(Card(exe, ""), @"ur0\data\libshacccg.suprx");
        CopyFolder(from, to, 0);
        string copy = Path.Combine(to, Path.GetFileName(exe));
        Directory.CreateDirectory(Path.Combine(to, @"portable\fs\ux0\data"));
        if (File.Exists(shaders)) { Directory.CreateDirectory(Path.Combine(to, @"portable\fs\ur0\data")); File.Copy(shaders, Path.Combine(to, @"portable\fs\ur0\data\libshacccg.suprx")); }
        File.WriteAllText(Path.Combine(to, @"portable\config.yml"), string.Join("\n", Wanted) + "\n");
        return copy;
    }
    static readonly string[] NotCopied = { "portable", "cache", "shaderlog", "texturelog", "ux0", "ur0", "logs" };
    static void CopyFolder(string from, string to, int depth) {
        Directory.CreateDirectory(to);
        foreach (string f in Directory.GetFiles(from)) if (depth > 0 || (!f.EndsWith(".log") && !f.EndsWith("config.yml"))) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        foreach (string d in Directory.GetDirectories(from)) if (depth > 0 || !NotCopied.Contains(Path.GetFileName(d).ToLowerInvariant())) CopyFolder(d, Path.Combine(to, Path.GetFileName(d)), depth + 1);
    }
    // In the usual places, a few folders deep, five seconds at most.
    public static List<string> Search(string root) {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var first = new List<string> { root, Path.GetDirectoryName(root), Path.Combine(home, "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) };
        foreach (var d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed && d.IsReady) first.Add(d.RootDirectory.FullName);
        var queue = new Queue<KeyValuePair<string, int>>(first.Where(d => !string.IsNullOrEmpty(d)).Distinct().Select(d => new KeyValuePair<string, int>(d, 0)));
        var found = new List<string>(); var watch = Stopwatch.StartNew();
        while (queue.Count > 0 && watch.ElapsedMilliseconds < 5000) {
            var q = queue.Dequeue();
            try {
                string exe = Path.Combine(q.Key, "Vita3K.exe");
                if (File.Exists(exe) && !found.Contains(exe, StringComparer.OrdinalIgnoreCase)) found.Add(exe);
                if (q.Value < 2) foreach (string d in Directory.GetDirectories(q.Key)) if (!Path.GetFileName(d).StartsWith("$") && Path.GetFileName(d) != "Windows") queue.Enqueue(new KeyValuePair<string, int>(d, q.Value + 1));
            } catch (UnauthorizedAccessException) { } catch (IOException) { }
        }
        return found;
    }
}

static class NewProfile {
    public static string Write(string folder, string name, Vpk v, string log) {
        if (name == "" || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new SetupError(L.T("This name cannot be used for a file: ", "Ce nom ne peut pas servir de nom de fichier : ") + name);
        string to = Path.Combine(folder, name + ".ini");
        if (File.Exists(to)) throw new SetupError(L.T("This profile already exists: ", "Ce profil existe déjà : ") + to);
        Directory.CreateDirectory(folder);
        File.WriteAllText(to, string.Join("\n", new[] {
            L.T("# Made by Vitabench. docs/profiles.md describes every line.", "# Fait par Vitabench. docs/profiles.fr.md décrit chaque ligne."),
            "[game]", "name = " + (v.Title == "" ? name : v.Title), "vpk = " + v.FilePath,
            L.T("# The text file your program writes, for steps and measures.", "# Le fichier texte qu'écrit votre programme, pour les étapes et les mesures."),
            log == "" ? "# log = ux0:data/my_port/log.txt" : "log = " + log, "",
            L.T("# Main memory free when main() starts, read on a console, in KB.", "# Mémoire principale libre au début de main(), relevée sur une console, en Ko."),
            "[limits]", "# main_kb = ", "",
            L.T("# A line of the log that proves how far the program went.", "# Une ligne du journal qui prouve jusqu'où le programme est allé."),
            "[steps]", "# started = ^game started", "" }), new UTF8Encoding(false));
        return to;
    }
}
