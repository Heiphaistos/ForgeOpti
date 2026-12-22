using System.Security.AccessControl;
using System.Security.Principal;

namespace ForgeOpti.Core;

/// <summary>Dossier réservé à SYSTEM et aux administrateurs (héritage coupé) : état, réglages, journal, staging des mises à jour.</summary>
public static class PrivateDir
{
    static readonly SecurityIdentifier System = new(WellKnownSidType.LocalSystemSid, null);
    static readonly SecurityIdentifier Admins = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    /// <summary>Crée le dossier s'il manque, puis (ré)impose l'ACL admin/SYSTEM et reprend la propriété des fichiers qu'il contient déjà.</summary>
    public static string Ensure(string path)
    {
        var di = Directory.CreateDirectory(path);
        // Jonction/lien posé à l'avance par un utilisateur standard (dossier lui-même ou son parent, ex. ForgeOpti-fichiers) :
        // l'appli élevée réécrirait les ACL du dossier cible et y écrirait. Refus net.
        // Parent vérifié seulement s'il appartient à l'appli (ForgeOpti-fichiers du portable) : un point de montage légitime
        // plus haut (ProgramData redirigé, volume monté) ne bloque pas l'appli.
        var parent = di.Parent is { Name: "ForgeOpti-fichiers" } p ? p : null;
        foreach (var d in new[] { di, parent })
            if (d is not null && d.Exists && d.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new LinkRefusedException(d.FullName);
        var sec = new DirectorySecurity();
        sec.SetAccessRuleProtection(true, false);
        foreach (var sid in new[] { System, Admins })
            sec.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        try { sec.SetOwner(Admins); } catch (InvalidOperationException) { /* non élevé : le propriétaire reste le créateur */ }
        di.SetAccessControl(sec);
        // Fichiers pré-créés par un utilisateur standard : on retire leurs ACL explicites pour qu'ils héritent de l'ACL du dossier.
        // Sous-dossiers en jonction ignorés (ne pas suivre un lien vers l'extérieur).
        var opts = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        foreach (var f in di.EnumerateFiles("*", opts))
        {
            var fs = new FileSecurity();
            try { fs.SetOwner(Admins); } catch (InvalidOperationException) { }
            fs.SetAccessRuleProtection(false, false);
            f.SetAccessControl(fs);
        }
        return path;
    }
}

/// <summary>Dossier de données posé en lien/jonction : jamais avalée par les « best-effort » (Log.Dir échoue, rien n'est écrit).</summary>
public sealed class LinkRefusedException(string path) : Exception($"Dossier de données refusé : {path} est un lien ou une jonction. ForgeOpti ne s'exécute pas.");
