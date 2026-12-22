using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ForgeOpti.Core;

/// <summary>
/// Suppression liée au handle, sans course possible : le fichier est ouvert (sans suivre un lien en dernier élément),
/// son chemin réel est lu SUR LE HANDLE, et il n'est supprimé que s'il est bien sous la racine nettoyée.
/// Une jonction glissée entre l'énumération et la suppression (processus non élevé dans %TEMP%) mène ailleurs : refusé.
/// </summary>
static class SafeDelete
{
    const uint Delete = 0x10000, ReadAttributes = 0x80, ShareAll = 7, OpenExisting = 3, OpenReparsePoint = 0x200000, BackupSemantics = 0x02000000;
    const int FileDispositionInfo = 4;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle h, char[] buf, uint len, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle h, int cls, ref byte info, uint size);

    static SafeFileHandle Open(string path, uint access) =>
        CreateFileW(path, access, ShareAll, IntPtr.Zero, OpenExisting, OpenReparsePoint | BackupSemantics, IntPtr.Zero);

    static string? Final(SafeFileHandle h)
    {
        var buf = new char[32768];
        var n = GetFinalPathNameByHandleW(h, buf, (uint)buf.Length, 0);
        return n == 0 || n >= buf.Length ? null : new string(buf, 0, (int)n);
    }

    /// <summary>Chemin réel d'un dossier racine (null si introuvable).</summary>
    public static string? RealPath(string path) { using var h = Open(path, ReadAttributes); return h.IsInvalid ? null : Final(h); }

    /// <summary>Supprime le fichier (ou dossier vide) seulement si son chemin réel est sous <paramref name="realRoot"/>.</summary>
    public static bool Under(string path, string realRoot)
    {
        using var h = Open(path, Delete | ReadAttributes);
        if (h.IsInvalid) return false;
        var real = Final(h);
        if (real is null || !real.StartsWith(realRoot.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return false;
        byte yes = 1;
        return SetFileInformationByHandle(h, FileDispositionInfo, ref yes, 1);
    }
}
