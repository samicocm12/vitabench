// Vitabench: the report of a run, once as text, once as a web page, once as JSON.
// Says what was measured, compared or estimated, and never fills a gap: no console
// value in the profile means no comparison.
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// What went wrong, why the console would mind, what to try.
class Finding { public string What, Why, Try, Raw = ""; public double Time = double.NaN; public int Count = 1; }

class Part {
    public string Title; public bool Folded;
    public readonly List<string> Lines = new List<string>();
    public string[] Head; public readonly List<string[]> Rows = new List<string[]>();
}

static class Report {
    public static string N(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }
    static string Mb(double kb) { return (kb / 1024).ToString("0.0", CultureInfo.InvariantCulture) + L.T(" MB", " Mo"); }

    // ---- from a line of the layer to plain words
    static string Pool(string p) { return p == "main" ? L.T("main", "principale") : p == "cdram" ? L.T("video", "vidéo") : p == "phycont" ? L.T("contiguous", "contiguë") : p; }
    static string Whole(string kb) { int n; return int.TryParse(kb, out n) ? (n / 1024).ToString() : "?"; }
    public static string What(string l) {
        Func<string, string> v = k => Bench.Arg(l, k);
        string pool = Pool(v("pool")), want = v("wanted_kb"), free = v("free_kb"), name = v("name");
        if (l.StartsWith("LIMIT memory")) return string.Format(L.T("{0} memory refused to \"{1}\": {2} KB asked, {3} KB free", "mémoire {0} refusée à « {1} » : {2} Ko demandés, {3} Ko libres"), pool, name, want, free);
        if (l.StartsWith("LIMIT alignment")) return string.Format(L.T("bad size for \"{0}\" in {3} memory: {1} bytes, must be a multiple of {2}", "taille non valable pour « {0} » en mémoire {3} : {1} octets, il faut un multiple de {2}"), name, v("bytes"), v("multiple"), pool);
        if (l.StartsWith("LIMIT gpu_pool_create")) return string.Format(L.T("graphics pool of {0} KB could not be made", "réserve graphique de {0} Ko impossible à créer"), v("kb"));
        if (l.StartsWith("LIMIT gpu_pool")) return string.Format(L.T("every graphics pool is full: {0} KB asked, {1} KB free in the {2} pool", "toutes les réserves graphiques sont pleines : {0} Ko demandés, {1} Ko libres dans la réserve {2}"), want, free, pool);
        if (l.StartsWith("LIMIT heap")) return string.Format(L.T("C heap full: {0} KB asked, {1} KB in use", "tas C plein : {0} Ko demandés, {1} Ko utilisés"), want, v("used_kb"));
        if (l.StartsWith("LIMIT priority")) return string.Format(L.T("priority {0} not allowed for thread \"{1}\"", "priorité {0} interdite pour le fil « {1} »"), v("wanted"), name);
        if (l.StartsWith("LIMIT core")) return string.Format(L.T("thread \"{0}\" asks for a core kept by the system ({1})", "le fil « {0} » demande un cœur réservé au système ({1})"), name, v("mask"));
        if (l.StartsWith("LIMIT stack")) return string.Format(L.T("stack of only {0} bytes for thread \"{1}\"", "pile de {0} octets seulement pour le fil « {1} »"), v("bytes"), name);
        if (l.StartsWith("LIMIT thread")) return string.Format(L.T("thread \"{0}\" refused: stack of {1} KB, {2} KB free (code {3})", "fil « {0} » refusé : pile de {1} Ko, {2} Ko libres (code {3})"), name, v("stack_kb"), free, v("code"));
        if (l.StartsWith("LIMIT free")) return string.Format(L.T("memory block {0} freed twice, or unknown", "bloc mémoire {0} libéré deux fois, ou inconnu"), v("block"));
        if (l.StartsWith("LIMIT files")) return string.Format(L.T("more than {0} files open at once", "plus de {0} fichiers ouverts à la fois"), v("open"));
        if (l.StartsWith("LIMIT scene")) return L.T("the graphics library refused to start a picture, code ", "la bibliothèque graphique a refusé de commencer une image, code ") + v("code");
        if (l.StartsWith("LIMIT display")) return L.T("the screen refused a picture, code ", "l'écran a refusé une image, code ") + v("code");
        if (l.StartsWith("LAYER")) return L.T("Vitabench is inside the program", "Vitabench est dans le programme") + (v("mode") == "plugin" ? L.T(", from outside", ", de l'extérieur") : L.T(", built with it", ", compilé avec"));
        if (l.StartsWith("REDIRECTED")) return v("functions") + L.T(" system functions watched", " fonctions du système surveillées");
        if (l.StartsWith("START")) return string.Format(L.T("start: {0} MB main, {1} MB video, {2} MB contiguous", "départ : {0} Mo de mémoire principale, {1} vidéo, {2} contiguë"), Whole(v("main_kb")), Whole(v("cdram_kb")), Whole(v("phycont_kb")));
        if (l.StartsWith("BLOCK")) return string.Format(L.T("{0} MB of {1} memory for \"{2}\", {3} MB left", "{0} Mo de mémoire {1} pour « {2} », reste {3} Mo"), Whole(v("kb")), pool, name, Whole(free));
        if (l.StartsWith("GPU_POOL")) return string.Format(L.T("graphics pool of {0} MB in {1} memory", "réserve graphique de {0} Mo en mémoire {1}"), Whole(v("kb")), pool);
        if (l.StartsWith("SPILL")) return string.Format(L.T("{0} graphics pool full, another one is used", "réserve graphique {0} pleine, une autre prend le relais"), pool);
        if (l.StartsWith("MODULE")) return L.T("module loaded: ", "module chargé : ") + name;
        if (l.StartsWith("EXIT")) return L.T("the program leaves, code ", "le programme se termine, code ") + v("code");
        if (l.StartsWith("THREAD")) return L.T("new thread: ", "nouveau fil : ") + name;
        if (l.StartsWith("ERROR budget")) return L.T("Vita3K has less main memory to give than the profile asks for", "Vita3K a moins de mémoire principale à donner que le profil n'en demande");
        if (l.StartsWith("ERROR fixed_address")) return L.T("a module could not be placed at the address it wants, ", "un module n'a pas pu être placé à l'adresse voulue, ") + v("wanted");
        return l.Trim();
    }
    static void Advice(string l, Finding f) {
        string pool = Bench.Arg(l, "pool");
        if (l.StartsWith("LIMIT memory") && pool == "main") {
            f.Why = L.T("The console would refuse it too. A program that does not test the answer crashes a little later, often far from here.", "La console refuserait aussi. Un programme qui ne teste pas la réponse plante un peu plus loin, souvent sans rapport apparent.");
            f.Try = L.T("Look at the memory curve: a slope is a leak or data never freed, a step is one large load. Free before loading, load in parts, shrink the C heap (_newlib_heap_size_user), or ask for the extended memory mode (ATTRIBUTE2=12 in param.sfo).", "Regarder la courbe : une pente est une fuite ou des données jamais libérées, une marche est un gros chargement. Libérer avant de charger, charger par morceaux, réduire le tas C (_newlib_heap_size_user), ou demander le mode mémoire étendue (ATTRIBUTE2=12 dans param.sfo).");
        } else if (l.StartsWith("LIMIT memory") || l.StartsWith("LIMIT gpu_pool")) {
            f.Why = L.T("Textures, pictures and vertices live there. The console has no more than this.", "Les textures, les images et les sommets sont là. La console n'en a pas plus.");
            f.Try = L.T("Use compressed textures (DXT or PVRTC), drop the largest mipmap, free what the previous level used. With vitaGL, see how the pools are shared out at vglInitExtended.", "Employer des textures compressées (DXT ou PVRTC), retirer le plus grand niveau de détail, libérer ce qui servait au niveau précédent. Avec vitaGL, voir le partage des réserves dans vglInitExtended.");
        } else if (l.StartsWith("LIMIT alignment")) {
            f.Why = L.T("The console only gives whole pages: 4 KB in main memory, 256 KB in video memory, 1 MB in contiguous memory.", "La console ne donne que des pages entières : 4 Ko en mémoire principale, 256 Ko en vidéo, 1 Mo en contiguë.");
            f.Try = L.T("Round the size up: (size + page - 1) & ~(page - 1).", "Arrondir la taille au-dessus : (taille + page - 1) & ~(page - 1).");
        } else if (l.StartsWith("LIMIT heap")) {
            f.Why = L.T("malloc returned nothing: the C heap has a fixed size, chosen by the program.", "malloc n'a rien rendu : le tas C a une taille fixe, choisie par le programme.");
            f.Try = L.T("Raise _newlib_heap_size_user if main memory has room, otherwise use less.", "Augmenter _newlib_heap_size_user s'il reste de la mémoire principale, sinon consommer moins.");
        } else if (l.StartsWith("LIMIT priority")) {
            f.Why = L.T("The console accepts 64 (first) to 191 (last), or 0x10000100 give or take 32.", "La console accepte de 64 (premier) à 191 (dernier), ou 0x10000100 à 32 près.");
            f.Try = L.T("Android and Unix priorities must be translated, not passed on.", "Les priorités d'Android ou d'Unix doivent être traduites, pas transmises.");
        } else if (l.StartsWith("LIMIT core")) {
            f.Why = L.T("A program has three cores: 0x10000, 0x20000 and 0x40000. The fourth belongs to the system.", "Un programme a trois cœurs : 0x10000, 0x20000 et 0x40000. Le quatrième est au système.");
            f.Try = L.T("Keep the mask inside 0x70000, or 0 for no preference.", "Garder le masque dans 0x70000, ou 0 sans préférence.");
        } else if (l.StartsWith("LIMIT stack") || l.StartsWith("LIMIT thread")) {
            f.Why = L.T("Each thread takes its stack from main memory, 4 KB at least.", "Chaque fil prend sa pile dans la mémoire principale, 4 Ko au moins.");
            f.Try = L.T("Check the stack size asked, and that finished threads are deleted.", "Vérifier la taille de pile demandée, et que les fils terminés sont supprimés.");
            string no = Bench.Arg(l, "code"); if (no != "?" && no != "0x80024302") f.Try = L.T("Not a lack of memory: the priority or the core asked is the likely cause.", "Ce n'est pas un manque de mémoire : la priorité ou le cœur demandé en est sans doute la cause.");
        } else if (l.StartsWith("LIMIT free")) {
            f.Why = L.T("The block number was no longer valid: a double free, or a number never set.", "Le numéro de bloc n'était plus valable : libéré deux fois, ou jamais renseigné.");
            f.Try = L.T("Set the number to -1 after freeing, and test it before.", "Mettre le numéro à -1 après la libération, et le tester avant.");
        } else if (l.StartsWith("LIMIT files")) {
            f.Why = L.T("This is Vitabench's own limit, not a figure from the console. It usually shows files never closed.", "C'est la limite de Vitabench, pas un chiffre de la console. Elle montre en général des fichiers jamais refermés.");
            f.Try = L.T("Look for an fopen without its fclose.", "Chercher un fopen sans son fclose.");
        } else if (l.StartsWith("ERROR budget")) {
            f.Why = L.T("The test ran with less memory than the console has: a refusal seen here may not happen there.", "L'essai a tourné avec moins de mémoire que la console : un refus vu ici peut ne pas s'y produire.");
            f.Try = L.T("Check main_kb in the profile, and the memory mode of the program (ATTRIBUTE2 in param.sfo).", "Vérifier main_kb dans le profil, et le mode mémoire du programme (ATTRIBUTE2 dans param.sfo).");
        } else if (l.StartsWith("ERROR")) {
            f.Why = L.T("Something Vitabench could not do for the program. The run may differ from the console after this point.", "Vitabench n'a pas pu rendre ce service au programme. La suite peut différer de la console.");
        }
        string caller = Bench.Arg(l, "caller");
        if (caller != "?") f.Try = (f.Try + L.T(" Asked from: arm-vita-eabi-addr2line -f -e program.elf ", " Demandé depuis : arm-vita-eabi-addr2line -f -e programme.elf ") + caller).Trim();
    }

