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
        const string ShortcutDescription = "Unlock folder with Kunci";
        // Versions 0.1 and 0.2 used this description to identify their shortcuts.
        const string LegacyShortcutDescription = "Buka folder dengan Kunci";
        public readonly string Source, Store, Link, Name, Data, Working, Holding, Stage, IndexPath;
        public string OpenFolder { get { return Path.Combine(Working, Name); } }
        public string PendingFolder { get { return Path.Combine(Holding, Name); } }
        public bool IsOpen { get { return Directory.Exists(Working); } }
        public bool Incomplete { get { return Directory.Exists(Holding); } }
        public bool Saved { get { return File.Exists(IndexPath); } }
        public Action<string> Track = delegate {};
        public string CleanupWarning { get; private set; }
        public bool Restored { get; private set; }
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
            folder = Local.PathOf(folder, 201);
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
                throw new IOException("This folder is in use. Check other Kunci windows.");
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
                shortcut.Description = ShortcutDescription;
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
                throw new IOException("Use at least 12 characters.");
            if (Directory.Exists(Store) || File.Exists(Store) || File.Exists(Link) || Directory.Exists(Link))
                throw new IOException("A folder or shortcut already uses this name. Choose another name.");
            Progress("Checking folder…");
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
                Save(plan);
                // Re-derive from the password and read the committed index before moving the original.
                Crypto.Clear(key);
                Authenticate(password);
                EnsureLink();
                Local.NewDirectory(Holding);
                Directory.Move(Source, PendingFolder);
                try { Track(Store); }
                catch
                {
                    // Registration failed before any plaintext was removed.
                    Directory.Move(PendingFolder, Source);
                    throw;
                }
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
                throw new IOException("Free up at least as much disk space as the size of the folder.");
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
            Progress("Checking password…");
            Authenticate(password);
            if (Directory.Exists(Source) || File.Exists(Source))
                throw new IOException("The original location is occupied. Move the existing item at " + Source + " before trying again.");
            if (IsOpen)
            {
                Local.Parents(OpenFolder);
                if (!Directory.Exists(OpenFolder) || Incomplete) throw Local.Invalid();
                // A v0.1 session can contain edits newer than its encrypted snapshot.
                Local.Plain(OpenFolder);
                RestoreOriginal(OpenFolder, Working);
                return;
            }
            CheckSpace(entries.Where(x => !x.Directory && !File.Exists(Local.Child(PendingFolder, x.Name)))
                .Sum(x => x.Length));
            // A damaged object must not leave a newly opened subset on disk.
            int verified = 0;
            foreach (var item in entries.Where(x => !x.Directory))
            {
                Progress("Verifying file " + (++verified) + " of " + CountCache + "…");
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
                Progress("Decrypting file " + (++i) + " of " + CountCache + "…");
                if (File.Exists(p))
                {
                    // A verified file left by a previous interrupted operation.
                    Local.Plain(p);
                    using (var f = Index.Open(p))
                        if (!Crypto.Same(Local.Hash(f), e.Digest))
                            throw new IOException("This copy differs from the encrypted file. Save it elsewhere before continuing.\n" + p);
                    continue;
                }
                string part = Path.Combine(Stage, e.Id.ToString("N") + ".part");
                if (File.Exists(part))
                {
                    using (var f = Index.Open(part))
                        if (!Crypto.Same(Local.Hash(f), e.Digest))
                            throw new IOException("This temporary copy differs from the encrypted file. Check it before continuing.\n" + part);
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
            RestoreOriginal(PendingFolder, Holding);
        }

        bool MatchesSnapshot(string root)
        {
            foreach (var entry in entries)
            {
                string path = Local.Child(root, entry.Name);
                if (!File.Exists(path) && !Directory.Exists(path)) return false;
                Local.Parents(Path.GetDirectoryName(path));
                Local.Plain(path);
                if (entry.Directory)
                {
                    if (!Directory.Exists(path)) return false;
                    continue;
                }
                using (var file = Index.Open(path))
                    if (!Crypto.Same(Local.Hash(file), entry.Digest)) return false;
            }
            return true;
        }

        bool OwnLink()
        {
            if (!File.Exists(Link)) return false;
            Local.CheckItem(Link, false);
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            dynamic shortcut = shell.CreateShortcut(Link);
            try
            {
                string description = shortcut.Description;
                return (description == ShortcutDescription || description == LegacyShortcutDescription) &&
                    Local.Paths.Equals((string)shortcut.Arguments, "--open \"" + Store + "\"");
            }
            finally
            {
                Marshal.FinalReleaseComObject(shortcut);
                Marshal.FinalReleaseComObject(shell);
            }
        }

        void RestoreOriginal(string restored, string container)
        {
            Progress("Checking restored files…");
            bool matches = false;
            try { matches = MatchesSnapshot(restored); }
            catch (FileNotFoundException) { if (container != Working) throw; }
            catch (DirectoryNotFoundException) { if (container != Working) throw; }
            if (!matches && container != Working)
                throw new IOException("The restored files changed. Kunci kept the encrypted copy.");

            // Same volume rename commits the complete tree. Move never merges with a new destination.
            Local.Parents(restored);
            Directory.Move(restored, Source);
            Restored = true;
            try
            {
                if (OwnLink()) File.Delete(Link);
                if (!matches)
                {
                    CleanupWarning = "Changes from the earlier session were restored. The previous backup is still in " + Store;
                    return;
                }
                RemoveStore(container);
            }
            catch (Exception ex)
            {
                CleanupWarning = "Folder restored. Some Kunci data remains in " + Store + ". " + ex.Message;
            }
        }

        void RemoveStore(string container)
        {
            // Delete only the objects listed in this authenticated index. Fail closed
            // on unexpected contents, including files manually put in the store.
            Local.Parents(Store);
            foreach (var dir in new [] { Store, Stage, Data, container }) Local.CheckItem(dir, true);
            var files = entries.Where(x => !x.Directory).Select(ObjectPath).ToArray();
            string session = Path.Combine(Store, "Sesi");
            var known = new HashSet<string>(new[] { Data, Stage, container, IndexPath, session }, Local.Paths);
            if (Directory.EnumerateFileSystemEntries(Store).Any(x => !known.Contains(x)) ||
                Directory.EnumerateFileSystemEntries(container).Any() ||
                Directory.EnumerateFileSystemEntries(Stage).Any() ||
                !new HashSet<string>(files, Local.Paths).SetEquals(Directory.EnumerateFileSystemEntries(Data)) ||
                guard.Length != 0)
                throw new IOException("Check the unexpected items in the encrypted folder.");
            foreach (var path in files) Local.CheckItem(path, false);
            Local.CheckItem(IndexPath, false);
            Local.CheckItem(session, false);
            foreach (var path in files) File.Delete(path);
            Directory.Delete(Data);
            Directory.Delete(Stage);
            Directory.Delete(container);
            File.Delete(IndexPath);
            guard.Dispose();
            guard = null;
            File.Delete(session);
            Directory.Delete(Store);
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
                    if (list.Count > 200000) throw new IOException("The folder exceeds the limit of 200,000 items.");
                }
            }
            return list;
        }
        string ObjectPath(Entry entry) { return Path.Combine(Data, entry.Id.ToString("N") + ".bin"); }
        void Verify(Entry e, Stream output)
        {
            using (var f = Index.Open(ObjectPath(e)))
                if (!Crypto.Same(Crypto.Transform(f, output, key, e.Id, e.Length, false, false), e.Digest))
                    throw new CryptographicException("The encrypted file does not match the original.");
        }
        int countCache = -1;
        int CountCache { get { return countCache < 0 ? (countCache = Count) : countCache; } }
        void Save(List<Entry> plan)
        {
            int index = 0, count = plan.Count(x => !x.Directory);
            foreach (var e in plan.Where(x => !x.Directory))
            {
                Progress("Encrypting and verifying file " + (++index) + " of " + count + "…");
                using (var f = Local.Exclusive(Local.Child(Source, e.Name)))
                {
                    e.Length = f.Length;
                    using (var output = Index.Create(ObjectPath(e)))
                    {
                        e.Digest = Crypto.Transform(f, output, key, e.Id, e.Length, true, false);
                        output.Flush(true);
                    }
                    Verify(e, Stream.Null);
                }
            }
            var temp = Path.Combine(Store, Guid.NewGuid().ToString("N") + ".tmp");
            Index.Write(temp, Name, plan, key, salt);
            File.Move(temp, IndexPath);
            entries = plan;
            countCache = count;
        }
        void CleanVerified()
        {
            Progress("Locking folder…");
            Local.Parents(PendingFolder);
            var live = Scan(PendingFolder);
            var lookup = entries.ToDictionary(x => x.Name, Local.Paths);
            if (live.Count != lookup.Count || live.Any(x => !lookup.ContainsKey(x.Name) ||
                x.Directory != lookup[x.Name].Directory))
                throw new IOException("The folder contents changed. Check this location before trying again.\n" + PendingFolder);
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
                    Progress("Locking file " + (++done) + " of " + CountCache + "…");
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
                throw new IOException("A temporary copy remains. Check this location.\n" + Stage);
        }
        public void Dispose()
        {
            if (guard != null) { guard.Dispose(); guard = null; }
            Crypto.Clear(key); key = null;
            entries.Clear();
        }
    }
}
