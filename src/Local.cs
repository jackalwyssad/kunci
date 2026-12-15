using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Kunci
{
    static class Local
    {
        public static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
        const FileAttributes Unsupported = FileAttributes.ReparsePoint | FileAttributes.System |
            FileAttributes.Encrypted | FileAttributes.Offline | FileAttributes.SparseFile;
        const string Kernel = "kernel32.dll";

        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct StreamInfo
        {
            public long Length;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=296)] public string Name;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct FileInfoByHandle
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
            public uint Serial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [DllImport(Kernel, CharSet=CharSet.Unicode, SetLastError=true)]
        static extern IntPtr FindFirstStreamW(string path, int level, out StreamInfo result, int flags);
        [DllImport(Kernel, CharSet=CharSet.Unicode, SetLastError=true)]
        static extern bool FindNextStreamW(IntPtr h, out StreamInfo result);
        [DllImport(Kernel)] static extern bool FindClose(IntPtr h);
        [DllImport(Kernel, CharSet=CharSet.Unicode, SetLastError=true)]
        static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr attrs,
            uint disposition, uint flags, IntPtr template);
        [DllImport(Kernel, SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInfoByHandle info);
        [DllImport(Kernel, SetLastError=true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref byte info, int size);
        [DllImport(Kernel, CharSet=CharSet.Unicode, SetLastError=true)]
        static extern bool CreateDirectoryW(string path, IntPtr security);

        public static void NewDirectory(string path)
        {
            if (!CreateDirectoryW(path, IntPtr.Zero))
                throw new IOException("Tidak dapat membuat folder baru. Periksa nama dan izin tulis.");
        }
        public static void Plain(string path)
        {
            if ((File.GetAttributes(path) & Unsupported) != 0)
                throw new IOException("Tautan, berkas sistem, dan penyimpanan virtual tidak didukung. Periksa " + Path.GetFileName(path));
        }
        public static void Parents(string path)
        {
            for (var d = new DirectoryInfo(path); d != null; d = d.Parent)
            {
                if (d.Parent != null && (d.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Folder berada di jalur tautan atau sinkronisasi.");
            }
        }
        public static string PathOf(string input, int limit = 195)
        {
            if (String.IsNullOrWhiteSpace(input) || input.Length < 4 || !Char.IsLetter(input[0]) ||
                input.Substring(1,2) != @":\" || input.IndexOf(':', 2) >= 0)
                throw new IOException("Pilih subfolder di drive lokal.");
            string p = Path.GetFullPath(input).TrimEnd('\\');
            var drive = new DriveInfo(p.Substring(0,3));
            if (drive.DriveType != DriveType.Fixed || drive.DriveFormat != "NTFS")
                throw new IOException("Pilih folder pada drive NTFS lokal.");
            if (p.Length > limit || p.Length < 4)
                throw new IOException("Jalur terlalu panjang atau menunjuk ke akar drive.");
            return p;
        }
        public static bool Within(string child, string path)
        {
            return !String.IsNullOrWhiteSpace(path) &&
                (child.TrimEnd('\\') + "\\").StartsWith(path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public static void AllowSource(string path)
        {
            Parents(path);
            Plain(path);
            if (!Directory.Exists(path) || path.EndsWith(".kunci", StringComparison.OrdinalIgnoreCase) ||
                Within(AppDomain.CurrentDomain.BaseDirectory, path))
                throw new IOException("Pilih folder pribadi yang terpisah dari aplikasi.");
            var blocked = new [] { "WINDIR","ProgramFiles","ProgramFiles(x86)","ProgramData","LOCALAPPDATA","APPDATA",
                "OneDrive","OneDriveCommercial","OneDriveConsumer", "PUBLIC" };
            foreach (var name in blocked)
                if (Within(path, Environment.GetEnvironmentVariable(name)))
                    throw new IOException("Pilih folder pribadi di luar area sistem, aplikasi, atau OneDrive.");
            foreach (Environment.SpecialFolder f in Enum.GetValues(typeof(Environment.SpecialFolder)))
            {
                string special = Environment.GetFolderPath(f);
                if (special.Length > 0 && Within(special, path))
                    throw new IOException("Pilih subfolder, bukan folder utama Windows.");
            }
            for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
                if (dir.Name.EndsWith(".kunci", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Folder sudah berada di dalam penyimpanan Kunci.");
        }

        public static string Child(string root, string relative)
        {
            if (String.IsNullOrEmpty(relative) || Path.IsPathRooted(relative)) throw Invalid();
            foreach (string part in relative.Split('\\'))
            {
                if (part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ") ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw Invalid();
            }
            string p = Path.Combine(root, relative);
            if (p.Length > 243) throw new IOException("Jalur terlalu panjang. Pendekkan nama folder atau subfolder.");
            if (!Paths.Equals(p, Path.GetFullPath(p)) || !Within(p, root)) throw Invalid();
            return p;
        }
        public static InvalidDataException Invalid()
        {
            return new InvalidDataException("Data Kunci rusak atau formatnya tidak dikenal.");
        }

        // Additional NTFS streams can contain security metadata. Never drop them silently.
        static void CheckStreams(string path)
        {
            StreamInfo info;
            IntPtr handle = FindFirstStreamW(path, 0, out info, 0);
            if (handle == new IntPtr(-1))
            {
                if (Marshal.GetLastWin32Error() == 38) return; // directory with no streams
                throw new IOException("Tidak dapat memeriksa data NTFS " + Path.GetFileName(path));
            }
            try
            {
                do
                {
                    if (info.Name != "::$DATA")
                        throw new IOException("Ada aliran data NTFS tambahan pada " + Path.GetFileName(path) +
                            ". Pindahkan berkas ini keluar dulu agar metadatanya tetap utuh.");
                } while (FindNextStreamW(handle, out info));
                if (Marshal.GetLastWin32Error() != 38) throw new IOException("Pemeriksaan NTFS gagal.");
            }
            finally { FindClose(handle); }
        }
        public static void CheckItem(string path, bool folder)
        {
            Plain(path);
            if (!folder && (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                throw new IOException("Berkas hanya-baca tidak dapat dikunci. Periksa " + Path.GetFileName(path));
            CheckStreams(path);
        }
        // No path-based file deletion in the working tree. Re-read through the same
        // exclusive NTFS handle that will receive the delete disposition.
        public static FileStream Exclusive(string path)
        {
            CheckItem(path, false);
            var h = CreateFileW(path, 0x80010000, 0, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
            FileInfoByHandle info;
            if (h.IsInvalid || !GetFileInformationByHandle(h, out info) || info.Links != 1 ||
                ((FileAttributes)info.Attributes & (Unsupported | FileAttributes.Directory)) != 0)
            {
                h.Dispose();
                throw new IOException("Tutup aplikasi yang memakai berkas ini dan periksa izinnya. Tautan keras tidak didukung.\n" +
                    Path.GetFileName(path));
            }
            return new FileStream(h, FileAccess.Read, 65536, false);
        }
        public static byte[] Hash(Stream s)
        {
            using (var hash = SHA256.Create()) return hash.ComputeHash(s);
        }
        // The kernel discards an unfinished plaintext file even if the process dies.
        public static FileStream BeginRestore(string path)
        {
            var h = CreateFileW(path, 0x40010000, 0, IntPtr.Zero, 1, 0x00200000, IntPtr.Zero);
            if (h.IsInvalid) { h.Dispose(); throw new IOException("Gagal membuat berkas sementara."); }
            byte remove = 1;
            if (!SetFileInformationByHandle(h, 4, ref remove, 1))
            {
                h.Dispose();
                throw new IOException("Windows tidak dapat melindungi salinan sementara.");
            }
            return new FileStream(h, FileAccess.Write, 65536, false);
        }
        public static void FinishRestore(FileStream file)
        {
            file.Flush(true);
            byte keep = 0;
            if (!SetFileInformationByHandle(file.SafeFileHandle, 4, ref keep, 1))
                throw new IOException("Windows tidak dapat menyimpan berkas yang dibuka.");
        }
        public static void RemoveVerified(string path, byte[] digest)
        {
            Parents(Path.GetDirectoryName(path));
            using (var file = Exclusive(path))
            {
                if (!Crypto.Same(Hash(file), digest))
                    throw new IOException("Berkas berubah saat dikunci. Salinan baru tetap tersedia.");
                byte remove = 1;
                if (!SetFileInformationByHandle(file.SafeFileHandle, 4, ref remove, 1))
                    throw new IOException("Windows tidak mengizinkan pembersihan salinan terbuka.");
            }
        }
    }
}
