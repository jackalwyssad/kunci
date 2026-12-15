using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Automation;
using System.Runtime.InteropServices;

namespace Kunci
{
    class ShellTest
    {
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback, IntPtr data);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint message, IntPtr wparam, IntPtr lparam);
        delegate bool WindowCallback(IntPtr handle, IntPtr data);

        [STAThread]
        static int Main()
        {
            string baseDir = Path.GetFullPath(@".build\shell-" + Guid.NewGuid().ToString("N"));
            string folder = Path.Combine(baseDir, "Dokumen uji & foto (é)");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "contoh.txt"), "uji");
            try
            {
                var exe = Path.GetFullPath("Kunci.exe");
                string command = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CLASSES_ROOT\Directory\shell\Kunci.Folder\command", "", null) as string;
                bool installed = String.Equals(command, "\"" + exe + "\" --folder \"%1\"", StringComparison.OrdinalIgnoreCase);
                var menu = installed
                    ? new ProcessStartInfo(folder) { Verb = "Kunci.Folder", UseShellExecute = true }
                    : new ProcessStartInfo(exe, "--folder \"" + folder + "\"") { UseShellExecute = false };
                VerifyPrompt(menu, exe, "Create a password", folder);
                if (installed && !Equals(Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CLASSES_ROOT\Directory\shell\Kunci.Folder", "", null), "Lock with Kunci"))
                    throw new Exception("Expected the English Explorer menu label.");
                if (File.ReadAllText(Path.Combine(folder, "contoh.txt")) != "uji" ||
                    Directory.Exists(folder + ".kunci") || File.Exists(folder + ".lnk"))
                    throw new Exception("The menu command changed the folder before confirmation.");
                Console.WriteLine(installed ? "OK   Explorer opened the password prompt for the correct folder without changing it"
                    : "OK   --folder opened the prompt without changing data (menu not installed here)");
                string path;
                string pass = Guid.NewGuid().ToString("N");
                using (var v = new Vault(folder))
                {
                    v.Create(pass);
                    path = v.Link;
                    if (Directory.GetFileSystemEntries(baseDir).Length != 1 || !File.Exists(path) ||
                        !Local.Within(v.Store, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)))
                        throw new Exception("The original location must contain only the shortcut.");
                }
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic link = shell.CreateShortcut(path);
                link.TargetPath = exe;
                link.WorkingDirectory = Path.GetDirectoryName(exe);
                link.Save();

                try { VerifyPrompt(new ProcessStartInfo(path) { UseShellExecute = true }, exe, "Unlock folder", folder); }
                finally { using (var v = Vault.FromReference(folder)) v.Unlock(pass); }
                if (Directory.GetFileSystemEntries(baseDir).Length != 1 ||
                    File.ReadAllText(Path.Combine(folder,"contoh.txt")) != "uji")
                    throw new Exception("Failed to restore the sample from local app data.");
                Console.WriteLine("OK   Windows shortcut opened Kunci.exe, password prompt verified");
                using (var v = Vault.ForLock(folder, true)) v.Create(pass);
                var portable = folder + ".kunci";
                try
                {
                    VerifyPrompt(new ProcessStartInfo(exe, "--open \"" + portable + "\"")
                        { UseShellExecute = false }, exe, "Unlock folder", folder);
                    Console.WriteLine("OK   Portable file opens the password prompt without a shortcut");
                }
                finally { using (var v = Vault.FromReference(portable)) v.Unlock(pass); }
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e); return 1; }
            finally
            {
                if (Local.Within(baseDir, Path.GetFullPath(".build")) && Path.GetFileName(baseDir).StartsWith("shell-"))
                    Directory.Delete(baseDir, true);
            }
        }

        static void VerifyPrompt(ProcessStartInfo start, string exe, string title, string selected)
        {
            start.WindowStyle = ProcessWindowStyle.Hidden;
            using (var app = Process.Start(start))
            {
                IntPtr main = IntPtr.Zero;
                try
                {
                    if (app == null || !app.WaitForInputIdle(10000) || app.HasExited ||
                        !Local.Paths.Equals(app.MainModule.FileName, exe)) throw new Exception("Unexpected executable");
                    for (int i=0; i<45; i++)
                    {
                        Thread.Sleep(200);
                        bool found = false;
                        EnumWindows(delegate(IntPtr handle, IntPtr data) {
                            int pid;
                            GetWindowThreadProcessId(handle, out pid);
                            if (pid != app.Id) return true;
                            var window = AutomationElement.FromHandle(handle);
                            if (window.Current.Name != "Kunci") return true;
                            main = handle;
                            var auth = window.FindFirst(TreeScope.Descendants,
                                new PropertyCondition(AutomationElement.AutomationIdProperty, "Password"));
                            var heading = window.FindFirst(TreeScope.Descendants,
                                new PropertyCondition(AutomationElement.AutomationIdProperty, "TitleText"));
                            var location = window.FindFirst(TreeScope.Descendants,
                                new PropertyCondition(AutomationElement.AutomationIdProperty, "FolderPath"));
                            found = auth != null && auth.Current.IsPassword && heading != null &&
                                heading.Current.Name == title && location != null && Local.Paths.Equals(location.Current.Name, selected);
                            return !found;
                        }, IntPtr.Zero);
                        if (found) return;
                        if (app.HasExited) break;
                    }
                    throw new Exception("Could not find the password prompt. " + title);
                }
                finally
                {
                    if (main != IntPtr.Zero) PostMessage(main, 0x10, IntPtr.Zero, IntPtr.Zero);
                    if (app != null && !app.WaitForExit(3000) && Local.Paths.Equals(app.MainModule.FileName, exe)) app.Kill();
                }
            }
        }
    }
}
