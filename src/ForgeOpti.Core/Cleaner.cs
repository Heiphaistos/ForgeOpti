namespace ForgeOpti.Core;

/// <summary>Élément de nettoyage. Irréversible par nature : ne touche que des caches/temporaires régénérés par Windows.</summary>
public sealed record CleanItem(string Id, string Name, string Description, Func<IEnumerable<string>> Dirs, string? Pattern = null, Action? Special = null);

public static class Cleaner
{
    static string Env(string n) => Environment.GetEnvironmentVariable(n) ?? "";
    static string Win => Env("SystemRoot");
    static string Local => Env("LOCALAPPDATA");
    static string PData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    static IEnumerable<string> BrowserCaches(string root) =>
        Directory.Exists(root)
            ? Directory.EnumerateDirectories(root).SelectMany(p => new[] { "Cache", "Code Cache", "GPUCache" }.Select(c => Path.Combine(p, c)))
            : [];

    public static IReadOnlyList<CleanItem> Items { get; } =
    [
        new("temp-user", "Fichiers temporaires (utilisateur)", "Dossier %TEMP% de la session.", () => [Path.GetTempPath()]),
        new("temp-windows", "Fichiers temporaires (Windows)", "C:\\Windows\\Temp.", () => [Path.Combine(Win, "Temp")]),
        new("maj-cache", "Cache de Windows Update", "Paquets déjà installés dans SoftwareDistribution\\Download.", () => [Path.Combine(Win, "SoftwareDistribution", "Download")]),
        new("livraison", "Cache d'optimisation de la distribution", "Fichiers partagés en pair-à-pair par Windows.", () => [Path.Combine(Win, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache")]),
        new("miniatures", "Cache des miniatures et icônes", "Reconstruit automatiquement par l'Explorateur.", () => [Path.Combine(Local, "Microsoft", "Windows", "Explorer")], "*cache*.db"),
        new("rapports-erreurs", "Rapports d'erreurs et vidages mémoire", "WER, CrashDumps, Minidump.", () => [Path.Combine(PData, "Microsoft", "Windows", "WER", "ReportArchive"), Path.Combine(PData, "Microsoft", "Windows", "WER", "ReportQueue"), Path.Combine(Local, "CrashDumps"), Path.Combine(Win, "Minidump")]),
        new("cache-edge", "Cache de Microsoft Edge", "Cache, Code Cache, GPUCache (les mots de passe et cookies ne sont pas touchés).", () => BrowserCaches(Path.Combine(Local, "Microsoft", "Edge", "User Data"))),
        new("cache-chrome", "Cache de Google Chrome", "Cache, Code Cache, GPUCache (les mots de passe et cookies ne sont pas touchés).", () => BrowserCaches(Path.Combine(Local, "Google", "Chrome", "User Data"))),
        new("corbeille", "Corbeille", "Vide la corbeille de tous les disques.", () => [], null, () => Engine.Ps("Clear-RecycleBin -Force -ErrorAction SilentlyContinue")),
        new("dns", "Cache DNS", "Vide le cache de résolution de noms.", () => [], null, () => Engine.Ps("ipconfig /flushdns | Out-Null")),
        new("composants", "Composants Windows obsolètes (WinSxS)", "DISM /StartComponentCleanup : long, sans risque.", () => [], null, () => Engine.Ps("Dism.exe /Online /Cleanup-Image /StartComponentCleanup | Out-Null")),
    ];

    // Jonctions/liens symboliques ignorés : un processus non élevé ne doit pas pouvoir faire supprimer
    // par l'admin des fichiers hors du dossier nettoyé (jonction placée dans %TEMP%).
    static EnumerationOptions Opts(bool recurse) => new()
    {
        RecurseSubdirectories = recurse,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
        IgnoreInaccessible = true,
    };

    static IEnumerable<string> Roots(CleanItem it) =>
        it.Dirs().Where(Directory.Exists).Where(d => !File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint));

    static IEnumerable<string> Files(CleanItem it) => Roots(it).SelectMany(d => FilesIn(it, d));

    static IEnumerable<string> FilesIn(CleanItem it, string d)
    {
        try { return Directory.EnumerateFiles(d, it.Pattern ?? "*", Opts(it.Pattern is null)); }
        catch { return []; }
    }

    public static long Measure(CleanItem it)
    {
        long n = 0;
        foreach (var f in Files(it)) { try { n += new FileInfo(f).Length; } catch { /* fichier disparu */ } }
        return n;
    }

    /// <summary>Supprime au mieux (les fichiers verrouillés sont ignorés). Retourne les octets libérés.</summary>
    public static long Clean(CleanItem it)
    {
        long freed = 0;
        foreach (var root in Roots(it).ToList())
        {
            var real = SafeDelete.RealPath(root);
            if (real is null) continue;
            foreach (var f in FilesIn(it, root).ToList())
            {
                try { var len = new FileInfo(f).Length; if (SafeDelete.Under(f, real)) freed += len; } catch { /* disparu ou verrouillé : ignoré */ }
            }
            if (it.Pattern is null)
                foreach (var sub in SafeDirs(root)) SafeDelete.Under(sub, real); // dossier non vide : refusé par Windows, ignoré
        }
        it.Special?.Invoke();
        return freed;
    }

    static IEnumerable<string> SafeDirs(string d)
    {
        try { return Directory.EnumerateDirectories(d, "*", Opts(true)).OrderByDescending(x => x.Length).ToList(); }
        catch { return []; }
    }
}
