using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Kunci
{
    sealed partial class Vault : IDisposable
    {
        public const string Header = "Index.kunci";
        const string ShortcutDescription = "Unlock folder with Kunci";
        // Versions 0.1 and 0.2 used this description to identify their shortcuts.
        const string LegacyShortcutDescription = "Buka folder dengan Kunci";
        internal static string StorageRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Kunci\Vaults");
        readonly bool legacy;
        public readonly bool Portable, Hidden;
        public string Source { get; private set; }
        public string Name { get { return Path.GetFileName(Source); } }
        public readonly string Store, Link, Data, Working, Holding, Stage, IndexPath;
        // New shortcuts and protected catalog entries carry the original path.
        // The old adjacent layout always used the full *.kunci directory path.
        public string Reference { get { return legacy || Portable ? Store : Source; } }
        public string BackupId { get { return legacy || Portable ? null : Path.GetFileName(Store); } }
        public string OpenFolder { get { return Path.Combine(Working, Name); } }
        public string PendingFolder { get { return Path.Combine(Holding, legacy ? Name : "Files"); } }
        public bool IsOpen { get { return legacy && Directory.Exists(Working); } }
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

        static string StorageId(string source)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(source.ToUpperInvariant())), 0, 16)
                    .Replace("-", "").ToLowerInvariant();
        }

        public Vault(string source) : this(source, false, false) {}
        public static Vault ForLock(string source, bool portable, bool hide = false)
        {
            if (hide && !portable) throw Local.Invalid();
            return new Vault(source, false, portable, hide ? HiddenPath(source) : null);
        }
        Vault(string source, bool adjacent, bool portable, string hiddenPath = null, bool resolveName = false)
        {
            legacy = adjacent;
            Portable = portable;
            Source = Local.PathOf(source);
            Hidden = hiddenPath != null;
            needsName = resolveName;
            string id = StorageId(Hidden ? Path.GetFileName(hiddenPath) : Portable ? Source.Substring(3) : Source);
            Store = hiddenPath ?? (legacy || Portable ? Source + ".kunci" : Local.PathOf(Path.Combine(StorageRoot, id), 201));
            Link = Portable ? Store : Source + ".lnk";
            IndexPath = Portable ? Store : Path.Combine(Store, Header);
            Data = Path.Combine(Store, "Data");
            Stage = Path.Combine(Store, "Sementara");
            Working = Path.Combine(Store, "Terbuka");
            // Directory.Move must stay on the original volume even when AppData
            // is on C: and the user picked a folder on another NTFS drive.
            bool sameVolume = Local.Paths.Equals(Path.GetPathRoot(Source), Path.GetPathRoot(Store));
            Holding = legacy ? Path.Combine(Store, "Transisi") : sameVolume && !Portable ? Path.Combine(Store, "Work") :
                Path.Combine(Path.GetDirectoryName(Source), ".Kunci-" + id.Substring(0, 16) + ".tmp");
            Local.Child(Holding, legacy ? Name : "Files");
            if (!legacy) Local.Child(Holding, Guid.Empty.ToString("N") + ".part");
        }
        public static Vault FromReference(string path)
        {
            if (path.EndsWith(".kunci", StringComparison.OrdinalIgnoreCase)) return FromStore(path);
            return CheckSaved(new Vault(path));
        }
        public static Vault FromStore(string folder)
        {
            folder = Local.PathOf(folder, 243);
            if (!folder.EndsWith(".kunci", StringComparison.OrdinalIgnoreCase)) throw Local.Invalid();
            var source = folder.Substring(0, folder.Length-6);
            if (File.Exists(folder))
            {
                Local.Parents(folder);
                Local.Plain(folder);
                bool hidden;
                using (var file = Index.Open(folder)) SeekPortableIndex(file, out hidden);
                if (hidden)
                {
                    var placeholder = Local.Child(RestoreParent(folder), "_");
                    Local.AllowLocation(placeholder);
                    return new Vault(placeholder, false, true, folder, true);
                }
                Local.AllowLocation(source);
                return ForLock(source, true);
            }
            return CheckSaved(new Vault(source, true, false));
        }
        static Vault CheckSaved(Vault v)
        {
            if (!Directory.Exists(v.Store))
                throw new IOException("The encrypted data for this folder is missing. Check the drive and your backup.\n" + v.Source);
            Local.Parents(v.Store);
            Local.Plain(v.Store);
            if (!v.Saved) throw Local.Invalid();
            return v;
        }
        void Enter()
        {
            if (guard != null) throw new InvalidOperationException();
            Local.Parents(Store);
            if (Portable)
            {
                guard = Local.Exclusive(Store);
                return;
            }
            Local.Plain(Store); Local.Plain(Data); Local.Plain(Stage);
            string file = Path.Combine(Store, "Sesi");
            if (File.Exists(file)) Local.Plain(file);
            try { guard = new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException)
            {
                throw new IOException("This folder is in use. Check other Kunci windows.");
            }
        }
        static void MakeLink(string link, string reference)
        {
            var type = Type.GetTypeFromProgID("WScript.Shell", true);
            dynamic shell = Activator.CreateInstance(type);
            string temp = Path.Combine(Path.GetDirectoryName(link), Guid.NewGuid().ToString("N") + ".lnk");
            dynamic shortcut = shell.CreateShortcut(temp);
            try
            {
                var exe = System.Reflection.Assembly.GetEntryAssembly().Location;
                shortcut.TargetPath = exe;
                shortcut.Arguments = "--open \"" + reference + "\"";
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
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
        public void EnsureLink()
        {
            if (Portable)
            {
                if (!Saved) throw new IOException("Reconnect the drive containing the .kunci file.");
                return;
            }
            if (!File.Exists(Link)) MakeLink(Link, Reference);
        }
        public void Create(string password)
        {
            Local.AllowSource(Source);
            if (!Portable && Local.UsePortable(Source))
                throw new IOException("Select Portable lock to keep encrypted data on this drive.");
            if (legacy || Local.Within(Source, StorageRoot) || Local.Within(StorageRoot, Source))
                throw new IOException("Choose a personal folder outside Kunci’s data directory.");
            if (String.IsNullOrWhiteSpace(password) || password.Length < 12)
                throw new IOException("Use at least 12 characters.");
            if (Directory.Exists(Store) || File.Exists(Store) || File.Exists(Source + ".lnk") || Directory.Exists(Source + ".lnk") ||
                Directory.Exists(Source + ".kunci") || File.Exists(Source + ".kunci") ||
                Directory.Exists(Holding) || File.Exists(Holding))
                throw new IOException("A folder or shortcut already uses this name. Choose another name.");
            Progress("Checking folder…");
            var plan = Scan(Source);
            CheckSpace(Store, plan.Where(x => !x.Directory).Sum(x => Crypto.StoredSize(x.Length)));
            salt = Crypto.Random(32);
            key = Crypto.Derive(password, salt);
            if (Portable)
            {
                CreatePortable(plan, password);
                return;
            }
            var appData = Path.GetDirectoryName(StorageRoot);
            Local.Parents(Path.GetDirectoryName(appData));
            if (!Directory.Exists(appData)) Local.NewDirectory(appData);
            Local.CheckItem(appData, true);
            if (!Directory.Exists(StorageRoot)) Local.NewDirectory(StorageRoot);
            Local.Parents(StorageRoot);
            Local.CheckItem(StorageRoot, true);
            Local.NewDirectory(Store);
            bool linked = false, workspace = false, moved = false;
            try
            {
                Local.NewDirectory(Data);
                Local.NewDirectory(Stage);
                Enter();
                Save(plan);
                // Re-derive from the password and read the committed index before moving the original.
                Crypto.Clear(key);
                Authenticate(password);
                MakeLink(Link, Reference);
                linked = true;
                Local.NewDirectory(Holding);
                workspace = true;
                Local.Parents(Holding);
                Directory.Move(Source, PendingFolder);
                moved = true;
                try { Track(Reference); }
                catch
                {
                    // Registration failed before any plaintext was removed.
                    Directory.Move(PendingFolder, Source);
                    moved = false;
                    throw;
                }
                CleanVerified();
            }
            catch
            {
                // Before the move, or after a successful rollback, the original
                // is still authoritative. Preserve the failed import separately
                // so that its deterministic ID will not block the next attempt.
                if (!moved && Directory.Exists(Source))
                {
                    if (linked && OwnLink()) File.Delete(Link);
                    if (workspace && !Directory.EnumerateFileSystemEntries(Holding).Any())
                        Directory.Delete(Holding);
                    if (guard != null) { guard.Dispose(); guard = null; }
                    var failed = Store + "-incomplete-" + Guid.NewGuid().ToString("N").Substring(0,8);
                    Directory.Move(Store, failed);
                }
                throw;
            }
        }
        static void CheckSpace(string path, long needed)
        {
            var drive = new DriveInfo(Path.GetPathRoot(path));
            long available = drive.AvailableFreeSpace;
            if (needed > available - 1024*1024)
                throw new IOException("Free up at least as much space as the size of the folder on drive " + drive.Name);
        }
        void Authenticate(string password)
        {
            if (Portable)
            {
                bool hidden;
                long offset = SeekPortableIndex(guard, out hidden);
                if (hidden != Hidden) throw Local.Invalid();
                salt = Index.Salt(guard);
                key = Crypto.Derive(password, salt);
                entries = Index.Read(guard, Name, PendingFolder, key, needsName ? (Action<string>)ResolveName : null);
                SetOffsets(entries, offset);
                return;
            }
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
            string parent = Path.GetDirectoryName(Source);
            if (!Directory.Exists(parent)) throw new IOException("Restore the original parent folder first.\n" + parent);
            Local.Parents(parent);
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
            CheckSpace(Source, entries.Where(x => !x.Directory && !File.Exists(Local.Child(PendingFolder, x.Name)))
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
                string part = Path.Combine(legacy ? Stage : Holding, e.Id.ToString("N") + ".part");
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
            int seen = Directory.EnumerateFileSystemEntries(root).Count();
            foreach (var entry in entries)
            {
                string path = Local.Child(root, entry.Name);
                if (!File.Exists(path) && !Directory.Exists(path)) return false;
                Local.Parents(Path.GetDirectoryName(path));
                Local.Plain(path);
                if (entry.Directory)
                {
                    if (!Directory.Exists(path)) return false;
                    seen += Directory.EnumerateFileSystemEntries(path).Count();
                    continue;
                }
                using (var file = Index.Open(path))
                    if (!Crypto.Same(Local.Hash(file), entry.Digest)) return false;
            }
            return seen == entries.Count;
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
                    Local.Paths.Equals((string)shortcut.Arguments, "--open \"" + Reference + "\"");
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
            Local.Parents(Path.GetDirectoryName(Source));
            Directory.Move(restored, Source);
            Restored = true;
            try
            {
                if (Portable)
                {
                    Directory.Delete(container, false);
                    Local.RemoveOnClose(guard);
                    guard.Dispose();
                    guard = null;
                    if (Hidden) RemoveEmptyHiddenDirectory();
                    return;
                }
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
            var known = new HashSet<string>(new[] { Data, Stage, IndexPath, session }, Local.Paths);
            if (Local.Within(container, Store)) known.Add(container);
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
                    Local.Child(Source, relative);
                    Local.Plain(p);
                    bool dir = Directory.Exists(p);
                    if (dir && Local.Paths.Equals(Path.GetFileName(p), HiddenDirectory))
                        throw new IOException("Unlock hidden files inside this folder before locking it.");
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
            if (Portable)
            {
                guard.Position = e.Offset;
                if (!Crypto.Same(Crypto.Transform(guard, output, key, e.Id, e.Length, false, false, true), e.Digest))
                    throw new CryptographicException("The portable file failed verification.");
                return;
            }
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
            // The portable index was authenticated from the still-exclusive file
            // before moving the source. For a directory store, reopen its index.
            var committed = entries;
            if (!Portable)
            {
                using (var index = Index.Open(IndexPath))
                {
                    if (!Crypto.Same(Index.Salt(index), salt)) throw Local.Invalid();
                    committed = Index.Read(index, Name, PendingFolder, key);
                    if (committed.Count != entries.Count) throw Local.Invalid();
                }
            }
            int done = 0;
            foreach (var e in committed.Where(x => !x.Directory))
            {
                Entry current;
                if (!lookup.TryGetValue(e.Name, out current) || current.Id != e.Id ||
                    !Crypto.Same(current.Digest, e.Digest)) throw Local.Invalid();
                Progress("Locking file " + (++done) + " of " + CountCache + "…");
                if (Portable)
                {
                    Verify(e, Stream.Null);
                    Local.RemoveVerified(Local.Child(PendingFolder, e.Name), e.Digest);
                    continue;
                }
                using (var saved = Index.Open(ObjectPath(e)))
                {
                    if (!Crypto.Same(Crypto.Transform(saved, Stream.Null, key, e.Id, e.Length, false, false), e.Digest))
                        throw Local.Invalid();
                    Local.RemoveVerified(Local.Child(PendingFolder, e.Name), e.Digest);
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
            if (!Portable && Directory.EnumerateFileSystemEntries(Stage).Any())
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