    public static List<Finding> Findings(Bench b, Options o) {
        var r = new List<Finding>(); Profile g = b.Game;
        if (b.Crash != "") r.Add(new Finding { What = L.T("crash: ", "plantage : ") + b.Crash,
            Why = L.T("The program used an address it does not own, or ran something that is not code.", "Le programme a utilisé une adresse qui n'est pas à lui, ou exécuté autre chose que du code."),
            Try = b.Limits.Count == 0 && b.Missing.Count > 0 ? L.T("Suspect Vita3K first: it does not provide these functions the program called: ", "Soupçonner d'abord Vita3K : il ne fournit pas ces fonctions, appelées par le programme : ") + string.Join(", ", b.Missing.Take(6)) + "." : b.Limits.Count > 0 ? L.T("Look at the limits below first: a refused memory request that nobody tested is a frequent cause.", "Regarder d'abord les limites ci-dessous : une demande de mémoire refusée et non testée est une cause fréquente.")
                : L.T("The address is that of the .elf: addr2line gives the function. Vita3K can also be at fault: the end of vita3k.log tells what it was doing.", "L'adresse est celle du .elf : addr2line donne la fonction. Vita3K peut aussi être en cause : la fin de vita3k.log dit ce qu'il faisait.") });
        if (b.Stopped != "") r.Add(new Finding { What = L.T("the program stopped itself: ", "le programme s'est arrêté de lui-même : ") + b.Stopped, Why = L.T("This line of its log matches [stops] in the profile.", "Cette ligne de son journal répond à [stops] dans le profil.") });
        if (!b.LayerSeen) r.Add(new Finding { What = L.T("Vitabench could not get into the program: nothing was checked", "Vitabench n'a pas pu entrer dans le programme : rien n'a été contrôlé"),
            Why = L.T("Either the program did not start at all, or this Vita3K does not load plugins.", "Soit le programme n'a pas démarré du tout, soit ce Vita3K ne charge pas les greffons."),
            Try = L.T("Read the end of vita3k.log. Vitabench was checked with Vita3K ", "Lire la fin de vita3k.log. Vitabench a été vérifié avec Vita3K ") + Vita3K.Tested + (b.Version == "" ? "." : L.T("; this one is ", " ; celui-ci est ") + b.Version + ".") });
        string must = g.Get("game", "must_reach");
        if (must != null && !o.SelfTest && !b.Reached.Any(x => x.Key == must)) r.Add(new Finding { What = L.T("expected step not reached: ", "étape attendue non atteinte : ") + must,
            Why = L.T("The run lasted ", "L'essai a duré ") + N(Math.Round(b.Length)) + " s.",
            Try = L.T("Give it more time, or check the last lines of its log: ", "Laisser plus de temps, ou regarder les dernières lignes de son journal : ") + b.LastLine });
        foreach (var l in b.Limits) { var f = new Finding { What = What(l.Text), Time = l.Time, Count = l.Count, Raw = l.Text }; Advice(l.Text, f); r.Add(f); }
        double v;
        var off = o.SelfTest ? new List<Reference>() : g.References().Where(x => !b.Measured(x.Name, out v) || Math.Abs(v - x.Value) > x.Margin).ToList();
        if (off.Count > 0) r.Add(new Finding { What = off.Count + L.T(" value(s) differ from the console: ", " valeur(s) différente(s) de la console : ") + string.Join(", ", off.Select(x => x.Name + " " + (b.Measured(x.Name, out v) ? N(v) : L.T("not measured", "non mesuré")) + L.T(" instead of ", " au lieu de ") + N(x.Value))),
            Why = L.T("Either the program changed since the console was measured, or this run had other conditions, or the bench does not imitate this well enough.", "Soit le programme a changé depuis la mesure sur la console, soit cet essai avait d'autres conditions, soit le banc imite mal ce point."),
            Try = L.T("Measure again on the console with this same program before trusting either number.", "Refaire la mesure sur la console avec ce même programme avant de croire l'un ou l'autre nombre.") });
        return r;
    }
    public static string Verdict(Bench b, Options o) {
        int code = b.Code(o.SelfTest);
        string s = Meaning(code, o.SelfTest);
        if (!o.SelfTest && code == 1) { int n = b.Limits.Count; s += n > 1 ? L.T(" (", " (") + n + L.T(" different ones)", " différentes)") : ""; }
        return char.ToUpper(s[0]) + s.Substring(1) + ".";
    }

