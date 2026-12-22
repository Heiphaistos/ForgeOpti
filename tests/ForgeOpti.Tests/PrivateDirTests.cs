using System.Security.AccessControl;
using System.Security.Principal;
using ForgeOpti.Core;
using Xunit;

public class PrivateDirTests
{
    [Fact]
    public void Ensure_ne_laisse_que_SYSTEM_et_Administrateurs()
    {
        var d = Path.Combine(Path.GetTempPath(), "fo-priv-" + Guid.NewGuid().ToString("N"));
        PrivateDir.Ensure(d);
        try
        {
            var sec = new DirectoryInfo(d).GetAccessControl();
            Assert.True(sec.AreAccessRulesProtected);
            var sids = sec.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Select(r => r.IdentityReference.Value).ToHashSet();
            Assert.Equal(new[] { "S-1-5-18", "S-1-5-32-544" }.ToHashSet(), sids);
        }
        finally
        {
            var s = new DirectorySecurity(); s.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(d).SetAccessControl(s); Directory.Delete(d, true);
        }
    }

    [Fact]
    public void Jonction_refusee_sans_toucher_a_la_cible()
    {
        var root = Directory.CreateTempSubdirectory("fo-pd-").FullName;
        var cible = Directory.CreateDirectory(Path.Combine(root, "cible")).FullName;
        var lien = Path.Combine(root, "donnees");
        try
        {
            var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{lien}\" \"{cible}\"") { CreateNoWindow = true, UseShellExecute = false })!;
            p.WaitForExit();
            Assert.True(Directory.Exists(lien));
            Assert.Throws<LinkRefusedException>(() => PrivateDir.Ensure(lien));
            Assert.Empty(Directory.EnumerateFileSystemEntries(cible));
            Assert.False(new DirectoryInfo(cible).GetAccessControl().AreAccessRulesProtected);
        }
        finally
        {
            if (Directory.Exists(lien)) Directory.Delete(lien); // retire la jonction seule
            Directory.Delete(root, true);
        }
    }
}
