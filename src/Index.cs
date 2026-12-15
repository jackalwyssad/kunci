using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Kunci
{
    sealed class Entry
    {
        public string Name;
        public long Time, Length;
        public byte[] Digest;
        public Guid Id;
        // Computed from authenticated lengths, never loaded as a file offset.
        public long Offset;
        public bool Directory { get { return Id == Guid.Empty; } }
    }
    static class Index
    {
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("KUNCI01\n");
        const int Limit = 32 * 1024 * 1024;
        public static FileStream Open(string file)
        {
            Local.Plain(file);
            return new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        public static FileStream Create(string file)
        {
            return new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }
        public static byte[] Salt(Stream input)
        {
            if (!Crypto.Same(Crypto.Read(input, Magic.Length), Magic)) throw Local.Invalid();
            return Crypto.Read(input, 32);
        }
        public static void Write(string path, string name, List<Entry> entries, byte[] key, byte[] salt)
        {
            using (var f = Create(path)) Write(f, name, entries, key, salt);
        }
        public static void Write(FileStream f, string name, List<Entry> entries, byte[] key, byte[] salt)
        {
            using (var memory = new MemoryStream())
            using (var writer = new BinaryWriter(memory))
            {
                writer.Write(name);
                writer.Write(entries.Count);
                foreach (Entry e in entries)
                {
                    writer.Write(e.Name);
                    writer.Write(e.Time);
                    writer.Write(e.Id.ToByteArray());
                    if (!e.Directory)
                    {
                        writer.Write(e.Length);
                        writer.Write(e.Digest);
                    }
                    if (memory.Length > Limit) throw new IOException("The file index is too large.");
                }
                writer.Flush();
                memory.Position = 0;
                var id = Guid.NewGuid();
                f.Write(Magic, 0, Magic.Length);
                f.Write(salt, 0, salt.Length);
                f.Write(id.ToByteArray(), 0, 16);
                f.Write(BitConverter.GetBytes((int)memory.Length), 0, 4);
                Crypto.Transform(memory, f, key, id, memory.Length, true, true);
                f.Flush(true);
                Crypto.Clear(memory.GetBuffer());
            }
        }
        public static List<Entry> Read(Stream input, string name, string target, byte[] key, Action<string> restoreName = null)
        {
            var id = new Guid(Crypto.Read(input, 16));
            int size = BitConverter.ToInt32(Crypto.Read(input, 4), 0);
            if (size < 5 || size > Limit) throw Local.Invalid();
            var list = new List<Entry>();
            var paths = new HashSet<string>(Local.Paths);
            using (var memory = new MemoryStream())
            using (var reader = new BinaryReader(memory))
            {
                try { Crypto.Transform(input, memory, key, id, size, false, true); }
                catch (CryptographicException)
                {
                    throw new CryptographicException("Incorrect password or damaged Kunci data.");
                }
                memory.Position = 0;
                string original = reader.ReadString();
                if (restoreName != null) restoreName(original);
                else if (!Local.Paths.Equals(original, name))
                    throw new IOException("The encrypted folder was renamed. Restore its original name.");
                int count = reader.ReadInt32();
                if (count < 0 || count > 200000) throw Local.Invalid();
                for (int i=0; i<count; i++)
                {
                    var e = new Entry { Name = reader.ReadString(), Time = reader.ReadInt64(),
                        Id = new Guid(Crypto.Read(memory, 16)) };
                    if (!paths.Add(Local.Child(target, e.Name))) throw Local.Invalid();
                    if (!e.Directory)
                    {
                        e.Length = reader.ReadInt64();
                        e.Digest = Crypto.Read(memory, 32);
                        if (e.Length < 0) throw Local.Invalid();
                    }
                    list.Add(e);
                }
                if (memory.Position != size) throw Local.Invalid();
                Crypto.Clear(memory.GetBuffer());
            }
            return list;
        }
    }
}