    // ---- the parts common to the text and the page
    static List<Part> Parts(Bench b, Options o) {
        var all = new List<Part>(); Profile g = b.Game;
        Func<string, Part> add = t => { var p = new Part { Title = t }; all.Add(p); return p; };

        Part s = add(L.T("Steps", "Étapes"));
        var steps = g.Patterns("steps");
        if (steps.Count == 0) s.Lines.Add(L.T("None: a profile can name lines of the program's log that prove how far it went.", "Aucune : un profil peut nommer des lignes du journal du programme qui prouvent jusqu'où il est allé."));
        foreach (var p in steps) { var r = b.Reached.Where(x => x.Key == p.Name).ToList(); s.Rows.Add(new[] { p.Name, r.Count > 0 ? N(Math.Round(r[0].Value, 1)) + " s" : L.T("not reached", "non atteinte") }); }
        if (b.Logs.Count > 0) s.Lines.Add(L.T("Text files written by the program, to use as log in a profile: ", "Fichiers texte écrits par le programme, à mettre comme log dans un profil : ") + string.Join(", ", b.Logs));

        s = add(L.T("Compared with the real console", "Comparaison avec la vraie console"));
        var refs = g.References();
        if (refs.Count == 0) s.Lines.Add(L.T("No comparison: there is no value measured on a console.", "Pas de comparaison : il n'y a aucune valeur mesurée sur une console."));
        else s.Head = new[] { "", L.T("bench", "banc"), "console", L.T("margin", "marge"), "" };
        foreach (var r in refs) {
            double v; bool known = b.Measured(r.Name, out v);
            s.Rows.Add(new[] { r.Name, known ? N(v) : "-", N(r.Value), N(r.Margin), !known ? L.T("not measured", "non mesuré") : v == r.Value ? L.T("same", "identique") : Math.Abs(v - r.Value) <= r.Margin ? L.T("within the margin", "dans la marge") : L.T("DIFFERENT", "DIFFÉRENT") });
        }

        s = add(L.T("Speed on the real console", "Vitesse sur la vraie console"));
        Speed(b, g, s.Lines.Add);

        if (b.Journal.Count > 0) { s = add(L.T("Journal", "Déroulement")); s.Lines.AddRange(b.Journal.Take(100)); if (b.Journal.Count > 100) s.Lines.Add("... +" + (b.Journal.Count - 100)); }

        s = add(L.T("What this run does NOT tell", "Ce que cet essai NE dit PAS"));
        s.Lines.Add(L.T("The frame rate seen here is the PC's. It says nothing about a Vita.", "La vitesse vue ici est celle du PC. Elle ne dit rien d'une Vita."));
        s.Lines.Add(L.T("Graphics chip speed and faults, cache effects, heat and firmware behaviour are not imitated.", "La vitesse et les défauts de la puce graphique, les caches, la chaleur et le firmware ne sont pas imités."));
        s.Lines.Add(L.T("Memory protections are always accepted here. Memory card speeds: see the README.", "Les protections mémoire sont toujours acceptées ici. Vitesses de la carte : voir le README."));
        if (b.Mode == "plugin") s.Lines.Add(L.T("Finished program: a full C heap (malloc) is not seen. Building with the layer shows it.", "Programme fini : un tas C plein (malloc) ne se voit pas. Une compilation avec la couche le montre."));
        s.Lines.Add(L.T("Vita3K has its own picture faults: check a doubtful one on a console before blaming the port.", "Vita3K a ses propres défauts d'image : vérifier sur une console avant d'accuser le portage."));
        if (b.Missing.Count > 0) s.Lines.Add(L.T("Functions Vita3K does not provide, called by the program: ", "Fonctions que Vita3K ne fournit pas, appelées par le programme : ") + string.Join(", ", b.Missing));

        s = add(L.T("Measured here", "Mesuré ici")); s.Folded = true;
        foreach (var kv in b.Values) s.Rows.Add(new[] { kv.Key, N(kv.Value) });
        foreach (var kv in b.State) s.Rows.Add(new[] { kv.Key, kv.Value });
        s.Lines.Add(L.T("draws, scenes, programs, textures, streams, uniforms: per frame, over the last second.", "draws, scenes, programs, textures, streams, uniforms : par image, sur la dernière seconde."));

        s = add(L.T("The layer's journal", "Journal de la couche")); s.Folded = true;
        s.Lines.AddRange(b.Events.Take(200)); if (b.Events.Count > 200) s.Lines.Add("... +" + (b.Events.Count - 200) + " (vita3k.log)");
        return all;
    }
    static List<string[]> Facts(Bench b, Options o) {
        var f = new List<string[]>();
        f.Add(new[] { L.T("Program", "Programme"), Path.GetFileName(b.Program.FilePath) + ", " + b.Program.TitleId });
        f.Add(new[] { L.T("Length", "Durée"), N(Math.Round(b.Length)) + " s" + (b.EndedAlone ? L.T(", ended by itself", ", terminé tout seul") + (b.ExitCode == "" ? "" : L.T(", code ", ", code ") + b.ExitCode) : "") });
        f.Add(new[] { L.T("Main memory at start", "Mémoire principale au départ"), b.Int("start.main_kb") > 0 ? Mb(b.Int("start.main_kb")) + (b.MainKb > 0 ? L.T(", as set", ", comme réglé") : L.T(", Vita3K's own figure, not checked on a console", ", chiffre de Vita3K non vérifié sur une console")) : L.T("unknown", "inconnue") });
        if (b.Memory.Count > 0) f.Add(new[] { L.T("Lowest seen, once a second", "Minimum vu, une fois par seconde"), Mb(b.Memory.Min(x => x.Main)) + L.T(" main, ", " principale, ") + Mb(b.Memory.Min(x => x.Video)) + L.T(" video", " vidéo") });
        f.Add(new[] { L.T("Memory card", "Carte mémoire"), b.Delays ? L.T("slowed down like the console's", "ralentie comme celle de la console") : L.T("at the PC's speed", "à la vitesse du PC") });
        f.Add(new[] { L.T("Checked from", "Contrôle"), b.Mode == "plugin" ? L.T("outside (finished program)", "de l'extérieur (programme fini)") : b.Mode == "link" ? L.T("inside (built with the layer)", "de l'intérieur (compilé avec la couche)") : L.T("nothing", "aucun") });
        if (o.SelfTest) f.Add(new[] { L.T("Self-test", "Auto-test"), b.SelfTestRules() + L.T(" rules caught; ", " règles vues ; ") + b.SelfTest });
        return f;
    }
    static string Heading(Bench b) { return b.Game.Name + (b.Game.Run == "" ? "" : " [" + b.Game.Run + "]") + " - " + b.Started.ToString("yyyy-MM-dd HH:mm:ss"); }

