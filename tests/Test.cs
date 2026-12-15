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
                using (var v = Vault.FromStore(store))
                {
                    v.Unlock(secret);
                    Check(File.ReadAllText(Path.Combine(v.OpenFolder,file)) == text, "buka isi dan nama Unicode");
                    Check(File.ReadAllBytes(Path.Combine(v.OpenFolder,"besar.mp4")).SequenceEqual(large), "GCM beberapa blok");
                    Check(Directory.Exists(Path.Combine(v.OpenFolder, "Sub","Folder kosong")) &&
                        new FileInfo(Path.Combine(v.OpenFolder,"kosong")).Length == 0, "folder dan file kosong");
                    using (var other = Vault.FromStore(store))
                        Check(Fails<IOException>(() => other.Unlock(secret)), "dua sesi ditolak");
                    File.WriteAllText(Path.Combine(v.OpenFolder,file),"diubah");
                    File.WriteAllText(Path.Combine(v.OpenFolder,"baru.txt"),"baru");
                    File.Delete(Path.Combine(v.OpenFolder,"kosong"));
                }
                using (var v = Vault.FromStore(store))
                {
                    v.Unlock(secret);
                    Check(File.ReadAllText(Path.Combine(v.OpenFolder,file)) == "diubah","lanjut sesi terputus");
                    using (var held = File.OpenRead(Path.Combine(v.OpenFolder,file)))
                        Check(Fails<IOException>(v.Relock) && v.IsOpen, "gagal kunci kalau file sibuk");
                    v.Relock();
                    Check(!v.IsOpen && !v.Incomplete && !Directory.EnumerateFileSystemEntries(v.Stage).Any(), "kunci kembali");
                }
                using (var v = Vault.FromStore(store))
                {
                    v.Unlock(secret);
                    Check(!File.Exists(Path.Combine(v.OpenFolder,"kosong")) &&
                        File.ReadAllText(Path.Combine(v.OpenFolder,"baru.txt")) == "baru" &&
                        File.ReadAllText(Path.Combine(v.OpenFolder,file)) == "diubah", "tambah, edit, hapus");
                    Directory.Move(v.Working, v.Holding);
                    File.Delete(Path.Combine(v.PendingFolder,"baru.txt"));
                }
                using (var v = Vault.FromStore(store))
                {
                    v.Unlock(secret);
                    Check(!v.Incomplete && File.ReadAllText(Path.Combine(v.OpenFolder,"baru.txt")) == "baru",
                        "pemulihan setelah transisi terputus");
                    v.Relock();
                    var bin = Directory.GetFiles(v.Data).OrderByDescending(x => new FileInfo(x).Length).First();
                    using (var f = File.Open(bin,FileMode.Open,FileAccess.ReadWrite))
                    {
                        f.Position = 6;
                        var b = f.ReadByte();
                        f.Position--; f.WriteByte((byte)(b ^ 1));
                    }
                }
                using (var v = Vault.FromStore(store))
                    Check(Fails<CryptographicException>(() => v.Unlock(secret)) && !v.IsOpen && !v.Incomplete,
                        "data yang diubah ditolak sebelum pemulihan berkas");
                var empty = Path.Combine(home,"Kosong");
                Directory.CreateDirectory(empty);
                using (var v = new Vault(empty)) v.Create(secret);
                using (var v = Vault.FromStore(empty + ".kunci"))
                {
                    v.Unlock(secret);
                    Check(Directory.Exists(v.OpenFolder) && v.Count == 0, "folder kosong siap diisi");
                    v.Relock();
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
