// Vitabench: profiles and settings, both plain "name = value" files.
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

class SetupError : Exception { public SetupError(string s) : base(s) { } }

static class L { // the two languages, side by side
    public static readonly bool Windows = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr";
    public static bool French = Windows;
    public static string T(string en, string fr) { return French ? fr : en; }
}

class Ini {
    readonly Dictionary<string, List<KeyValuePair<string, string>>> all = new Dictionary<string, List<KeyValuePair<string, string>>>();
    public readonly List<string> Runs = new List<string>(); // names seen in "[section@run]"
    public Ini(string path) {
        if (path == null) return;
        string section = "";
        foreach (string raw in File.ReadAllLines(path)) {
            string l = raw.Trim();
            if (l == "" || l[0] == '#' || l[0] == ';') continue;
            if (l[0] == '[' && l.EndsWith("]") && !l.Contains("=")) {
                section = l.Substring(1, l.Length - 2).Trim();
                int at = section.IndexOf('@');
                if (at >= 0 && !Runs.Contains(section.Substring(at + 1))) Runs.Add(section.Substring(at + 1));
                continue;
            }
            int e = l.IndexOf('=');
            Set(section, e < 0 ? l : l.Substring(0, e).Trim(), e < 0 ? "" : l.Substring(e + 1).Trim());
        }
    }
    public void Set(string section, string key, string value) {
        List<KeyValuePair<string, string>> s;
        if (!all.TryGetValue(section, out s)) all[section] = s = new List<KeyValuePair<string, string>>();
        int i = s.FindIndex(x => x.Key == key);
        var kv = new KeyValuePair<string, string>(key, value);
        if (i < 0) s.Add(kv); else s[i] = kv;
    }
    public List<KeyValuePair<string, string>> Section(string name) {
        List<KeyValuePair<string, string>> s;
        return all.TryGetValue(name, out s) ? s.ToList() : new List<KeyValuePair<string, string>>();
    }
    public string Get(string section, string key, string otherwise) {
        foreach (var kv in Section(section)) if (kv.Key == key) return kv.Value;
        return otherwise;
    }
    // One value changed in a file, comments and the rest left alone.
    public static void Change(string path, string section, string key, string value) {
        var t = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string> { L.T("# Your settings. This file stays on your PC.", "# Vos réglages. Ce fichier reste sur votre PC.") };
        int at = t.FindIndex(l => l.Trim() == "[" + section + "]");
        if (at < 0) { t.Add(""); t.Add("[" + section + "]"); at = t.Count - 1; }
        int k = at + 1; while (k < t.Count && !t[k].TrimStart().StartsWith("[") && !Regex.IsMatch(t[k], @"^\s*" + Regex.Escape(key) + @"\s*=")) k++;
        if (k < t.Count && !t[k].TrimStart().StartsWith("[")) t[k] = key + " = " + value; else t.Insert(at + 1, key + " = " + value);
        File.WriteAllLines(path, t, new System.Text.UTF8Encoding(false));
    }
    public Ini ForRun(string run) { // "[section@run]" laid over "[section]"
        var r = new Ini(null);
        foreach (var s in all) if (!s.Key.Contains("@")) foreach (var kv in s.Value) r.Set(s.Key, kv.Key, kv.Value);
        foreach (var s in all) if (run != "" && s.Key.EndsWith("@" + run)) foreach (var kv in s.Value) r.Set(s.Key.Substring(0, s.Key.IndexOf('@')), kv.Key, kv.Value);
        return r;
    }
}

class Pattern { public string Name; public Regex Rx; public bool First; }

class Reference { public string Name; public double Value, Margin; }

class Profile {
    public readonly Ini P; public readonly string Folder, FilePath, Run;
    readonly Ini settings;
    public string Id { get { return Path.GetFileNameWithoutExtension(FilePath); } }
    public readonly bool FromFile;
    public Profile(Vpk v, Ini settings) { // no file: the program alone, with every default
        P = new Ini(null); P.Set("game", "name", v.Title == "" ? Path.GetFileName(v.FilePath) : v.Title); P.Set("game", "vpk", v.FilePath);
        FilePath = v.FilePath; Folder = Path.GetDirectoryName(v.FilePath); Run = ""; this.settings = settings;
    }
    public Profile(string path, string run, Ini settings) {
        var all = new Ini(path);
        if (run != "" && !all.Runs.Contains(run)) throw new SetupError(L.T("This profile has no run named ", "Ce profil n'a pas d'essai nommé ") + run);
        P = all.ForRun(run); FilePath = path; Folder = Path.GetDirectoryName(Path.GetFullPath(path)); Run = run; FromFile = true; this.settings = settings;
    }
    public string Name { get { return P.Get("game", "name", Id); } }
    // ${name} comes from [variables] in settings.ini, so that a profile holds no personal path.
    public string Expand(string s) {
        return Regex.Replace(s, @"\$\{(\w+)\}", m => {
            string v = settings.Get("variables", m.Groups[1].Value, null);
            if (v == null) throw new SetupError(L.T("This profile needs a value for \"", "Ce profil a besoin d'une valeur pour « ") + m.Groups[1].Value + L.T("\": add it under [variables] in settings.ini", " » : l'ajouter sous [variables] dans settings.ini"));
            return v;
        });
    }
    public string Get(string section, string key) { string v = P.Get(section, key, null); return v == null ? null : Expand(v); }
    public string LocalFile(string s) { return Path.GetFullPath(Path.Combine(Folder, Expand(s))); }
    public double Number(string section, string key, double otherwise) {
        string v = Get(section, key); double d;
        if (v == null) return otherwise;
        if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) throw new SetupError("[" + section + "] " + key + L.T(": not a number: ", " : pas un nombre : ") + v);
        return d;
    }
    public List<Pattern> Patterns(string section) {
        var r = new List<Pattern>();
        foreach (var kv in P.Section(section)) {
            string x = kv.Value; bool first = x.StartsWith("first ");
            if (first) x = x.Substring(6);
            try { r.Add(new Pattern { Name = kv.Key, First = first, Rx = new Regex(x, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200)) }); }
            catch (ArgumentException e) { throw new SetupError("[" + section + "] " + kv.Key + " : " + e.Message); }
        }
        return r;
    }
    public List<Reference> References() {
        var r = new List<Reference>();
        foreach (var kv in P.Section("reference")) {
            var m = Regex.Match(kv.Value, @"^(-?[\d.]+)\s*(?:\+-\s*([\d.]+))?$");
            if (!m.Success) throw new SetupError("[reference] " + kv.Key + L.T(": expected \"value\" or \"value +-margin\"", " : attendu « valeur » ou « valeur +-marge »"));
            r.Add(new Reference { Name = kv.Key, Value = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), Margin = m.Groups[2].Success ? double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0 });
        }
        return r;
    }
}
