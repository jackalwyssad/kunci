using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Kunci
{
    static class Picker
    {
        [ComImport,Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface FileDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(); void SetFileTypeIndex(); void GetFileTypeIndex(); void Advise(); void Unadvise();
            void SetOptions(uint options); void GetOptions(out uint options);
            void SetDefaultFolder(); void SetFolder(); void GetFolder(); void GetCurrentSelection();
            void SetFileName(); void GetFileName();
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void SetFileNameLabel();
            void GetResult(out ShellItem item);
        }
        [ComImport,Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ShellItem
        {
            void BindToHandler(); void GetParent();
            void GetDisplayName(uint which, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }
        public static string Choose(Window window, bool search)
        {
            Guid id = new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7");
            var dialog = (FileDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(id,true));
            try
            {
                uint options;
                dialog.GetOptions(out options);
                dialog.SetOptions(options | 0x20 | 0x40 | 0x800 | 0x02000000 | 0x10000000);
                dialog.SetTitle(search ? "Pilih lokasi tempat pintasan Kunci disimpan" : "Pilih folder pribadi atau buat folder baru");
                dialog.SetOkButtonLabel(search ? "Cari di sini" : "Pilih folder");
                int result = dialog.Show(new WindowInteropHelper(window).Handle);
                if (result == unchecked((int)0x800704C7)) return null;
                Marshal.ThrowExceptionForHR(result);
                ShellItem item;
                dialog.GetResult(out item);
                try
                {
                    string path;
                    item.GetDisplayName(0x80058000, out path);
                    return path;
                }
                finally { Marshal.ReleaseComObject(item); }
            }
            finally { Marshal.ReleaseComObject(dialog); }
        }
    }
}
