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
        static void PortableRoundTrip(string home, string secret, byte[] large)
        {
            var a = Directory.CreateDirectory(Path.Combine(home, "Drive A")).FullName;
            var b = Directory.CreateDirectory(Path.Combine(home, "Drive B")).FullName;
            var folder = Path.Combine(a, "Pictures & 雨");
            var original = folder + ".kunci";
            var destination = Path.Combine(b, Path.GetFileName(folder));
            var file = destination + ".kunci";
            Directory.CreateDirectory(Path.Combine(folder, "Empty"));
            File.WriteAllBytes(Path.Combine(folder, "video.mp4"), large);
            File.WriteAllBytes(Path.Combine(folder, "blank.txt"), new byte[0]);
            File.WriteAllText(Path.Combine(folder, "names.txt"), "private names");
            using (var job = Vault.ForLock(folder, true))
            {
                job.Create(secret);
                Check(job.Saved && File.Exists(original) && !Directory.Exists(folder) &&
                    !job.Incomplete && Directory.GetFileSystemEntries(a).Length == 1,
                    "portable lock leaves only the encrypted file");
            }
            var bytes = File.ReadAllBytes(original);
            var raw = System.Text.Encoding.UTF8.GetString(bytes);
            Check(!raw.Contains("names.txt") && !raw.Contains("private names") && !raw.Contains(folder),
                "no plaintext path, filename or contents in portable file");
            // Only the single file reaches the other location, with no original profile.
            File.Copy(original, file);
            var firstProfile = Vault.StorageRoot;
            Vault.StorageRoot = Path.Combine(home, "No other profile", "Vaults");
            using (var v = Vault.FromReference(file))
                Check(v.Portable && Fails<CryptographicException>(() => v.Unlock("incorrect")) &&
                    !v.Incomplete && !Directory.Exists(destination), "portable wrong password leaves no plaintext");
            var altered = (byte[])bytes.Clone();
            altered[16] ^= 1;
            File.WriteAllBytes(file, altered);
            using (var v = Vault.FromReference(file))
                Check(Fails<CryptographicException>(() => v.Unlock(secret)) && !Directory.Exists(destination)
                    && !v.Incomplete, "portable authentication rejects corrupt data before restoring");
            altered[8] = 0; altered[15] = 127;
            File.WriteAllBytes(file, altered);
            Check(Fails<InvalidDataException>(() => Vault.FromReference(file)), "portable index outside file rejected");
            File.WriteAllBytes(file, bytes);
            Directory.CreateDirectory(destination);
            using (var v = Vault.FromReference(file))
                Check(Fails<IOException>(() => v.Unlock(secret)) && File.Exists(file),
                    "portable restore never overwrites a folder");
            Directory.Delete(destination);
            using (var v = Vault.FromReference(file))
            {
                v.Unlock(secret);
                Check(v.Restored && v.CleanupWarning == null && !File.Exists(file) && !v.Incomplete &&
                    File.ReadAllBytes(Path.Combine(destination, "video.mp4")).SequenceEqual(large) &&
                    File.ReadAllText(Path.Combine(destination, "names.txt")) == "private names" &&
                    new FileInfo(Path.Combine(destination, "blank.txt")).Length == 0 &&
                    Directory.Exists(Path.Combine(destination, "Empty")) && File.Exists(original),
                    "single portable file restores on a different path without app data");
            }
            Vault.StorageRoot = firstProfile;
            using (var v = Vault.FromReference(original))
            {
                Directory.CreateDirectory(v.PendingFolder);
                File.WriteAllText(Path.Combine(v.PendingFolder, "names.txt"), "private names");
                v.Unlock(secret);
                Check(v.Restored && !v.Incomplete && !File.Exists(original), "interrupted portable restore resumes");
            }
            var empty = Directory.CreateDirectory(Path.Combine(a, "Empty")).FullName;
            using (var v = Vault.ForLock(empty, true)) v.Create(secret);
            using (var v = Vault.FromReference(empty + ".kunci"))
            {
                v.Unlock(secret);
                Check(Directory.Exists(empty) && !File.Exists(v.Store), "portable empty folder");
            }
        }
        static void HiddenRoundTrip(string home, string secret)
        {
            var parent = Directory.CreateDirectory(Path.Combine(home, "Hidden test")).FullName;
            var original = Directory.CreateDirectory(Path.Combine(parent, "Album 47 雨")).FullName;
            var second = Directory.CreateDirectory(Path.Combine(parent, "Other")).FullName;
            var dir = Path.Combine(parent, Vault.HiddenDirectory);
            File.WriteAllText(Path.Combine(original, "image.txt"), "hidden contents");
            Directory.CreateDirectory(dir);
            using (var v = Vault.ForLock(original, true, true))
                Check(Fails<IOException>(() => v.Create(secret)) && Directory.Exists(original) &&
                    (File.GetAttributes(dir) & FileAttributes.Hidden) == 0, "existing visible folder remains untouched");
            Directory.Delete(dir);
            string a, b;
            using (var v = Vault.ForLock(original, true, true)) { a = v.Store; v.Create(secret); }
            using (var v = Vault.ForLock(second, true, true)) { b = v.Store; v.Create(secret); }
            Guid token;
            Check(a != b && Guid.TryParseExact(Path.GetFileNameWithoutExtension(a), "N", out token) &&
                (File.GetAttributes(dir) & FileAttributes.Hidden) != 0 && Directory.GetFileSystemEntries(parent).Length == 1 &&
                Vault.FindAt(parent).Count() == 2, "two randomized locks in one hidden directory, no shortcuts");
            string bytes = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(a));
            Check(!bytes.Contains("Album 47") && !bytes.Contains("image.txt") && !bytes.Contains("hidden contents"),
                "hidden file does not expose folder or file names");
            using (var v = Vault.FromReference(a))
                Check(v.Hidden && v.Name != Path.GetFileName(original) &&
                    Fails<CryptographicException>(() => v.Unlock("wrong")) && !Directory.Exists(original) && !v.Incomplete,
                    "hidden name unavailable before authentication");
            using (var v = Vault.ForLock(parent, true))
                Check(Fails<IOException>(() => v.Create(secret)) && File.Exists(a), "refuse to nest hidden locks");
            var other = Directory.CreateDirectory(Path.Combine(home, "New PC")).FullName;
            string copyDir = Directory.CreateDirectory(Path.Combine(other, Vault.HiddenDirectory)).FullName;
            File.Copy(a, Path.Combine(copyDir, Path.GetFileName(a)));
            using (var v = Vault.FromStore(Vault.FindAt(other).Single()))
            {
                v.Unlock(secret);
                Check(v.Restored && File.ReadAllText(Path.Combine(other, "Album 47 雨", "image.txt")) == "hidden contents" &&
                    File.Exists(a), "different parent and lost hidden attribute still restore the original name");
            }
            string backup = Path.Combine(other, "copy.kunci");
            File.Copy(b, backup);
            using (var v = Vault.FromStore(backup))
            {
                v.Unlock(secret);
                Check(Directory.Exists(Path.Combine(other,"Other")), "standalone hidden backup restores beside copy");
            }
            Directory.CreateDirectory(original);
            using (var v = Vault.FromStore(a))
                Check(Fails<IOException>(() => v.Unlock(secret)) && File.Exists(a), "hidden lock preserves occupied destination");
            Directory.Delete(original);
            using (var v = Vault.FromStore(a))
            {
                Directory.CreateDirectory(v.PendingFolder);
                v.Unlock(secret);
                Check(v.Restored && v.Source == original && !v.Incomplete && !File.Exists(a) && File.Exists(b),
                    "hidden resume leaves the other lock intact");
            }
            using (var v = Vault.FromStore(b)) v.Unlock(secret);
            Check(Directory.Exists(second) && !Directory.Exists(dir), "remove empty hidden storage after final restore");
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
                PortableRoundTrip(home, secret, large);
                HiddenRoundTrip(home, secret);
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
