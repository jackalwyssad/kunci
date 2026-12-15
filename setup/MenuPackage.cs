using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using Windows.Foundation;
using Windows.Management.Deployment;

namespace Kunci.Setup
{
    // Only the MSIX deployment runs elevated. Its source is always the embedded
    // package. No command-line file path, URL or external script is accepted.
    static class MenuPackage
    {
        const string Family = "Kunci.ExplorerMenu_s5w8659p53q30";
        internal const string Switch = "--install-explorer-package";
        internal const string FullName = "Kunci.ExplorerMenu_0.5.0.0_x64__s5w8659p53q30";

        internal static bool Ready()
        {
            return new PackageManager().FindPackagesForUser("", Family).Any(p =>
            {
                var v = p.Id.Version;
                // The v0.4 command also delegates to the installed desktop app.
                // Retain it on upgrade without requesting elevation again.
                return p.Status.VerifyIsOK() && (v.Major > 0 || v.Minor >= 4);
            });
        }

        internal static bool RequestInstall()
        {
            if (Ready()) return true;
            var start = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                Switch + " " + WindowsIdentity.GetCurrent().User.Value)
            {
                Verb = "runas", UseShellExecute = true,
                WorkingDirectory = Environment.SystemDirectory
            };
            try
            {
                using (var process = Process.Start(start))
                {
                    process.WaitForExit();
                    if (process.ExitCode != 0) return false;
                }
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) return false; // Consent declined.
                throw;
            }
            return Ready();
        }

        // Run on an MTA thread so that deployment can complete without a UI pump.
        internal static int Deploy(string requestedUser)
        {
            var identity = WindowsIdentity.GetCurrent();
            if (identity.User.Value != requestedUser ||
                !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                return 1;
            if (Ready()) return 0;
            // Keep executable content in an administrator-writable directory until
            // Windows finishes reading it. Never replace an existing file.
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Kunci-" + Guid.NewGuid().ToString("N") + ".msix");
            var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (output)
                using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("KunciMenu.msix"))
                    resource.CopyTo(output);
                var op = new PackageManager().AddPackageByUriAsync(new Uri(file),
                    new AddPackageOptions { AllowUnsigned = true });
                while (op.Status == AsyncStatus.Started) Thread.Sleep(100);
                op.GetResults();
                return Ready() ? 0 : 2;
            }
            finally { File.Delete(file); }
        }
    }
}
