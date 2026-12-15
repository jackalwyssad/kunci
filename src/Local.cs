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
        [DllImport(Kernel, SetLastError=true)]
        static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] query, int size,
            [Out] byte[] output, int capacity, out int returned, IntPtr overlapped);
        [DllImport(Kernel, CharSet=CharSet.Unicode, SetLastError=true)]
        static extern bool GetVolumeInformationW(string root, IntPtr name, uint size, out uint serial,
            out uint component, out uint flags, IntPtr format, uint capacity);

        public static string VolumeId(string path)
        {
            uint serial, component, flags;
            if (!GetVolumeInformationW(Path.GetPathRoot(path), IntPtr.Zero, 0, out serial, out component,
                out flags, IntPtr.Zero, 0)) throw new IOException("Reconnect the drive and try again.");
            return serial.ToString("X8");
        }

        public static bool UsePortable(string path)
        {
            var drive = new DriveInfo(Path.GetPathRoot(path));
            if (drive.DriveType == DriveType.Removable || drive.DriveFormat == "exFAT") return true;
            // USB hard disks can report DRIVE_FIXED. Query StorageDeviceProperty
            // with zero desired access, without opening the disk for reading/writing.
            using (var device = CreateFileW(@"\\.\" + drive.Name.TrimEnd('\\'), 0, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                var descriptor = new byte[4096];
                int returned;
                if (!device.IsInvalid && DeviceIoControl(device, 0x2D1400, new byte[12], 12,
                    descriptor, descriptor.Length, out returned, IntPtr.Zero) && returned >= 32)
                {
                    int bus = BitConverter.ToInt32(descriptor, 28);
                    return descriptor[10] != 0 || bus == 7 || bus == 4 || bus == 12; // USB, IEEE 1394, SD
                }
            }
            return false;
        }

        public static void NewDirectory(string path)
        {
            if (!CreateDirectoryW(path, IntPtr.Zero))
                throw new IOException("Could not create the folder. Check the name and write permissions.");
        }
        public static void Plain(string path)
        {
            if ((File.GetAttributes(path) & Unsupported) != 0)
                throw new IOException("Links, system files and virtual storage are unsupported. Check " + Path.GetFileName(path));
        }
        public static void Parents(string path)
        {
            for (var d = new DirectoryInfo(path); d != null; d = d.Parent)
            {
                if (d.Parent != null && (d.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("The folder path contains a link or a sync location.");
            }
        }
        public static string PathOf(string input, int limit = 195)
        {
            if (String.IsNullOrWhiteSpace(input) || input.Length < 4 || !Char.IsLetter(input[0]) ||
                input.Substring(1,2) != @":\" || input.IndexOf(':', 2) >= 0)
                throw new IOException("Choose a subfolder on a local drive.");
            string p = Path.GetFullPath(input).TrimEnd('\\');
            var drive = new DriveInfo(p.Substring(0,3));
            if ((drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable) ||
                !drive.IsReady || (drive.DriveFormat != "NTFS" && drive.DriveFormat != "exFAT"))
                throw new IOException("Connect a local NTFS or exFAT drive and choose a folder.");
            if (p.Length > limit || p.Length < 4)
                throw new IOException("The path is too long or points to the root of a drive.");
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
            if (!Directory.Exists(path)) throw new IOException("Choose a folder to lock.");
            AllowLocation(path);
        }

        public static void AllowLocation(string path)
        {
            if (path.EndsWith(".kunci", StringComparison.OrdinalIgnoreCase) ||
                Within(AppDomain.CurrentDomain.BaseDirectory, path))
                throw new IOException("Choose a personal folder that does not contain Kunci.");
            var blocked = new [] { "WINDIR","ProgramFiles","ProgramFiles(x86)","ProgramData","LOCALAPPDATA","APPDATA",
                "OneDrive","OneDriveCommercial","OneDriveConsumer", "PUBLIC" };
            foreach (var name in blocked)
                if (Within(path, Environment.GetEnvironmentVariable(name)))
                    throw new IOException("Choose a personal folder outside system, application and OneDrive folders.");
            foreach (Environment.SpecialFolder f in Enum.GetValues(typeof(Environment.SpecialFolder)))
            {
                string special = Environment.GetFolderPath(f);
                if (special.Length > 0 && Within(special, path))
                    throw new IOException("Choose a subfolder inside this Windows folder.");
            }
            for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
                if (dir.Name.EndsWith(".kunci", StringComparison.OrdinalIgnoreCase) || Paths.Equals(dir.Name, Vault.HiddenDirectory))
                    throw new IOException("This folder is already inside an encrypted Kunci folder.");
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
            if (p.Length > 243) throw new IOException("The path is too long. Shorten the folder or subfolder name.");
            if (!Paths.Equals(p, Path.GetFullPath(p)) || !Within(p, root)) throw Invalid();
            return p;
        }
        public static InvalidDataException Invalid()
        {
            return new InvalidDataException("The Kunci data is damaged or in an unknown format.");
        }

        // Additional NTFS streams can contain security metadata. Never drop them silently.
        static void CheckStreams(string path)
        {
            StreamInfo info;
            IntPtr handle = FindFirstStreamW(path, 0, out info, 0);
            if (handle == new IntPtr(-1))
            {
                int error = Marshal.GetLastWin32Error();
                if (error == 38) return; // directory with no streams
                // exFAT does not implement NTFS named streams.
                if ((error == 1 || error == 50 || error == 87) &&
                    new DriveInfo(Path.GetPathRoot(path)).DriveFormat == "exFAT") return;
                throw new IOException("Could not inspect the NTFS data for " + Path.GetFileName(path));
            }
            try
            {
                do
                {
                    if (info.Name != "::$DATA")
                        throw new IOException("Extra NTFS data streams found in " + Path.GetFileName(path) +
                            ". Move this file out of the folder first to preserve its metadata.");
                } while (FindNextStreamW(handle, out info));
                if (Marshal.GetLastWin32Error() != 38) throw new IOException("The NTFS check failed.");
            }
            finally { FindClose(handle); }
        }
        public static void CheckItem(string path, bool folder)
        {
            Plain(path);
            if (!folder && (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                throw new IOException("Kunci cannot lock read-only files. Check " + Path.GetFileName(path));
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
                throw new IOException("Close any apps using this file and check its permissions. Hard links are unsupported.\n" +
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
            if (h.IsInvalid) { h.Dispose(); throw new IOException("Could not create a temporary file."); }
            byte remove = 1;
            if (!SetFileInformationByHandle(h, 4, ref remove, 1))
            {
                h.Dispose();
                throw new IOException("Windows could not protect the temporary copy.");
            }
            return new FileStream(h, FileAccess.Write, 65536, false);
        }
        public static void FinishRestore(FileStream file)
        {
            file.Flush(true);
            byte keep = 0;
            if (!SetFileInformationByHandle(file.SafeFileHandle, 4, ref keep, 1))
                throw new IOException("Windows could not save the unlocked file.");
        }
        public static void RemoveVerified(string path, byte[] digest)
        {
            Parents(Path.GetDirectoryName(path));
            using (var file = Exclusive(path))
            {
                if (!Crypto.Same(Hash(file), digest))
                    throw new IOException("The file changed while being locked. The newer copy is still available.");
                RemoveOnClose(file);
            }
        }
        public static void RemoveOnClose(FileStream file)
        {
            byte remove = 1;
            if (!SetFileInformationByHandle(file.SafeFileHandle, 4, ref remove, 1))
                throw new IOException("Windows prevented Kunci from removing the verified file.");
        }
    }
}
