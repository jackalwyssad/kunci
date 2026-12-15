using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace Kunci
{
    // Per-user list of vault locations. Only paths are protected by Windows DPAPI.
    // A password is always checked by authenticating the vault's own index.
    sealed class Installation
    {
        const string Product = "Kunci.Desktop";
        readonly string catalog, uninstall;
        readonly string exe = Assembly.GetEntryAssembly().Location;
        readonly bool test;

        public Installation(string testId = null)
        {
            test = testId != null;
            string root = test ? @"Software\Kunci.Tests\" + testId : @"Software\" + Product;
            catalog = root + @"\Locked";
            uninstall = test ? root + @"\Uninstall" :
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Product;
        }
        string Command { get { return "\"" + exe + "\" --uninstall"; } }

        public void Register()
        {
            using (var key = Registry.CurrentUser.CreateSubKey(uninstall))
            {
                if (key.GetValue("UninstallString") != null && !Product.Equals(key.GetValue("Owner")))
                    throw new IOException("Another application is registered under this name.");
                key.SetValue("Owner", Product);
                key.SetValue("DisplayName", "Kunci");
                key.SetValue("DisplayVersion", "0.7.0");
                key.SetValue("DisplayIcon", "\"" + exe + "\",0");
                key.SetValue("UninstallString", Command);
                key.SetValue("NoModify", 1);
                key.SetValue("NoRepair", 1);
            }
        }

        static string Id(string path)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
        }
        public void Track(string path)
        {
            SaveRecord(path, Id(path));
        }
        // A local reminder for uninstall, never a key needed to open the file.
        // A volume serial and relative path survive a drive-letter change.
        static string PortableRecord(string path, string hiddenName = null)
        {
            return "portable|" + Local.VolumeId(path) + "|" + path.Substring(3) +
                (hiddenName == null ? "" : "|" + hiddenName);
        }
        public void TrackPortable(string path)
        {
            string record = PortableRecord(path);
            SaveRecord(record, Id(record));
        }
        public void TrackHidden(string path, string name)
        {
            string record = PortableRecord(path, name);
            SaveRecord(record, Id(record));
        }
        void SaveRecord(string path, string id)
        {
            Register();
            byte[] data = ProtectedData.Protect(Encoding.UTF8.GetBytes(path), null, DataProtectionScope.CurrentUser);
            using (var key = Registry.CurrentUser.CreateSubKey(catalog))
                key.SetValue(id, data, RegistryValueKind.Binary);
        }
        public void Forget(string path)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(catalog, true))
                if (key != null) key.DeleteValue(Id(path), false);
        }
        public void ForgetPortable(string path, string hiddenName = null)
        {
            Forget(PortableRecord(path, hiddenName));
        }
        static string ResolvePortable(string record)
        {
            var parts = record.Split('|');
            if ((parts.Length != 3 && parts.Length != 4) || parts[1].Length != 8 ||
                !parts[2].EndsWith(".kunci", StringComparison.OrdinalIgnoreCase)) throw Local.Invalid();
            string result = null;
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable) continue;
                try { if (!drive.IsReady || Local.VolumeId(drive.Name) != parts[1]) continue; }
                catch (IOException) { continue; }
                if (result != null) throw new IOException("Multiple drives match this portable lock. Connect only the original drive.");
                result = Local.Child(drive.Name, parts[2]);
            }
            return result;
        }
        public List<string> Pending(bool removing = false)
        {
            var paths = new List<string>();
            using (var key = Registry.CurrentUser.OpenSubKey(catalog, removing))
            {
                if (key == null) return paths;
                foreach (string name in key.GetValueNames())
                {
                    var bytes = key.GetValue(name) as byte[];
                    if (bytes == null) throw Local.Invalid();
                    string path = Encoding.UTF8.GetString(ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser));
                    if (Id(path) != name) throw Local.Invalid();
                    if (path.StartsWith("portable|", StringComparison.Ordinal))
                    {
                        string portable = ResolvePortable(path);
                        if (portable == null)
                        {
                            if (removing) throw new IOException("Reconnect the drive containing " + Path.GetFileName(path.Split('|')[2]) + " before uninstalling.");
                            continue;
                        }
                        // Another PC can have already restored the original folder.
                        var fields = path.Split('|');
                        string restored = fields.Length == 4
                            ? Local.Child(Vault.RestoreParent(portable), fields[3])
                            : portable.Substring(0, portable.Length - 6);
                        if (!File.Exists(portable) && !Directory.Exists(portable) && Directory.Exists(restored))
                        {
                            if (removing) key.DeleteValue(name, false);
                            continue;
                        }
                        paths.Add(portable);
                        continue;
                    }
                    // v0.5 records the original path. Older entries point to an
                    // adjacent *.kunci directory. A disconnected drive is still pending.
                    if (path.Length < 4 || !Char.IsLetter(path[0]) ||
                        path.Substring(1, 2) != @":\" || !Local.Paths.Equals(Path.GetFullPath(path), path))
                        throw Local.Invalid();
                    paths.Add(path);
                }
            }
            paths.Sort(Local.Paths);
            return paths;
        }

        public void CheckRemoval()
        {
            if (Pending(true).Count != 0)
                throw new IOException("Unlock all folders before uninstalling Kunci.");
            using (var key = Registry.CurrentUser.OpenSubKey(uninstall))
            {
                if (key != null && (!Product.Equals(key.GetValue("Owner")) ||
                    !Local.Paths.Equals(Command, key.GetValue("UninstallString") as string)))
                    throw new IOException("Use the copy of Kunci registered in Windows Settings.");
            }
        }

        public void Remove()
        {
            CheckRemoval();
            if (test) throw new InvalidOperationException();
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
            using (p)
            {
                if (p.Id != Process.GetCurrentProcess().Id && !p.HasExited && Local.Paths.Equals(p.MainModule.FileName, exe))
                    throw new IOException("Close all other Kunci windows first.");
            }
            // Wait for this process to exit before removing only this executable.
            // Paths are passed as data and never interpreted as PowerShell source.
            var ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            string script;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Remove.ps1"))
            using (var reader = new StreamReader(s)) script = reader.ReadToEnd();
            var info = new ProcessStartInfo(ps, "-NoProfile -NonInteractive -Command \"" + script.Replace("\"","\\\"") + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true,
                WorkingDirectory = Environment.SystemDirectory
            };
            info.EnvironmentVariables["KunciFile"] = exe;
            info.EnvironmentVariables["KunciPid"] = Process.GetCurrentProcess().Id.ToString();
            using (var input = File.OpenRead(exe))
                info.EnvironmentVariables["KunciHash"] = BitConverter.ToString(Local.Hash(input)).Replace("-", "");
            info.EnvironmentVariables["KunciCommand"] = Command;
            info.EnvironmentVariables["KunciMenu"] = ExplorerMenu.Enabled ? "yes" : "no";
            Process.Start(info);
        }
    }
}
