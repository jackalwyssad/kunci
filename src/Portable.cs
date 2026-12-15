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

        static long SeekPortableIndex(FileStream file)
        {
            file.Position = 0;
            if (!Crypto.Same(Crypto.Read(file, PortableMagic.Length), PortableMagic))
                throw new InvalidDataException("Choose a portable .kunci file made with Kunci 0.6 or later.");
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
                output.Write(PortableMagic, 0, PortableMagic.Length);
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
