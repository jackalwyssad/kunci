using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace Kunci.Setup
{
    sealed class AppFiles
    {
        internal const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Kunci.Desktop";
        const string Description = "Launch Kunci";
        readonly string folder, link;
        internal readonly string Exe;

        internal AppFiles(string folder, string programs)
        {
            if (!Path.IsPathRooted(folder) || !Path.IsPathRooted(programs))
                throw new IOException("Windows could not locate your application folders.");
            this.folder = folder;
            Exe = Path.Combine(folder, "Kunci.exe");
            link = Path.Combine(programs, "Kunci.lnk");
        }

        internal static AppFiles ForUser()
        {
            return new AppFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Programs\Kunci"), Environment.GetFolderPath(Environment.SpecialFolder.Programs));
        }

        static string Hash(Stream data)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        static void CheckPath(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Setup cannot replace a link or junction at " + path);
        }

        bool AddShortcut()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(link));
            bool exists = File.Exists(link);
            if (exists) CheckPath(link);
            if (Directory.Exists(link)) throw new IOException("The Start menu location is occupied.");
            string name = exists ? link : Path.Combine(Path.GetDirectoryName(link), Guid.NewGuid().ToString("N") + ".lnk");
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            try
            {
                dynamic item = shell.CreateShortcut(name);
                try
                {
                    if (exists)
                    {
                        if (!String.Equals((string)item.TargetPath, Exe, StringComparison.OrdinalIgnoreCase) ||
                            item.Description != Description || item.Arguments != "")
                            throw new IOException("Another shortcut already uses the name Kunci in the Start menu.");
                        return false;
                    }
                    item.TargetPath = Exe;
                    item.WorkingDirectory = folder;
                    item.Description = Description;
                    item.Save();
                    File.Move(name, link);
                    return true;
                }
                finally { Marshal.FinalReleaseComObject(item); }
            }
            finally
            {
                Marshal.FinalReleaseComObject(shell);
                if (!exists && File.Exists(name)) File.Delete(name);
            }
        }

        internal void Install()
        {
            string previous = null;
            using (var key = Registry.CurrentUser.OpenSubKey(Uninstall))
            {
                if (key != null)
                {
                    if (!Equals(key.GetValue("Owner"), "Kunci.Desktop"))
                        throw new IOException("Another app already uses this Windows uninstall entry.");
                    if (String.Equals(key.GetValue("UninstallString") as string, "\"" + Exe + "\" --uninstall",
                        StringComparison.OrdinalIgnoreCase))
                        previous = key.GetValue("SetupHash") as string;
                }
            }
            string receipt = null;
            Deploy(previous, delegate(string hash)
            {
                using (var app = Process.Start(new ProcessStartInfo(Exe, "--install-menu")
                    { WorkingDirectory = folder, UseShellExecute = false }))
                {
                    app.WaitForExit();
                    if (app.ExitCode != 0) throw new IOException("Could not register Kunci in File Explorer.");
                }
                receipt = hash;
            });
            // After shell registration, the command must continue to point to a
            // usable app even if Windows refuses to save the upgrade receipt.
            using (var key = Registry.CurrentUser.OpenSubKey(Uninstall, true))
                key.SetValue("SetupHash", receipt);
        }

        // A portable copy can have existing padlock shortcuts pointing to it.
        // Leave it in place and install only to the per-user application directory.
        internal void Deploy(string previous, Action<string> register)
        {
            Directory.CreateDirectory(folder);
            CheckPath(folder);
            string current = null;
            if (File.Exists(Exe))
            {
                CheckPath(Exe);
                using (var input = File.OpenRead(Exe)) current = Hash(input);
            }
            string staged = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            string backup = staged + ".bak";
            bool changed = false, added = false;
            try
            {
                string hash;
                using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("Kunci.exe"))
                using (var file = new FileStream(staged, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                {
                    source.CopyTo(file);
                    file.Position = 0;
                    hash = Hash(file);
                }
                if (current != hash)
                {
                    if (current == null) File.Move(staged, Exe);
                    else
                    {
                        if (current != previous)
                            throw new IOException("Setup found a different file at " + Exe + ". Move it to a safe location first.");
                        File.Replace(staged, Exe, backup);
                    }
                    changed = true;
                }
                added = AddShortcut();
                using (var installed = File.OpenRead(Exe))
                {
                    if (Hash(installed) != hash) throw new IOException("The installed file changed during setup.");
                    register(hash);
                }
            }
            catch
            {
                if (added) File.Delete(link);
                if (changed)
                {
                    if (current == null) File.Delete(Exe);
                    else File.Replace(backup, Exe, null);
                }
                throw;
            }
            finally { if (File.Exists(staged)) File.Delete(staged); }
            if (changed && current != null) File.Delete(backup);
        }
    }
}
