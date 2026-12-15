using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Kunci
{
    sealed class Vault : IDisposable
    {
        public const string Header = "Index.kunci";
        public readonly string Source, Store, Link, Name, Data, Working, Holding, Stage, IndexPath;
        public string OpenFolder { get { return Path.Combine(Working, Name); } }
        public string PendingFolder { get { return Path.Combine(Holding, Name); } }
        public bool IsOpen { get { return Directory.Exists(Working); } }
        public bool Incomplete { get { return Directory.Exists(Holding); } }
        public bool Saved { get { return File.Exists(IndexPath); } }
        public Action<string> Progress = delegate {};
        public int Count { get { return entries.Count(x => !x.Directory); } }
        FileStream guard;
        byte[] key, salt;
        List<Entry> entries = new List<Entry>();

        public Vault(string source)
        {
            Source = Local.PathOf(source);
            Name = Path.GetFileName(Source);
            Store = Source + ".kunci";
            Link = Source + ".lnk";
            IndexPath = Path.Combine(Store, Header);
            Data = Path.Combine(Store, "Data");
            Stage = Path.Combine(Store, "Sementara");
            Working = Path.Combine(Store, "Terbuka");
            Holding = Path.Combine(Store, "Transisi");
            Local.Child(Holding, Name);
        }
        public static Vault FromStore(string folder)
        {
            folder = Local.PathOf(folder);
            if (!folder.EndsWith(".kunci", StringComparison.OrdinalIgnoreCase)) throw Local.Invalid();
            var v = new Vault(folder.Substring(0, folder.Length-6));
            Local.Parents(v.Store);
            Local.Plain(v.Store);
            if (!v.Saved) throw Local.Invalid();
            return v;
        }
        void Enter()
        {
            if (guard != null) throw new InvalidOperationException();
            Local.Parents(Store);
            Local.Plain(Store); Local.Plain(Data); Local.Plain(Stage);
            string file = Path.Combine(Store, "Sesi");
            if (File.Exists(file)) Local.Plain(file);
            try { guard = new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException)
            {
                throw new IOException("Folder sedang dipakai. Periksa jendela Kunci lainnya.");
            }
        }
        static void MakeLink(string link, string folder)
        {
            var type = Type.GetTypeFromProgID("WScript.Shell", true);
            dynamic shell = Activator.CreateInstance(type);
            string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".lnk");
            dynamic shortcut = shell.CreateShortcut(temp);
            try
            {
                var exe = System.Reflection.Assembly.GetEntryAssembly().Location;
                shortcut.TargetPath = exe;
                shortcut.Arguments = "--open \"" + folder + "\"";
                shortcut.WorkingDirectory = Path.GetDirectoryName(exe);
                shortcut.IconLocation = exe + ",0";
                shortcut.Description = "Buka folder dengan Kunci";
                shortcut.Save();
                File.Move(temp, link);
            }
            finally
            {
                Marshal.FinalReleaseComObject(shortcut);
                Marshal.FinalReleaseComObject(shell);
            }
        }
        public void EnsureLink()
        {
            if (!File.Exists(Link)) MakeLink(Link, Store);
        }
        public void Create(string password)
        {
            Local.AllowSource(Source);
            if (String.IsNullOrWhiteSpace(password) || password.Length < 12)
                throw new IOException("Gunakan setidaknya 12 karakter.");
            if (Directory.Exists(Store) || File.Exists(Store) || File.Exists(Link) || Directory.Exists(Link))
                throw new IOException("Nama ini sudah dipakai untuk data atau pintasan lain. Pilih nama berbeda.");
            Progress("Memeriksa folder…");
            var plan = Scan(Source);
            CheckSpace(plan.Sum(x => x.Length));
            salt = Crypto.Random(32);
            key = Crypto.Derive(password, salt);
            Local.NewDirectory(Store);
            try
            {
                Local.NewDirectory(Data);
                Local.NewDirectory(Stage);
                Enter();
                Save(plan, Source);
                // Re-derive from the password and read the committed index before moving the original.
                Crypto.Clear(key);
                Authenticate(password);
                EnsureLink();
                Local.NewDirectory(Holding);
                Directory.Move(Source, PendingFolder);
                File.SetAttributes(Store, File.GetAttributes(Store) | FileAttributes.Hidden);
                CleanVerified();
            }
            catch
            {
                // Never clean up the user's source on a failed import. Expose any
                // incomplete store if it has no valid shortcut yet.
                if (Directory.Exists(Source) && Directory.Exists(Store))
                    File.SetAttributes(Store, File.GetAttributes(Store) & ~FileAttributes.Hidden);
                throw;
            }
        }
        void CheckSpace(long needed)
        {
            long available = new DriveInfo(Path.GetPathRoot(Store)).AvailableFreeSpace;
            if (needed > available - 1024*1024)
                throw new IOException("Ruang kosong tidak cukup. Sisakan ruang setidaknya sebesar isi folder.");
        }
        void Authenticate(string password)
        {
            using (var f = Index.Open(IndexPath))
            {
                salt = Index.Salt(f);
                key = Crypto.Derive(password, salt);
                entries = Index.Read(f, Name, PendingFolder, key);
            }
        }
        public void Unlock(string password)
        {
            Enter();
            Progress("Memeriksa kata sandi…");
            Authenticate(password);
            if (IsOpen)
            {
                Local.Parents(OpenFolder);
                if (!Directory.Exists(OpenFolder) || Incomplete) throw Local.Invalid();
                // Resume an already open folder. Never overwrite unsaved edits.
                return;
            }
            CheckSpace(entries.Where(x => !x.Directory && !File.Exists(Local.Child(PendingFolder, x.Name)))
                .Sum(x => x.Length));
            // A damaged object must not leave a newly opened subset on disk.
            int verified = 0;
            foreach (var item in entries.Where(x => !x.Directory))
            {
                Progress("Memeriksa berkas " + (++verified) + " dari " + CountCache + "…");
                Verify(item, Stream.Null);
            }
            if (!Incomplete) Local.NewDirectory(Holding);
            Local.Plain(Holding);
            if (!Directory.Exists(PendingFolder)) Local.NewDirectory(PendingFolder);
            Local.Plain(PendingFolder);
            int i = 0;
            foreach (var e in entries)
            {
                string p = Local.Child(PendingFolder, e.Name);
                Local.Parents(Path.GetDirectoryName(p));
                if (e.Directory)
                {
                    if (!Directory.Exists(p)) Local.NewDirectory(p);
                    Local.Plain(p);
                    continue;
                }
                Progress("Membuka berkas " + (++i) + " dari " + CountCache + "…");
                if (File.Exists(p))
                {
                    // A verified file left by a previous interrupted operation.
                    Local.Plain(p);
                    using (var f = Index.Open(p))
                        if (!Crypto.Same(Local.Hash(f), e.Digest))
                            throw new IOException("Salinan dalam Transisi berbeda. Simpan salinan itu di lokasi lain sebelum melanjutkan.");
                    continue;
                }
                string part = Path.Combine(Stage, e.Id.ToString("N") + ".part");
                if (File.Exists(part))
                {
                    using (var f = Index.Open(part))
                        if (!Crypto.Same(Local.Hash(f), e.Digest))
                            throw new IOException("Salinan di folder Sementara tidak cocok. Periksa salinan itu dahulu.");
                }
                else using (var output = Local.BeginRestore(part))
                {
                    Verify(e, output);
                    Local.FinishRestore(output);
                }
                File.SetLastWriteTimeUtc(part, new DateTime(e.Time, DateTimeKind.Utc));
                File.Move(part, p);
            }
            foreach (var e in entries.Where(x => x.Directory).Reverse())
                Directory.SetLastWriteTimeUtc(Local.Child(PendingFolder,e.Name), new DateTime(e.Time, DateTimeKind.Utc));
            Directory.Move(Holding, Working);
        }

        public void Relock()
        {
            if (key == null || guard == null || !IsOpen || Incomplete) throw Local.Invalid();
            Local.Parents(OpenFolder); Local.Plain(OpenFolder);
            Local.Parents(Data); Local.Plain(Data); Local.Plain(Stage);
            Progress("Memeriksa perubahan…");
            var plan = Scan(OpenFolder);
            Save(plan, OpenFolder);
            Directory.Move(Working, Holding);
            CleanVerified();
        }
        List<Entry> Scan(string root)
        {
            var list = new List<Entry>();
            var todo = new Stack<string>();
            todo.Push(root);
            while (todo.Count > 0)
            {
                string current = todo.Pop();
                Local.CheckItem(current, true);
                foreach (string p in Directory.EnumerateFileSystemEntries(current))
                {
                    string relative = p.Substring(root.Length+1);
                    Local.Child(PendingFolder, relative);
                    Local.Child(OpenFolder, relative);
                    Local.Plain(p);
                    bool dir = Directory.Exists(p);
                    if (dir) todo.Push(p);
                    long size = 0;
                    if (!dir) using (var input = Local.Exclusive(p)) size = input.Length;
                    list.Add(new Entry { Name = relative, Time = File.GetLastWriteTimeUtc(p).Ticks,
                        Length = size, Id = dir ? Guid.Empty : Guid.NewGuid() });
                    if (list.Count > 200000) throw new IOException("Batas 200.000 item terlampaui.");
                }
            }
            return list;
        }
        string ObjectPath(Entry entry) { return Path.Combine(Data, entry.Id.ToString("N") + ".bin"); }
        void Verify(Entry e, Stream output)
        {
            using (var f = Index.Open(ObjectPath(e)))
                if (!Crypto.Same(Crypto.Transform(f, output, key, e.Id, e.Length, false, false), e.Digest))
                    throw new CryptographicException("Isi berkas terenkripsi tidak cocok.");
        }
        int countCache = -1;
        int CountCache { get { return countCache < 0 ? (countCache = Count) : countCache; } }
        void Save(List<Entry> plan, string root)
        {
            var old = entries.Where(x => !x.Directory).ToDictionary(x => x.Name, Local.Paths);
            int index = 0, count = plan.Count(x => !x.Directory);
            foreach (var e in plan.Where(x => !x.Directory))
            {
                Progress("Mengenkripsi dan memeriksa " + (++index) + " dari " + count + " berkas…");
                using (var f = Local.Exclusive(Local.Child(root, e.Name)))
                {
                    e.Length = f.Length;
                    e.Digest = Local.Hash(f);
                    Entry prior;
                    if (old.TryGetValue(e.Name, out prior) && Crypto.Same(prior.Digest, e.Digest))
                        e.Id = prior.Id;
                    else
                    {
                        f.Position = 0;
                        using (var output = Index.Create(ObjectPath(e)))
                        {
                            if (!Crypto.Same(Crypto.Transform(f, output, key, e.Id, e.Length, true, false), e.Digest))
                                throw new IOException("Berkas berubah saat dibaca.");
                            output.Flush(true);
                        }
                    }
                    Verify(e, Stream.Null);
                }
            }
            var temp = Path.Combine(Store, Guid.NewGuid().ToString("N") + ".tmp");
            Index.Write(temp, Name, plan, key, salt);
            using (var f = Index.Open(temp))
            {
                if (!Crypto.Same(Index.Salt(f), salt)) throw Local.Invalid();
                var loaded = Index.Read(f, Name, PendingFolder, key);
                if (loaded.Count != plan.Count) throw Local.Invalid();
            }
            if (Saved)
            {
                Local.Plain(IndexPath);
                File.Replace(temp, IndexPath, null);
            }
            else File.Move(temp, IndexPath);
            entries = plan;
            countCache = count;
            var keep = new HashSet<Guid>(plan.Select(x => x.Id));
            foreach (var prior in old.Values)
                if (!keep.Contains(prior.Id))
                {
                    // Only obsolete authenticated object IDs are eligible, never arbitrary directory contents.
                    string file = ObjectPath(prior);
                    if (File.Exists(file)) { Local.Plain(file); File.Delete(file); }
                }
        }
        void CleanVerified()
        {
            Progress("Mengunci folder…");
            Local.Parents(PendingFolder);
            var live = Scan(PendingFolder);
            var lookup = entries.ToDictionary(x => x.Name, Local.Paths);
            if (live.Count != lookup.Count || live.Any(x => !lookup.ContainsKey(x.Name) ||
                x.Directory != lookup[x.Name].Directory))
                throw new IOException("Isi folder berubah. Periksa folder Transisi sebelum mencoba kembali.");
            using (var index = Index.Open(IndexPath))
            {
                if (!Crypto.Same(Index.Salt(index), salt)) throw Local.Invalid();
                var committed = Index.Read(index, Name, PendingFolder, key);
                if (committed.Count != entries.Count) throw Local.Invalid();
                int done = 0;
                foreach (var e in committed.Where(x => !x.Directory))
                {
                    Entry current;
                    if (!lookup.TryGetValue(e.Name, out current) || current.Id != e.Id ||
                        !Crypto.Same(current.Digest, e.Digest)) throw Local.Invalid();
                    Progress("Mengunci berkas " + (++done) + " dari " + CountCache + "…");
                    using (var saved = Index.Open(ObjectPath(e)))
                    {
                        if (!Crypto.Same(Crypto.Transform(saved, Stream.Null, key, e.Id, e.Length, false, false), e.Digest))
                            throw Local.Invalid();
                        Local.RemoveVerified(Local.Child(PendingFolder, e.Name), e.Digest);
                    }
                }
            }
            foreach (var e in entries.Where(x => x.Directory).Reverse())
            {
                string path = Local.Child(PendingFolder, e.Name);
                Local.Parents(path);
                Directory.Delete(path, false);
            }
            Directory.Delete(PendingFolder, false);
            Directory.Delete(Holding, false);
            if (Directory.EnumerateFileSystemEntries(Stage).Any())
                throw new IOException("Salinan sementara masih ada. Periksa folder Sementara di penyimpanan Kunci.");
        }
        public void Dispose()
        {
            if (guard != null) { guard.Dispose(); guard = null; }
            Crypto.Clear(key); key = null;
            entries.Clear();
        }
    }
}
