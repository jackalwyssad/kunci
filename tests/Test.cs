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
                    Check(Convert.ToBase64String(cipher.ToArray()) == expected, "AES-GCM lintas implementasi " + str.Length);
                }
                Crypto.Clear(vectorKey);
                var temp = Path.Combine(home,"uji.part");
                using (var incomplete = Local.BeginRestore(temp)) incomplete.WriteByte(17);
                Check(!File.Exists(temp), "salinan sementara yang dibatalkan dibersihkan");
                Check(Fails<InvalidDataException>(() => Local.Child(source, @"..\lain")), "traversal ditolak");
                Check(Fails<IOException>(() => Local.AllowSource(Path.GetFullPath("."))), "folder aplikasi ditolak");
                using (var held = File.OpenRead(Path.Combine(source,file)))
                using (var v = new Vault(source))
                    Check(Fails<IOException>(() => v.Create(secret)) && Directory.Exists(source) && !v.Saved, "file sibuk, tidak ada perubahan");
                string store;
                using (var v = new Vault(source))
                {
                    System.Threading.Tasks.Task.Run(() => v.Create(secret)).GetAwaiter().GetResult();
                    store = v.Store;
                    Check(v.Saved && File.Exists(v.Link) && !Directory.Exists(source) && !v.IsOpen && !v.Incomplete, "folder terkunci, pintasan dibuat");
                    Check(Directory.GetFiles(v.Data).Length == 3, "file disimpan terpisah");
                    Check(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(v.IndexPath)).Contains("Halo dunia"), "nama file terenkripsi");
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    dynamic shortcut = shell.CreateShortcut(v.Link);
                    Check(shortcut.Arguments == "--open \"" + store + "\"", "argumen pintasan");
                    File.Delete(v.Link);
                    v.EnsureLink();
                    Check(File.Exists(v.Link),"pemulihan pintasan");
                }
                using (var v = Vault.FromStore(store))
                    Check(Fails<CryptographicException>(() => v.Unlock("x")) && !v.IsOpen && !v.Incomplete, "sandi salah tanpa salinan");
                Directory.CreateDirectory(source);
                File.WriteAllText(Path.Combine(source, "other.txt"), "unrelated");
                using (var v = Vault.FromStore(store))
                    Check(Fails<IOException>(() => v.Unlock(secret)) && File.ReadAllText(Path.Combine(source,"other.txt")) == "unrelated" && v.Saved,
                        "lokasi sudah terisi tidak ditimpa");
                File.Delete(Path.Combine(source,"other.txt"));
                Directory.Delete(source);
                using (var v = Vault.FromStore(store))
                {
                    v.Unlock(secret);
                    Check(v.Restored && String.IsNullOrEmpty(v.CleanupWarning) && !File.Exists(v.Link) &&
                        !Directory.Exists(store), "kembali ke lokasi asli tanpa sisa " + v.CleanupWarning);
                    Check(File.ReadAllText(Path.Combine(source,file)) == text, "buka isi dan nama Unicode");
                    Check(File.ReadAllBytes(Path.Combine(source,"besar.mp4")).SequenceEqual(large), "GCM beberapa blok");
                    Check(Directory.Exists(Path.Combine(source, "Sub","Folder kosong")) &&
                        new FileInfo(Path.Combine(source,"kosong")).Length == 0, "folder dan file kosong");
                }
                File.WriteAllText(Path.Combine(source,file),"diubah");
                File.WriteAllText(Path.Combine(source,"baru.txt"),"baru");
                File.Delete(Path.Combine(source,"kosong"));
                Check(Directory.Exists(source) && !Directory.Exists(store), "menutup aplikasi tidak mengunci");
                using (var v = new Vault(source)) v.Create(secret);
                using (var v = Vault.FromStore(store))
                {
                    Directory.CreateDirectory(v.PendingFolder);
                    File.WriteAllText(Path.Combine(v.PendingFolder,"baru.txt"),"baru");
                    v.Unlock(secret);
                    Check(!v.Incomplete && File.ReadAllText(Path.Combine(source,"baru.txt")) == "baru",
                        "pemulihan setelah transisi terputus");
                    Check(!File.Exists(Path.Combine(source,"kosong")) &&
                        File.ReadAllText(Path.Combine(source,file)) == "diubah", "kunci manual setelah edit");
                }
                using (var v = new Vault(source)) v.Create(secret);
                using (var v = Vault.FromStore(store))
                {
                    File.Delete(v.Link);
                    File.WriteAllText(v.Link, "unrelated");
                    File.WriteAllText(Path.Combine(store,"unexpected.txt"),"unrelated");
                    v.Unlock(secret);
                    Check(v.Restored && v.Saved && v.CleanupWarning != null &&
                        File.ReadAllText(v.Link) == "unrelated" && File.ReadAllText(Path.Combine(store,"unexpected.txt")) == "unrelated",
                        "item tambahan dan pintasan lain tetap aman");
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
                using (var v = Vault.FromStore(damaged + ".kunci"))
                    Check(Fails<CryptographicException>(() => v.Unlock(secret)) && !Directory.Exists(damaged) && !v.Incomplete,
                        "data yang diubah ditolak sebelum pemulihan berkas");
                var empty = Path.Combine(home,"Kosong");
                Directory.CreateDirectory(empty);
                using (var v = new Vault(empty)) v.Create(secret);
                using (var v = Vault.FromStore(empty + ".kunci"))
                {
                    v.Unlock(secret);
                    Check(Directory.Exists(empty) && v.Count == 0 && !Directory.Exists(v.Store), "folder kosong siap diisi");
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