    // ---- as text
    public static string Text(Bench b, Options o) {
        var w = new StringBuilder(); var found = Findings(b, o);
        Action<string> title = s => { w.AppendLine(); w.AppendLine(s); w.AppendLine(new string('-', s.Length)); };
        w.AppendLine(Verdict(b, o) + "  [" + b.Code(o.SelfTest) + "]");
        w.AppendLine("Vitabench - " + Heading(b)); w.AppendLine();
        foreach (var f in Facts(b, o)) w.AppendLine("  " + f[0].PadRight(34) + f[1]);
        foreach (string s in b.Warnings) w.AppendLine("! " + s);
        title(L.T("What to look at", "Ce qu'il faut regarder"));
        if (found.Count == 0) w.AppendLine("  " + Nothing());
        foreach (var f in found.Take(40)) {
            w.AppendLine("* " + (double.IsNaN(f.Time) ? "" : N(Math.Round(f.Time, 1)) + " s: ") + f.What + (f.Count > 1 ? " (x" + f.Count + ")" : ""));
            if (!string.IsNullOrEmpty(f.Why)) w.AppendLine("    " + f.Why);
            if (!string.IsNullOrEmpty(f.Try)) w.AppendLine("    > " + f.Try);
        }
        if (found.Count > 40) w.AppendLine("  ... +" + (found.Count - 40));
        foreach (var p in Parts(b, o)) {
            title(p.Title);
            var rows = p.Rows.ToList(); if (p.Head != null) rows.Insert(0, p.Head);
            foreach (var r in rows) w.AppendLine("  " + (r[0].PadRight(34) + string.Join("", r.Skip(1).Take(3).Select(x => x.PadLeft(14))) + (r.Length > 4 ? "  " + r[4] : "")).TrimEnd());
            foreach (string l in p.Lines) w.AppendLine("  " + l);
        }
        return w.ToString();
    }
    static string Nothing() { return L.T("No limit was reached during this run. That is no proof that the program works on a console: see below what is not tested.", "Aucune limite atteinte pendant cet essai. Ce n'est pas la preuve que le programme marche sur une console : voir plus bas ce qui n'est pas testé."); }

