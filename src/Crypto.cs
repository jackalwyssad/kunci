using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Kunci
{
    // Windows CNG. Format 1 uses different keys for each index and each object.
    internal static class Crypto
    {
        const int Block = 1024 * 1024;
        const int TagLength = 16;
        const string Library = "bcrypt.dll";

        [StructLayout(LayoutKind.Sequential)]
        struct Authentication
        {
            public int Size, Version;
            public IntPtr Nonce;
            public int NonceLength;
            public IntPtr Aad;
            public int AadLength;
            public IntPtr Tag;
            public int TagLength;
            public IntPtr Mac;
            public int MacLength, TotalAad;
            public long TotalData;
            public int Flags;
        }
        [DllImport(Library, CharSet=CharSet.Unicode)]
        static extern int BCryptOpenAlgorithmProvider(out IntPtr alg, string name, string provider, int flags);
        [DllImport(Library)] static extern int BCryptCloseAlgorithmProvider(IntPtr alg, int flags);
        [DllImport(Library)] static extern int BCryptDeriveKeyPBKDF2(IntPtr alg, byte[] password, int count,
            byte[] salt, int saltLength, ulong iterations, [Out] byte[] result, int length, int flags);
        [DllImport(Library, CharSet=CharSet.Unicode)]
        static extern int BCryptSetProperty(IntPtr alg, string name, byte[] value, int length, int flags);
        [DllImport(Library)] static extern int BCryptGenerateSymmetricKey(IntPtr alg, out IntPtr key,
            IntPtr obj, int size, byte[] secret, int length, int flags);
        [DllImport(Library)] static extern int BCryptDestroyKey(IntPtr key);
        [DllImport(Library)] static extern int BCryptEncrypt(IntPtr key, byte[] input, int n,
            ref Authentication info, IntPtr iv, int ivLen, [Out] byte[] output, int capacity, out int size, int flags);
        [DllImport(Library)] static extern int BCryptDecrypt(IntPtr key, byte[] input, int n,
            ref Authentication info, IntPtr iv, int ivLen, [Out] byte[] output, int capacity, out int size, int flags);

        static void Check(int status)
        {
            if (status != 0) throw new CryptographicException("Windows could not complete the cryptographic operation.");
        }
        public static void Clear(byte[] b) { if (b != null) Array.Clear(b, 0, b.Length); }
        public static byte[] Random(int size)
        {
            var result = new byte[size];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(result);
            return result;
        }
        public static byte[] Derive(string password, byte[] salt)
        {
            IntPtr alg;
            Check(BCryptOpenAlgorithmProvider(out alg, "SHA256", null, 8)); // HMAC
            var passwordBytes = new UTF8Encoding(false, true).GetBytes(password);
            try
            {
                var key = new byte[32];
                Check(BCryptDeriveKeyPBKDF2(alg, passwordBytes, passwordBytes.Length, salt,
                    salt.Length, 600000, key, key.Length, 0));
                return key;
            }
            finally { Clear(passwordBytes); BCryptCloseAlgorithmProvider(alg, 0); }
        }
        public static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            int mismatch = 0;
            for (int i=0; i<a.Length; i++) mismatch |= a[i] ^ b[i];
            return mismatch == 0;
        }
        public static byte[] Read(Stream stream, int n)
        {
            var bytes = new byte[n];
            Fill(stream, bytes, n);
            return bytes;
        }
        static void Fill(Stream stream, byte[] buffer, int n)
        {
            for (int pos=0; pos<n; )
            {
                int got = stream.Read(buffer, pos, n-pos);
                if (got == 0) throw new InvalidDataException("Some file data is missing.");
                pos += got;
            }
        }

        public static long StoredSize(long length)
        {
            if (length < 0 || length > (long)Block * uint.MaxValue)
                throw new InvalidDataException("Invalid file size.");
            return length + Math.Max(1L, (length + Block - 1) / Block) * TagLength;
        }

        // GCM nonce = block number || total plaintext length. Even an empty file has a tag.
        // Object IDs are random (128 bits), never reused to write another stream.
        public static byte[] Transform(Stream input, Stream output, byte[] master, Guid id,
            long length, bool encrypt, bool index, bool embedded = false)
        {
            long storedSize = StoredSize(length);
            if (embedded && (encrypt || index)) throw Local.Invalid();
            long end = embedded ? checked(input.Position + storedSize) : 0;
            var context = Encoding.ASCII.GetBytes((index ? "Kunci/index/" : "Kunci/file/") + id.ToString("N"));
            byte[] subkey;
            using (var hmac = new HMACSHA256(master)) subkey = hmac.ComputeHash(context);
            IntPtr alg = IntPtr.Zero, key = IntPtr.Zero;
            byte[] source = new byte[(int)Math.Max(1L, Math.Min(length, Block))];
            byte[] target = new byte[source.Length];
            var nonce = new byte[12];
            var tag = new byte[TagLength];
            var nonceHandle = GCHandle.Alloc(nonce, GCHandleType.Pinned);
            var tagHandle = GCHandle.Alloc(tag, GCHandleType.Pinned);
            try
            {
                Check(BCryptOpenAlgorithmProvider(out alg, "AES", null, 0));
                var mode = Encoding.Unicode.GetBytes("ChainingModeGCM\0");
                Check(BCryptSetProperty(alg, "ChainingMode", mode, mode.Length, 0));
                Check(BCryptGenerateSymmetricKey(alg, out key, IntPtr.Zero, 0, subkey, subkey.Length, 0));
                Array.Copy(BitConverter.GetBytes(length), 0, nonce, 4, 8);
                long remaining = length;
                uint blockNumber = 0;
                using (var hash = SHA256.Create())
                {
                    do
                    {
                        int n = (int)Math.Min(Block, remaining);
                        Fill(input, source, n);
                        if (!encrypt) Fill(input, tag, TagLength);
                        Array.Copy(BitConverter.GetBytes(blockNumber++), nonce, 4);
                        var info = new Authentication {
                            Size = Marshal.SizeOf(typeof(Authentication)), Version = 1,
                            Nonce = nonceHandle.AddrOfPinnedObject(), NonceLength = nonce.Length,
                            Tag = tagHandle.AddrOfPinnedObject(), TagLength = tag.Length
                        };
                        int actual;
                        int status = encrypt
                            ? BCryptEncrypt(key, source, n, ref info, IntPtr.Zero, 0, target, target.Length, out actual, 0)
                            : BCryptDecrypt(key, source, n, ref info, IntPtr.Zero, 0, target, target.Length, out actual, 0);
                        if (status != 0 || actual != n)
                            throw new CryptographicException("The file failed authentication.");
                        hash.TransformBlock(encrypt ? source : target, 0, n, null, 0);
                        output.Write(target, 0, n);
                        if (encrypt) output.Write(tag, 0, tag.Length);
                        remaining -= n;
                    } while (remaining > 0);
                    if (embedded ? input.Position != end : input.ReadByte() != -1)
                        throw new InvalidDataException("The file size changed.");
                    hash.TransformFinalBlock(new byte[0], 0, 0);
                    return hash.Hash;
                }
            }
            finally
            {
                if (key != IntPtr.Zero) BCryptDestroyKey(key);
                if (alg != IntPtr.Zero) BCryptCloseAlgorithmProvider(alg, 0);
                Clear(source); Clear(target); Clear(subkey);
                tagHandle.Free(); nonceHandle.Free();
            }
        }
    }
}
