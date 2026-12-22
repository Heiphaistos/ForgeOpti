using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

// Aucun assistant, aucune installation : extrait l'appli une seule fois par version, puis la lance directement.
// Vraiment portable : tout reste à côté du .exe (ForgeOpti-fichiers\app = appli extraite, \donnees = état, réglages, journal).
// Rien dans %LOCALAPPDATA% ni ProgramData : on retire le dossier pour garder la machine (celle du client) propre.
var asm = Assembly.GetExecutingAssembly();
var version = asm.GetName().Version?.ToString(3) ?? "0";
var root = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory, "ForgeOpti-fichiers");
var target = Path.Combine(root, "app", version);
var data = Path.Combine(root, "donnees");
var exe = Path.Combine(target, "ForgeOpti.exe");
var marker = Path.Combine(target, ".extrait");

try
{
    using var mutex = new Mutex(false, @"Global\ForgeOptiPortableExtract");
    mutex.WaitOne();
    try
    {
        // Dossier pré-créé par un processus non élevé (faux .extrait + faux exe) : propriétaire non admin -> on ré-extrait.
        if (!File.Exists(marker) || !Acl.IsAdminOwned(target))
        {
            // 1re exécution : petite fenêtre d'attente (l'extraction peut prendre quelques secondes), messages pompés pendant le travail.
            var splash = Native.Splash("ForgeOpti — première exécution : préparation des fichiers, quelques secondes…");
            var work = Task.Run(() =>
            {
                using var res = asm.GetManifestResourceStream("payload.br") ?? throw new InvalidDataException("charge utile absente");
                using var br = new BrotliStream(res, CompressionMode.Decompress);
                using var ms = new MemoryStream();
                br.CopyTo(ms); ms.Position = 0;
                if (Directory.Exists(target)) Directory.Delete(target, true);
                Directory.CreateDirectory(target);
                Acl.AdminOnly(target); // avant d'écrire : un processus non élevé ne peut pas remplacer l'exe que l'on lance en admin
                new ZipArchive(ms).ExtractToDirectory(target, true);
                File.WriteAllText(marker, version);
                Cleanup.OldVersions(Path.Combine(root, "app"), version);
            });
            Native.Pump(work);
            Native.DestroyWindow(splash);
            work.GetAwaiter().GetResult();
        }
    }
    finally { mutex.ReleaseMutex(); }

    Directory.CreateDirectory(data);
    Cleanup.MigrateAndRemoveLegacy(data);
    var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = target };
    psi.Environment["FORGEOPTI_DATA"] = data; // lu par ForgeOpti.Core.Log : état/réglages/journal dans le dossier portable
    Process.Start(psi);
}
catch (Exception e)
{
    Native.MessageBoxW(IntPtr.Zero, "ForgeOpti n'a pas pu démarrer :\n" + e.Message, "ForgeOpti", 0x10);
}

static class Acl
{
    /// <summary>ACL SYSTEM + Administrateurs seulement, héritage coupé. Sans effet (silencieux) sur FAT/exFAT, qui n'a pas d'ACL.</summary>
    public static void AdminOnly(string dir)
    {
        try
        {
            var sec = new DirectorySecurity();
            sec.SetAccessRuleProtection(true, false);
            sec.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
            foreach (var t in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
                sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(t, null), FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(dir).SetAccessControl(sec);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or PlatformNotSupportedException or InvalidOperationException) { /* clé USB FAT : pas d'ACL possible */ }
    }

    /// <summary>Propriétaire = Administrateurs ou SYSTEM. FAT/exFAT (pas d'ACL) : vrai, rien à vérifier (l'exe portable y est aussi modifiable).</summary>
    public static bool IsAdminOwned(string dir)
    {
        try
        {
            var owner = new DirectoryInfo(dir).GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            return owner is not null && (owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || owner.IsWellKnown(WellKnownSidType.LocalSystemSid));
        }
        catch (DirectoryNotFoundException) { return false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or PlatformNotSupportedException or InvalidOperationException) { return true; }
    }
}

static class Cleanup
{
    /// <summary>Anciennes versions extraites : supprimées (régénérables depuis l'exe).</summary>
    public static void OldVersions(string appDir, string keep)
    {
        foreach (var d in Directory.EnumerateDirectories(appDir))
            if (!string.Equals(Path.GetFileName(d), keep, StringComparison.OrdinalIgnoreCase) && !new DirectoryInfo(d).Attributes.HasFlag(FileAttributes.ReparsePoint))
                try { Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Ancien emplacement (avant 0.7.0) : %LOCALAPPDATA%\ForgeOpti-Portable (extraction, régénérable : supprimée) et
    /// ProgramData\ForgeOpti (état de restauration du registre, réglages, profils : COPIÉS dans le dossier portable s'ils y manquent,
    /// jamais supprimés : la version installée peut s'en servir).
    /// </summary>
    public static void MigrateAndRemoveLegacy(string data)
    {
        var oldData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ForgeOpti");
        foreach (var f in new[] { "state.json", "settings.json", "profiles.json" })
        {
            var src = Path.Combine(oldData, f); var dst = Path.Combine(data, f);
            try { if (File.Exists(src) && !File.Exists(dst)) File.Copy(src, dst); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        var oldExtract = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ForgeOpti-Portable");
        try { if (Directory.Exists(oldExtract) && !new DirectoryInfo(oldExtract).Attributes.HasFlag(FileAttributes.ReparsePoint)) Directory.Delete(oldExtract, true); }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    struct Msg { public IntPtr hwnd; public uint message; public UIntPtr wParam; public IntPtr lParam; public uint time; public int x, y; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int MessageBoxW(IntPtr h, string text, string caption, uint type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(uint ex, string cls, string text, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern bool PeekMessageW(out Msg m, IntPtr h, uint min, uint max, uint remove);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref Msg m);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref Msg m);

    /// <summary>Fenêtre « STATIC » native (sans classe à enregistrer), centrée, toujours au premier plan.</summary>
    public static IntPtr Splash(string text)
    {
        const int w = 520, h = 70;
        // WS_POPUP | WS_VISIBLE | WS_BORDER | SS_CENTER | SS_CENTERIMAGE ; WS_EX_TOPMOST | WS_EX_TOOLWINDOW
        return CreateWindowExW(0x8 | 0x80, "STATIC", text, 0x80000000 | 0x10000000 | 0x800000 | 0x1 | 0x200,
            (GetSystemMetrics(0) - w) / 2, (GetSystemMetrics(1) - h) / 2, w, h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
    }

    public static void Pump(Task work)
    {
        while (!work.IsCompleted)
        {
            while (PeekMessageW(out var m, IntPtr.Zero, 0, 0, 1)) { TranslateMessage(ref m); DispatchMessageW(ref m); }
            Thread.Sleep(30);
        }
    }
}