    // ---- as a page: one file, nothing fetched from anywhere
    static string H(string s) { return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;"); }
    public static string Page(Bench b, Options o) {
        var w = new StringBuilder(); var found = Findings(b, o); int code = b.Code(o.SelfTest);
        w.Append("<!DOCTYPE html>\n<html lang=\"" + L.T("en", "fr") + "\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>" + H(b.Game.Name) + " - Vitabench</title>\n<style>" + Css + "</style></head><body><main>\n");
        w.Append("<p class=\"sub\">Vitabench - " + H(Heading(b)) + "</p>\n<h1><span class=\"mark m" + code + "\">" + (code == 0 ? "&#10003;" : code == 1 || code == 5 ? "!" : "&#10007;") + "</span>" + H(Verdict(b, o)) + "</h1>\n<dl>");
        foreach (var f in Facts(b, o)) w.Append("<div><dt>" + H(f[0]) + "</dt><dd>" + H(f[1]) + "</dd></div>");
        w.Append("</dl>\n");
        foreach (string s in b.Warnings) w.Append("<p class=\"warn\">! " + H(s) + "</p>\n");
        w.Append("<h2>" + H(L.T("What to look at", "Ce qu'il faut regarder")) + "</h2>\n");
        if (found.Count == 0) w.Append("<p>" + H(Nothing()) + "</p>\n");
        foreach (var f in found.Take(40)) w.Append("<article><h3>" + H(char.ToUpper(f.What[0]) + f.What.Substring(1)) + "</h3><p class=\"sub\">" + (double.IsNaN(f.Time) ? "" : H(L.T("at ", "à ") + N(Math.Round(f.Time, 1)) + " s")) + (f.Count > 1 ? H(L.T(", seen ", ", vu ") + f.Count + L.T(" times", " fois")) : "") + "</p>"
            + (string.IsNullOrEmpty(f.Why) ? "" : "<p>" + H(f.Why) + "</p>") + (string.IsNullOrEmpty(f.Try) ? "" : "<p><b>" + H(L.T("To try: ", "À essayer : ")) + "</b>" + H(f.Try) + "</p>") + "</article>\n");
        if (found.Count > 40) w.Append("<p>... +" + (found.Count - 40) + "</p>\n");
        if (b.Memory.Count > 1) {
            w.Append(Curve(b.Memory, "a", L.T("Free memory, in MB, second by second", "Mémoire libre, en Mo, seconde par seconde"), x => x.Main, x => x.Video));
            var pools = b.Memory.Where(x => x.PoolMain + x.PoolVideo > 0).ToList();
            if (pools.Count > 1) w.Append(Curve(pools, "b", L.T("Room left in the graphics pools, in MB", "Place restante dans les réserves graphiques, en Mo"), x => x.PoolMain, x => x.PoolVideo)
                + "<p class=\"sub\">" + H(L.T("vitaGL takes most of the memory at once and shares it out itself: this is the room the program really has for its textures.", "vitaGL prend l'essentiel de la mémoire d'un coup et la partage lui-même : voici la place dont le programme dispose vraiment pour ses textures.")) + "</p>\n");
        }
        if (b.Pictures.Count > 0) {
            w.Append("<h2>" + H(L.T("Pictures", "Images")) + "</h2>\n<div class=\"shots\">");
            int each = Math.Max(1, (b.Pictures.Count + 11) / 12); // twelve at most, spread over the run
            for (int i = 0; i < b.Pictures.Count; i += each) { string n = H(Path.GetFileName(b.Pictures[i])); w.Append("<figure><a href=\"" + n + "\"><img src=\"" + n + "\" alt=\"\"></a><figcaption>" + n.Replace(".png", "").TrimStart('0').PadLeft(2, '0') + "</figcaption></figure>"); }
            w.Append("</div>\n");
        }
        foreach (var p in Parts(b, o)) {
            w.Append(p.Folded ? "<details><summary>" + H(p.Title) + "</summary>" : "<h2>" + H(p.Title) + "</h2>");
            if (p.Rows.Count > 0) {
                w.Append("<div class=\"wide\"><table>"); if (p.Head != null) w.Append("<tr>" + string.Join("", p.Head.Select(x => "<th>" + H(x) + "</th>")) + "</tr>");
                foreach (var r in p.Rows) w.Append("<tr>" + string.Join("", r.Select(x => "<td>" + H(x) + "</td>")) + "</tr>"); w.Append("</table></div>");
            }
            if (p.Lines.Count > 0) w.Append(p.Folded && p.Lines.Count > 3 ? "<pre>" + H(string.Join("\n", p.Lines)) + "</pre>" : string.Join("", p.Lines.Select(x => "<p>" + H(x) + "</p>")));
            w.Append(p.Folded ? "</details>\n" : "\n");
        }
        w.Append("<p class=\"sub\">result.json, report.txt, vita3k.log" + (File.Exists(Path.Combine(b.Folder, "game.log")) ? ", game.log" : "") + "</p>\n</main></body></html>\n");
        return w.ToString();
    }

    // Free memory over time: one axis, two lines named at their end, a table for those who cannot see it.
    static string Curve(List<Sample> m, string id, string name, Func<Sample, int> one, Func<Sample, int> two) {
        double last = m[m.Count - 1].Time, first = Math.Min(m[0].Time, last - 1), top = Math.Max(1, m.Max(x => Math.Max(one(x), two(x))) / 1024.0);
        double step = new[] { 1, 2, 5, 10, 20, 50, 100, 200 }.FirstOrDefault(x => top / x <= 5); if (step == 0) step = 500; top = Math.Ceiling(top / step) * step;
        const double X0 = 46, X1 = 760, Y0 = 12, Y1 = 232;
        Func<double, double> x_ = t => X0 + (t - first) / (last - first) * (X1 - X0), y_ = kb => Y1 - kb / 1024 / top * (Y1 - Y0);
        var w = new StringBuilder("<h2>" + H(name) + "</h2>\n<div class=\"legend\"><span><i class=\"k1\"></i>" + H(L.T("Main memory", "Mémoire principale")) + "</span><span><i class=\"k2\"></i>" + H(L.T("Video memory", "Mémoire vidéo")) + "</span></div>\n<div class=\"wide\"><svg id=\"" + id + "\" viewBox=\"0 0 860 262\" role=\"img\" aria-label=\"" + H(name + L.T(". The table below holds the same numbers.", ". Le tableau dessous donne les mêmes nombres.")) + "\">");
        for (double v = 0; v <= top; v += step) w.Append("<line class=\"" + (v == 0 ? "axis" : "grid") + "\" x1=\"" + N(X0) + "\" x2=\"" + N(X1) + "\" y1=\"" + N(y_(v * 1024)) + "\" y2=\"" + N(y_(v * 1024)) + "\"/><text x=\"" + N(X0 - 8) + "\" y=\"" + N(y_(v * 1024) + 4) + "\" text-anchor=\"end\">" + N(v) + "</text>");
        double each = new[] { 1, 2, 5, 10, 30, 60, 120, 300, 600 }.FirstOrDefault(x => (last - first) / x <= 8); if (each == 0) each = Math.Ceiling((last - first) / 8);
        for (double t = Math.Ceiling(first / each) * each; t <= last; t += each) w.Append("<text x=\"" + N(x_(t)) + "\" y=\"" + N(Y1 + 20) + "\" text-anchor=\"middle\">" + N(t) + " s</text>");
        double y1 = y_(one(m[m.Count - 1])), y2 = y_(two(m[m.Count - 1])), l1 = y1, l2 = y2;
        if (Math.Abs(l1 - l2) < 16) { double mid = Math.Max(Y0 + 8, Math.Min(Y1 - 8, (l1 + l2) / 2)); l1 = mid + (y1 < y2 ? -8 : 8); l2 = mid + (y1 < y2 ? 8 : -8); }
        foreach (var s in new[] { new { K = "2", V = m.Select(two).ToList(), Y = y2, L = l2, T = L.T("video", "vidéo") }, new { K = "1", V = m.Select(one).ToList(), Y = y1, L = l1, T = L.T("main", "principale") } }) {
            w.Append("<polyline class=\"s" + s.K + "\" points=\"" + string.Join(" ", m.Select((p, i) => N(Math.Round(x_(p.Time), 1)) + "," + N(Math.Round(y_(s.V[i]), 1)))) + "\"/><circle class=\"d" + s.K + "\" cx=\"" + N(X1) + "\" cy=\"" + N(s.Y) + "\" r=\"4\"/><text class=\"end\" x=\"" + N(X1 + 10) + "\" y=\"" + N(s.L + 4) + "\">" + H(s.T) + " " + (s.V[m.Count - 1] / 1024).ToString() + "</text>");
        }
        w.Append("<line class=\"axis cross\" y1=\"" + N(Y0) + "\" y2=\"" + N(Y1) + "\" visibility=\"hidden\"/></svg><div class=\"tip\" hidden></div></div>\n");
        w.Append("<details><summary>" + H(L.T("The same as a table", "La même chose en tableau")) + "</summary><div class=\"wide\"><table><tr><th>s</th><th>" + H(L.T("main, KB", "principale, Ko")) + "</th><th>" + H(L.T("video, KB", "vidéo, Ko")) + "</th></tr>");
        int skip = Math.Max(1, m.Count / 120); for (int i = 0; i < m.Count; i += skip) w.Append("<tr><td>" + N(Math.Round(m[i].Time, 1)) + "</td><td>" + one(m[i]) + "</td><td>" + two(m[i]) + "</td></tr>");
        w.Append("</table></div></details>\n<script>{const D=[" + string.Join(",", m.Select(p => "[" + N(Math.Round(p.Time, 1)) + "," + one(p) + "," + two(p) + "," + N(Math.Round(x_(p.Time), 1)) + "]")) + "],W=[" + Quote(L.T("main ", "principale ")) + "," + Quote(L.T("video ", "vidéo ")) + "," + Quote(L.T(" MB", " Mo")) + "],S=document.getElementById('" + id + "');" + Script + "}</script>\n");
        return w.ToString();
    }
    const string Script = @"
const C=S.querySelector('.cross'),T=S.parentNode.querySelector('.tip');
S.addEventListener('pointermove',e=>{const r=S.getBoundingClientRect(),x=(e.clientX-r.left)*860/r.width;let b=D[0];for(const d of D)if(Math.abs(d[3]-x)<Math.abs(b[3]-x))b=d;
C.setAttribute('x1',b[3]);C.setAttribute('x2',b[3]);C.setAttribute('visibility','visible');T.hidden=false;T.textContent=b[0]+' s\n'+W[0]+(b[1]/1024).toFixed(1)+W[2]+'\n'+W[1]+(b[2]/1024).toFixed(1)+W[2];
const p=b[3]*r.width/860;T.style.left=(p>r.width*.7?p-T.offsetWidth-10:p+10)+'px';});
S.addEventListener('pointerleave',()=>{T.hidden=true;C.setAttribute('visibility','hidden');});";
    const string Css = @"
:root{color-scheme:light;--bg:#f9f9f9;--card:#fff;--ink:#191919;--soft:#666;--grid:#e7e7e7;--axis:#c2c2c2;--s1:#257de0;--s2:#f47230}
@media(prefers-color-scheme:dark){:root{color-scheme:dark;--bg:#0b0b0b;--card:#191919;--ink:#efefef;--soft:#9c9c9c;--grid:#303030;--axis:#474747;--s1:#338ced;--s2:#e76624}}
body{margin:0;background:var(--bg);color:var(--ink);font:15px/1.5 system-ui,'Segoe UI',sans-serif}main{max-width:900px;margin:0 auto;padding:28px 20px 60px}
h1{font-size:26px;line-height:1.25;margin:4px 0 20px}h2{font-size:18px;margin:36px 0 10px}h3{font-size:15px;margin:0}p{margin:6px 0}.sub{color:var(--soft);font-size:13px}.warn{font-weight:600}
.mark{display:inline-block;width:30px;height:30px;line-height:30px;margin-right:12px;border-radius:50%;text-align:center;font-size:18px;color:#fff;background:#dc3c3d}.m0{background:#0aac23}.m1,.m5{background:#fbb315;color:#0b0b0b}
dl{display:grid;grid-template-columns:repeat(auto-fit,minmax(240px,1fr));gap:12px 24px;margin:0}dt{color:var(--soft);font-size:13px}dd{margin:0}
article{background:var(--card);border-radius:8px;padding:14px 18px;margin:10px 0;overflow-wrap:anywhere}
.wide{position:relative;overflow-x:auto}svg{display:block;width:100%;min-width:600px;background:var(--card);border-radius:8px}svg text{fill:var(--soft);font-size:12px;font-variant-numeric:tabular-nums}svg .end{fill:var(--ink)}
.grid{stroke:var(--grid)}.axis{stroke:var(--axis)}polyline{fill:none;stroke-width:2;stroke-linejoin:round;stroke-linecap:round}.s1{stroke:var(--s1)}.s2{stroke:var(--s2)}circle{stroke:var(--card);stroke-width:2}.d1{fill:var(--s1)}.d2{fill:var(--s2)}
.legend{display:flex;gap:18px;font-size:13px;color:var(--soft);margin-bottom:6px}.legend i{display:inline-block;width:14px;height:2px;margin:0 6px 4px 0}.k1{background:var(--s1)}.k2{background:var(--s2)}
.tip{position:absolute;top:14px;pointer-events:none;white-space:pre;background:var(--card);border:1px solid var(--axis);border-radius:6px;padding:6px 10px;font-size:13px}
table{border-collapse:collapse;font-size:13px;font-variant-numeric:tabular-nums}td,th{padding:4px 18px 4px 0;text-align:left;border-bottom:1px solid var(--grid)}th{color:var(--soft);font-weight:500}
.shots{display:grid;grid-template-columns:repeat(auto-fill,minmax(260px,1fr));gap:12px}figure{margin:0}img{width:100%;border-radius:6px;display:block}figcaption{color:var(--soft);font-size:13px}
details{margin:12px 0}summary{cursor:pointer;font-weight:600}pre{overflow-x:auto;font:12px/1.5 Consolas,monospace;background:var(--card);padding:12px;border-radius:8px}";

    static void Speed(Bench b, Profile g, Action<string> line) {
        double fix = g.Number("time", "fixed_ms", double.NaN), per = g.Number("time", "per_unit_ms", double.NaN), lo = g.Number("time", "min", double.NaN), hi = g.Number("time", "max", double.NaN), err = g.Number("time", "error_percent", double.NaN);
        string what = g.Get("time", "count");
        if (what == null || double.IsNaN(fix + per + lo + hi + err)) {
            line(L.T("No estimate: there is no formula fitted on measurements of this program on a console.", "Pas d'estimation : il n'y a pas de formule réglée sur des mesures de ce programme sur une console."));
            line(L.T("docs/calibration.md explains how to make one. Another program's formula does not apply.", "docs/calibration.fr.md explique comment en faire une. Celle d'un autre programme ne vaut rien ici."));
            return;
        }
        line(L.T("ESTIMATE from the number of ", "ESTIMATION d'après le nombre de ") + what + " : " + N(fix) + " ms + " + N(per) + " ms x " + what);
        foreach (var c in b.Counted.Skip(Math.Max(0, b.Counted.Count - 30))) {
            double ms = fix + per * c.Value, a = ms * (1 - err / 100), z = ms * (1 + err / 100);
            string s = N(Math.Round(c.Key)).PadLeft(6) + " s " + N(c.Value).PadLeft(6) + "  ";
            if (c.Value < lo || c.Value > hi) line(s + L.T("outside the measured range (", "hors du domaine mesuré (") + N(lo) + "-" + N(hi) + ")");
            else line(s + ms.ToString("0.0", CultureInfo.InvariantCulture) + " ms (" + a.ToString("0.0", CultureInfo.InvariantCulture) + "-" + z.ToString("0.0", CultureInfo.InvariantCulture) + ") : "
                + (z <= 16.7 ? L.T("60 frames/s likely", "60 images/s probables") : L.T("about ", "environ ") + (1000 / z).ToString("0") + "-" + Math.Min(60, 1000 / a).ToString("0") + L.T(" frames/s", " images/s")));
        }
        line(L.T("Margin: ", "Marge : ") + N(err) + " %. " + (g.Get("time", "note") ?? ""));
        line(L.T("A gain from faster code does NOT show here: measure it on the console.", "Le gain d'un code plus rapide ne se voit PAS ici : le mesurer sur la console."));
    }

    public static string Meaning(int code, bool selfTest) {
        if (selfTest) return code == 0 ? L.T("every rule was caught", "toutes les règles ont été vues") : L.T("the self-test FAILED", "l'auto-test a ÉCHOUÉ");
        switch (code) {
            case 0: return L.T("no limit reached", "aucune limite atteinte");
            case 1: return L.T("a limit of the console was exceeded", "une limite de la console a été dépassée");
            case 2: return L.T("setup problem, nothing was run", "problème de réglage, rien n'a été lancé");
            case 3: return L.T("the program crashed or stopped itself", "le programme a planté ou s'est arrêté de lui-même");
            case 4: return L.T("the program did not get as far as expected", "le programme n'est pas allé aussi loin que prévu");
            case 5: return L.T("different from the values of the console", "différent des valeurs de la console");
            default: return "?";
        }
    }

    // ---- as JSON, always in English, without any path of the PC
    static readonly string[] Codes = { "ok", "limit", "setup", "crash", "not_reached", "differs" };
    static Dictionary<string, object> Map(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }
    static object Number(string s) { double d; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? (object)d : s; }
    public static string Json(Bench b, Options o) {
        int code = b.Code(o.SelfTest); double v; bool fr = L.French;
        L.French = false; var found = Findings(b, o); L.French = fr;
        return Write(Map("format", 1, "result", o.SelfTest && code != 0 ? "selftest_failed" : Codes[code], "code", code, "name", b.Game.Name, "program", Path.GetFileName(b.Program.FilePath), "title_id", b.Program.TitleId,
            "profile", b.Game.FromFile ? b.Game.Id : null, "run", b.Game.Run, "started", b.Started.ToString("s"), "seconds", Math.Round(b.Length, 1), "ended_alone", b.EndedAlone, "exit_code", b.ExitCode == "" ? null : b.ExitCode,
            "mode", b.Mode, "vita3k", b.Version, "main_kb_asked", b.MainKb, "card_delays", b.Delays, "crash", b.Crash, "stopped", b.Stopped, "selftest", b.SelfTest,
            "findings", found.Select(f => (object)Map("what", f.What, "try", f.Try, "at_s", double.IsNaN(f.Time) ? null : (object)f.Time, "count", f.Count, "raw", f.Raw)).ToList(),
            "steps", b.Game.Patterns("steps").ToDictionary(p => p.Name, p => b.Reached.Any(x => x.Key == p.Name) ? (object)Math.Round(b.Reached.First(x => x.Key == p.Name).Value, 1) : null),
            "measures", b.Values.ToDictionary(x => x.Key, x => (object)x.Value), "state", b.State.ToDictionary(x => x.Key, x => Number(x.Value)),
            "reference", b.Game.References().Select(r => (object)Map("name", r.Name, "bench", b.Measured(r.Name, out v) ? (object)v : null, "console", r.Value, "margin", r.Margin, "ok", b.Measured(r.Name, out v) && Math.Abs(v - r.Value) <= r.Margin)).ToList(),
            "lowest_main_kb", b.Memory.Count == 0 ? null : (object)b.Memory.Min(x => x.Main), "lowest_video_kb", b.Memory.Count == 0 ? null : (object)b.Memory.Min(x => x.Video),
            "memory", b.Memory.Select(m => (object)new List<object> { Math.Round(m.Time, 1), m.Main, m.Video, b.State.ContainsKey("heap_kb") ? (object)m.Heap : null }).ToList(), "memory_columns", new List<object> { "s", "main_kb", "video_kb", "heap_kb" },
            "not_provided_by_vita3k", b.Missing.Cast<object>().ToList(), "pictures", b.Pictures.Select(p => (object)Path.GetFileName(p)).ToList(), "warnings", b.Warnings.Cast<object>().ToList()), 0) + "\n";
    }
    static string Quote(string s) {
        var w = new StringBuilder("\"");
        foreach (char c in s) if (c == '"' || c == '\\') w.Append('\\').Append(c); else if (c < 32 || c == '<') w.Append("\\u" + ((int)c).ToString("x4")); else w.Append(c);
        return w.Append('"').ToString();
    }
    static string Write(object o, int depth) {
        if (o == null) return "null";
        if (o is string) return Quote((string)o);
        if (o is bool) return (bool)o ? "true" : "false";
        string pad = new string(' ', depth * 2 + 2), end = "\n" + new string(' ', depth * 2);
        var d = o as Dictionary<string, object>; var l = o as List<object>;
        if (d != null) return d.Count == 0 ? "{}" : "{\n" + string.Join(",\n", d.Select(x => pad + Quote(x.Key) + ": " + Write(x.Value, depth + 1))) + end + "}";
        if (l != null) return l.Count == 0 ? "[]" : l[0] is Dictionary<string, object> || l[0] is List<object> ? "[\n" + string.Join(",\n", l.Select(x => pad + Write(x, depth + 1))) + end + "]" : "[" + string.Join(", ", l.Select(x => Write(x, depth + 1))) + "]";
        return Convert.ToString(o, CultureInfo.InvariantCulture);
    }

    // ---- two runs side by side, from their result.json
    static Dictionary<string, object> Load(string folder) {
        string f = Path.Combine(folder, "result.json");
        if (!File.Exists(f)) throw new SetupError(L.T("No result.json in ", "Pas de result.json dans ") + folder);
        try { return (Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 1 << 28 }.DeserializeObject(File.ReadAllText(f)); }
        catch (Exception) { throw new SetupError(L.T("Unreadable result.json in ", "result.json illisible dans ") + folder); }
    }
    static object Of(Dictionary<string, object> d, string k) { object o; return d.TryGetValue(k, out o) ? o : null; }
    static string Show(object o) { return o == null ? "-" : o is string ? (string)o == "" ? "-" : (string)o : N(Convert.ToDouble(o, CultureInfo.InvariantCulture)); }
    public static string Compare(string before, string after) {
        var a = Load(before); var b = Load(after); var w = new StringBuilder();
        Action<string> title = s => { w.AppendLine(); w.AppendLine(s); w.AppendLine(new string('-', s.Length)); };
        Action<string, object, object> row = (n, x, y) => {
            double p, q; string gap = Show(x) == Show(y) ? "=" : double.TryParse(Show(x), NumberStyles.Float, CultureInfo.InvariantCulture, out p) && double.TryParse(Show(y), NumberStyles.Float, CultureInfo.InvariantCulture, out q) ? (q > p ? "+" : "") + N(q - p) : L.T("changed", "changé");
            w.AppendLine("  " + n.PadRight(32) + Show(x).PadLeft(16) + Show(y).PadLeft(16) + gap.PadLeft(14));
        };
        Func<Dictionary<string, object>, string> name = d => Show(Of(d, "name")) + (Show(Of(d, "run")) == "-" ? "" : " [" + Of(d, "run") + "]") + ", " + Show(Of(d, "started")).Replace('T', ' ');
        Func<Dictionary<string, object>, Dictionary<string, object>> found = d => { var r = new Dictionary<string, object>(); foreach (object o in (IEnumerable)Of(d, "findings")) { var f = (Dictionary<string, object>)o; r[Key(f)] = Show(Of(f, "raw")) == "-" ? Show(Of(f, "what")) : What(Show(Of(f, "raw"))); } return r; };
        var fa = found(a); var fb = found(b);
        var gone = fa.Where(x => !fb.ContainsKey(x.Key)).ToList(); var born = fb.Where(x => !fa.ContainsKey(x.Key)).ToList();
        int ca = Convert.ToInt32(Of(a, "code")), cb = Convert.ToInt32(Of(b, "code"));
        w.AppendLine(born.Count > 0 ? born.Count + L.T(" new problem(s), ", " problème(s) en plus, ") + gone.Count + L.T(" gone.", " en moins.") : gone.Count > 0 ? gone.Count + L.T(" problem(s) gone, none new.", " problème(s) en moins, aucun nouveau.") : L.T("Same problems in both runs.", "Mêmes problèmes dans les deux essais."));
        w.AppendLine("A  " + name(a) + "  [" + ca + ", " + Meaning(ca, false) + "]"); w.AppendLine("B  " + name(b) + "  [" + cb + ", " + Meaning(cb, false) + "]");
        if (Show(Of(a, "title_id")) != Show(Of(b, "title_id"))) w.AppendLine("! " + L.T("These are two different programs.", "Ce sont deux programmes différents."));
        if (Show(Of(a, "main_kb_asked")) != Show(Of(b, "main_kb_asked"))) w.AppendLine("! " + L.T("Main memory was not set the same way.", "La mémoire principale n'était pas réglée pareil."));
        if (Math.Abs(Convert.ToDouble(Of(a, "seconds")) - Convert.ToDouble(Of(b, "seconds"))) > 10) w.AppendLine("! " + L.T("The runs do not last the same time: totals are not comparable.", "Les essais n'ont pas la même durée : les totaux ne se comparent pas."));
        if (born.Count > 0) { title(L.T("New in B", "Nouveau dans B")); foreach (var x in born) w.AppendLine("  + " + x.Value); }
        if (gone.Count > 0) { title(L.T("Gone in B", "Disparu dans B")); foreach (var x in gone) w.AppendLine("  - " + x.Value); }
        title(L.T("Numbers", "Nombres")); w.AppendLine("  " + "".PadRight(32) + "A".PadLeft(16) + "B".PadLeft(16) + L.T("change", "écart").PadLeft(14));
        row(L.T("lowest main memory, KB", "mémoire principale mini, Ko"), Of(a, "lowest_main_kb"), Of(b, "lowest_main_kb")); row(L.T("lowest video memory, KB", "mémoire vidéo mini, Ko"), Of(a, "lowest_video_kb"), Of(b, "lowest_video_kb"));
        foreach (string part in new[] { "steps", "measures", "state" }) {
            var x = (Dictionary<string, object>)Of(a, part); var y = (Dictionary<string, object>)Of(b, part);
            foreach (string k in x.Keys.Union(y.Keys)) row(k + (part == "steps" ? ", s" : ""), Of(x, k), Of(y, k));
        }
        return w.ToString();
    }
    static string Key(Dictionary<string, object> f) { return Regex.Replace(Show(Of(f, "raw")) == "-" ? Show(Of(f, "what")) : Show(Of(f, "raw")), @"\b(wanted_kb|free_kb|used_kb|bytes|caller|block|address)=\S+|0x[0-9a-f]+", ""); }

    // Every form of the report, beside the logs and pictures. Gives back the page.
    public static string Save(Bench b, Options o) {
        File.WriteAllText(Path.Combine(b.Folder, "report.txt"), Text(b, o), new UTF8Encoding(true));
        File.WriteAllText(Path.Combine(b.Folder, "result.json"), Json(b, o), new UTF8Encoding(false));
        string page = Path.Combine(b.Folder, "report.html"); File.WriteAllText(page, Page(b, o), new UTF8Encoding(false));
        return page;
    }
}
