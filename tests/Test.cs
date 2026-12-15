using System;
using System.Linq;
using System.IO;
using System.Security.Cryptography;

namespace Kunci
{
    class Test
    {
        static int checks;
        static void Check(bool ok, string test)
        {
            if (!ok) throw new Exception("FAILED " + test);
            Console.WriteLine("OK   " + test);
            checks++;
        }
        static bool Fails<T>(Action code) where T : Exception
        {
            try { code(); } catch (T) { return true; }
            return false;
        }
        [STAThread]
        public static int Main()
        {
            string home = Path.GetFullPath(Path.Combine(".build", "trial-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(home);
            Vault.StorageRoot = Path.Combine(home, "AppData", "Vaults");
            var secret = Guid.NewGuid().ToString("N") + " tes! 雨";
            string source = Path.Combine(home, "Dokumen penting");
            string text = "data rahasia " + Guid.NewGuid();
            Directory.CreateDirectory(Path.Combine(source, "Sub", "Folder kosong"));
            string file = @"Sub\Halo dunia é.txt";
            File.WriteAllText(Path.Combine(source, file), text);
            File.WriteAllBytes(Path.Combine(source,"kosong"), new byte[0]);
            byte[] large = Crypto.Random(2*1024*1024+33);
            File.WriteAllBytes(Path.Combine(source,"besar.mp4"), large);
            try
            {
                // Independent vectors from node:crypto PBKDF2 + HMAC + AES-256-GCM.
                byte[] vectorKey = Crypto.Derive("contoh-untuk-uji", new byte[32]);
                foreach (var str in new [] { "", "uji" })
                using (var clear = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(str)))
                using (var cipher = new MemoryStream())
                {
                    Crypto.Transform(clear, cipher, vectorKey, Guid.Empty, str.Length, true, false);
                    string expected = str == "" ? "F/0YGzLSyoxGwzqDpezLYg==" : "5yftC2fwX4+fSilI9GW/bd74DQ==";
                    Check(Convert.ToBase64String(cipher.ToArray()) == expected, "AES-GCM cross-implementation vector " + str.Length);
                }
                Crypto.Clear(vectorKey);
                var temp = Path.Combine(home,"uji.part");
                using (var incomplete = Local.BeginRestore(temp)) incomplete.WriteByte(17);
                Check(!File.Exists(temp), "abandoned temporary copy removed");
                Check(Fails<InvalidDataException>(() => Local.Child(source, @"..\lain")), "path traversal rejected");
                Check(Fails<IOException>(() => Local.AllowSource(Path.GetFullPath("."))), "application folder rejected");
                using (var held = File.OpenRead(Path.Combine(source,file)))
                using (var v = new Vault(source))
                    Check(Fails<IOException>(() => v.Create(secret)) && Directory.Exists(source) && !v.Saved, "busy file leaves folder unchanged");
                string store;
                var backup = Path.Combine(home, "Backup", Path.GetFileName(source) + ".kunci");
                using (var v = new Vault(source))
                {
                    System.Threading.Tasks.Task.Run(() => v.Create(secret)).GetAwaiter().GetResult();
                    store = v.Store;
                    Check(v.Saved && File.Exists(v.Link) && !Directory.Exists(source) && !v.IsOpen && !v.Incomplete, "folder locked and shortcut created");
                    Check(Directory.GetFiles(v.Data).Length == 3, "files stored separately");
                    Check(v.BackupId == Path.GetFileName(store) && v.BackupId.Length == 32, "backup ID identifies the encrypted folder");
                    Directory.CreateDirectory(backup);
                    foreach (var dir in Directory.GetDirectories(store))
                    {
                        var to = Directory.CreateDirectory(Path.Combine(backup, Path.GetFileName(dir)));
                        foreach (var entry in Directory.GetFiles(dir))
                            File.Copy(entry, Path.Combine(to.FullName, Path.GetFileName(entry)));
                    }
                    File.Copy(v.IndexPath, Path.Combine(backup, Vault.Header));
                    Check(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(v.IndexPath)).Contains("Halo dunia"), "filenames encrypted");
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    dynamic shortcut = shell.CreateShortcut(v.Link);
                    Check(shortcut.Arguments == "--open \"" + source + "\"", "shortcut references only the original location");
                    Check(Local.Within(store, Vault.StorageRoot) && !Path.GetFileName(store).Contains(v.Name) &&
                        !Directory.Exists(source + ".kunci") && !Directory.Exists(v.Holding),
                        "encrypted folder stored in app data, no adjacent folder even with hidden items shown");
                    using (var other = new Vault(Path.Combine(home, "Elsewhere", v.Name)))
                        Check(!Local.Paths.Equals(other.Store, store), "same names at different locations use different storage");
                    Check(shortcut.Description == "Unlock folder with Kunci", "English shortcut description");
                    File.Delete(v.Link);
                    v.EnsureLink();
                    Check(File.Exists(v.Link),"shortcut restored");
                    dynamic legacy = shell.CreateShortcut(v.Link);
                    legacy.Description = "Buka folder dengan Kunci";
                    legacy.Save();
                }
                using (var copy = Vault.FromReference(backup))
                {
                    copy.Unlock(secret);
                    Check(File.ReadAllText(Path.Combine(copy.Source,file)) == text && !Directory.Exists(backup) &&
                        File.Exists(source + ".lnk") && Directory.Exists(store), "independent backup restores by original name");
                }
                using (var v = Vault.FromReference(source))
                    Check(Fails<CryptographicException>(() => v.Unlock("x")) && !v.IsOpen && !v.Incomplete, "incorrect password creates no copy");
                Directory.CreateDirectory(source);
                File.WriteAllText(Path.Combine(source, "other.txt"), "unrelated");
                using (var v = Vault.FromReference(source))
                    Check(Fails<IOException>(() => v.Unlock(secret)) && File.ReadAllText(Path.Combine(source,"other.txt")) == "unrelated" && v.Saved,
                        "occupied path protected");
                File.Delete(Path.Combine(source,"other.txt"));
                Directory.Delete(source);
                using (var v = Vault.FromReference(source))
                {
                    v.Unlock(secret);
                    Check(v.Restored && String.IsNullOrEmpty(v.CleanupWarning) && !File.Exists(v.Link) &&
                        !Directory.Exists(store), "original location restored and legacy shortcut removed " + v.CleanupWarning);
                    Check(File.ReadAllText(Path.Combine(source,file)) == text, "file contents and Unicode name restored");
                    Check(File.ReadAllBytes(Path.Combine(source,"besar.mp4")).SequenceEqual(large), "multi-block GCM");
                    Check(Directory.Exists(Path.Combine(source, "Sub","Folder kosong")) &&
                        new FileInfo(Path.Combine(source,"kosong")).Length == 0, "empty folder and file");
                }
                File.WriteAllText(Path.Combine(source,file),"diubah");
                File.WriteAllText(Path.Combine(source,"baru.txt"),"baru");
                File.Delete(Path.Combine(source,"kosong"));
                Check(Directory.Exists(source) && !Directory.Exists(store), "closing the app leaves the folder unlocked");
                using (var v = new Vault(source)) v.Create(secret);
                using (var v = Vault.FromReference(source))
                {
                    Directory.CreateDirectory(v.PendingFolder);
                    File.WriteAllText(Path.Combine(v.PendingFolder,"baru.txt"),"baru");
                    v.Unlock(secret);
                    Check(!v.Incomplete && File.ReadAllText(Path.Combine(source,"baru.txt")) == "baru",
                        "recovery after interrupted lock");
                    Check(!File.Exists(Path.Combine(source,"kosong")) &&
                        File.ReadAllText(Path.Combine(source,file)) == "diubah", "manual lock after edits");
                }
                using (var v = new Vault(source)) v.Create(secret);
                using (var v = Vault.FromReference(source))
                {
                    File.Delete(v.Link);
                    File.WriteAllText(v.Link, "unrelated");
                    File.WriteAllText(Path.Combine(store,"unexpected.txt"),"unrelated");
                    v.Unlock(secret);
                    Check(v.Restored && v.Saved && v.CleanupWarning != null &&
                        File.ReadAllText(v.Link) == "unrelated" && File.ReadAllText(Path.Combine(store,"unexpected.txt")) == "unrelated",
                        "unrelated items and shortcuts preserved");
                }
                var damaged = Path.Combine(home, "Corrupt");
                Directory.CreateDirectory(damaged);
                File.WriteAllBytes(Path.Combine(damaged,"file.bin"), large);
                using (var v = new Vault(damaged))
                {
                    v.Create(secret);
                    var bin = Directory.GetFiles(v.Data).Single();
                    using (var f = File.Open(bin,FileMode.Open,FileAccess.ReadWrite))
                    {
                        f.Position = 6;
                        var b = f.ReadByte();
                        f.Position--; f.WriteByte((byte)(b ^ 1));
                    }
                }
                using (var v = Vault.FromReference(damaged))
                    Check(Fails<CryptographicException>(() => v.Unlock(secret)) && !Directory.Exists(damaged) && !v.Incomplete,
                        "damaged data rejected before restoring files");
                var empty = Path.Combine(home,"Kosong");
                Directory.CreateDirectory(empty);
                using (var v = new Vault(empty)) v.Create(secret);
                using (var v = Vault.FromReference(empty))
                {
                    v.Unlock(secret);
                    Check(Directory.Exists(empty) && v.Count == 0 && !Directory.Exists(v.Store), "empty folder restored");
                }
                var rollback = Path.Combine(home, "Rollback");
                Directory.CreateDirectory(rollback);
                File.WriteAllText(Path.Combine(rollback,"keep.txt"), text);
                using (var v = new Vault(rollback))
                {
                    v.Track = delegate { throw new IOException("Registration denied"); };
                    Check(Fails<IOException>(() => v.Create(secret)) && !File.Exists(v.Link) &&
                        !Directory.Exists(v.Holding) && !Directory.Exists(v.Store) &&
                        File.ReadAllText(Path.Combine(rollback, "keep.txt")) == text, "registration failure preserves original and allows retry");
                }
                using (var v = new Vault(rollback)) v.Create(secret);
                using (var v = Vault.FromReference(rollback))
                {
                    Directory.CreateDirectory(v.PendingFolder);
                    File.WriteAllText(Path.Combine(v.PendingFolder,"unexpected.txt"),"unrelated");
                    Check(Fails<IOException>(() => v.Unlock(secret)) && !Directory.Exists(rollback) &&
                        v.Saved && File.Exists(Path.Combine(v.PendingFolder,"unexpected.txt")), "unexpected recovery files never merge into restored folder");
                }
                Console.WriteLine(checks + " checks passed");
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e); return 1; }
            finally
            {
                if (Local.Within(home, Path.GetFullPath(".build")) && Path.GetFileName(home).StartsWith("trial-"))
                    Directory.Delete(home, true);
            }
        }
    }
}
