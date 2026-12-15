using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Kunci
{
    sealed partial class Vault
    {
        // KUNCIP01 + little-endian Int64 index offset + encrypted objects in
        // index order + the authenticated v1 index. No absolute path or PC key.
        static readonly byte[] PortableMagic = Encoding.ASCII.GetBytes("KUNCIP01");
        const int PortableHeader = 16;

        // H01 uses the same encrypted index. Only the authenticated name may
        // determine the final folder, never the random filename on the drive.
        static readonly byte[] HiddenMagic = Encoding.ASCII.GetBytes("KUNCIH01");
        public const string HiddenDirectory = ".Kunci-Locks";
        readonly bool needsName;
        public static bool InHiddenDirectory(string file)
        {
            return Local.Paths.Equals(Path.GetFileName(Path.GetDirectoryName(file)), HiddenDirectory);
        }
        public static string RestoreParent(string file)
        {
            string dir = Path.GetDirectoryName(file);
            return InHiddenDirectory(file) ? Path.GetDirectoryName(dir) : dir;
        }
        public static string LockLabel(string path)
        {
            string id = Path.GetFileNameWithoutExtension(path);
            return "Hidden lock " + id.Substring(0, Math.Min(8, id.Length)).ToUpperInvariant();
        }
        static string HiddenPath(string source)
        {
            string dir = Local.Child(Path.GetDirectoryName(Local.PathOf(source)), HiddenDirectory);
            return Local.Child(dir, Guid.NewGuid().ToString("N") + ".kunci");
        }
        void ResolveName(string original)
        {
            if (String.IsNullOrWhiteSpace(original) || Path.GetFileName(original) != original)
                throw Local.Invalid();
            string path = Local.PathOf(Local.Child(RestoreParent(Store), original));
            Local.AllowLocation(path);
            Source = path;
        }
        void PrepareHiddenDirectory()
        {
            string dir = Path.GetDirectoryName(Store);
            Local.Parents(Path.GetDirectoryName(dir));
            if (!Directory.Exists(dir))
            {
                Local.NewDirectory(dir);
                Local.CheckItem(dir, true);
                File.SetAttributes(dir, File.GetAttributes(dir) | FileAttributes.Hidden);
            }
            Local.Parents(dir);
            Local.CheckItem(dir, true);
            if ((File.GetAttributes(dir) & FileAttributes.Hidden) == 0)
                throw new IOException("A visible .Kunci-Locks folder already exists. Move it or turn off Hide locked files.");
        }
        void RemoveEmptyHiddenDirectory()
        {
            if (!InHiddenDirectory(Store)) return;
            string dir = Path.GetDirectoryName(Store);
            Local.Parents(dir);
            Local.CheckItem(dir, true);
            if ((File.GetAttributes(dir) & FileAttributes.Hidden) != 0 && !Directory.EnumerateFileSystemEntries(dir).Any())
                Directory.Delete(dir, false);
        }
        public static IEnumerable<string> FindAt(string parent)
        {
            Local.Parents(parent);
            var files = Directory.EnumerateFileSystemEntries(parent, "*.kunci");
            var hidden = Path.Combine(parent, HiddenDirectory);
            if (Directory.Exists(hidden))
            {
                Local.Parents(hidden);
                Local.Plain(hidden);
                files = files.Concat(Directory.EnumerateFiles(hidden, "*.kunci"));
            }
            return files.Where(x => x.EndsWith(".kunci", StringComparison.OrdinalIgnoreCase) &&
                (File.GetAttributes(x) & FileAttributes.ReparsePoint) == 0 &&
                (File.Exists(x) || File.Exists(Path.Combine(x, Header)))).OrderBy(x => x);
        }

        static long SeekPortableIndex(FileStream file, out bool hidden)
        {
            file.Position = 0;
            var magic = Crypto.Read(file, PortableMagic.Length);
            hidden = Crypto.Same(magic, HiddenMagic);
            if (!hidden && !Crypto.Same(magic, PortableMagic))
                throw new InvalidDataException("Choose a portable .kunci file made with Kunci.");
            long offset = BitConverter.ToInt64(Crypto.Read(file, 8), 0);
            if (offset < PortableHeader || offset >= file.Length) throw Local.Invalid();
            file.Position = offset;
            return offset;
        }

        static void SetOffsets(List<Entry> records, long indexOffset)
        {
            // The header is only a locator. Never trust it to size an object.
            long position = PortableHeader;
            foreach (var entry in records.Where(x => !x.Directory))
            {
                long size = Crypto.StoredSize(entry.Length);
                if (size > indexOffset - position) throw Local.Invalid();
                entry.Offset = position;
                position += size;
            }
            if (position != indexOffset) throw Local.Invalid();
        }

        void WritePortable(List<Entry> plan)
        {
            string temp = Path.Combine(Path.GetDirectoryName(Source), Guid.NewGuid().ToString("N") + ".part");
            int i = 0, total = plan.Count(x => !x.Directory);
            using (var output = Local.BeginRestore(temp))
            {
                output.Write(Hidden ? HiddenMagic : PortableMagic, 0, PortableMagic.Length);
                output.Write(new byte[8], 0, 8);
                foreach (var e in plan.Where(x => !x.Directory))
                {
                    Progress("Encrypting file " + (++i) + " of " + total + "…");
                    using (var input = Local.Exclusive(Local.Child(Source, e.Name)))
                    {
                        e.Length = input.Length;
                        e.Digest = Crypto.Transform(input, output, key, e.Id, e.Length, true, false);
                    }
                }
                long offset = output.Position;
                Index.Write(output, Name, plan, key, salt);
                output.Position = PortableMagic.Length;
                output.Write(BitConverter.GetBytes(offset), 0, 8);
                Local.FinishRestore(output);
            }
            File.Move(temp, Store);
        }

        void CreatePortable(List<Entry> plan, string password)
        {
            if (Hidden) PrepareHiddenDirectory();
            WritePortable(plan);
            Enter();
            Crypto.Clear(key);
            Authenticate(password);
            if (entries.Count != plan.Count) throw Local.Invalid();
            int i = 0;
            foreach (var e in entries.Where(x => !x.Directory))
            {
                Progress("Verifying file " + (++i) + " of " + CountCache + "…");
                Verify(e, Stream.Null);
            }
            // Hold the verified file exclusively until all originals are checked.
            // Moving within the selected drive avoids copying plaintext to this PC.
            Local.NewDirectory(Holding);
            Local.Parents(Holding);
            Directory.Move(Source, PendingFolder);
            try { Track(Reference); }
            catch
            {
                Directory.Move(PendingFolder, Source);
                Directory.Delete(Holding, false);
                Local.RemoveOnClose(guard);
                throw;
            }
            CleanVerified();
        }
    }
}
