using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Kunci
{
    internal static class ExplorerMenu
    {
        internal const string Verb = "Kunci.Folder";
        const string Key = @"Software\Classes\Directory\shell\" + Verb;
        const string Label = "Kunci folder ini";
        const string Owner = "Kunci.Desktop.1";
        static string Exe { get { return Assembly.GetEntryAssembly().Location; } }
        static string Command { get { return "\"" + Exe + "\" --folder \"%1\""; } }

        [DllImport("shell32.dll")]
        static extern void SHChangeNotify(uint eventId, uint flags, IntPtr first, IntPtr second);

        internal static bool Enabled
        {
            get
            {
                using (var entry = Registry.CurrentUser.OpenSubKey(Key))
                {
                    if (entry == null || !Owner.Equals(entry.GetValue("KunciOwner"))) return false;
                    using (var command = entry.OpenSubKey("command"))
                        return command != null && String.Equals(Command, command.GetValue("") as string,
                            StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        internal static void SetEnabled(bool enable)
        {
            using (var current = Registry.CurrentUser.OpenSubKey(Key))
            {
                if (current != null && !Owner.Equals(current.GetValue("KunciOwner")))
                    throw new IOException("Nama menu ini sudah digunakan aplikasi lain.");
                if (!enable && current == null) return;
            }
            if (enable)
            {
                using (var entry = Registry.CurrentUser.CreateSubKey(Key))
                {
                    entry.SetValue("KunciOwner", Owner);
                    entry.SetValue("", Label);
                    entry.SetValue("Icon", "\"" + Exe + "\",0");
                    entry.SetValue("MultiSelectModel", "Single");
                    entry.SetValue("NeverDefault", "");
                    using (var command = entry.CreateSubKey("command"))
                        command.SetValue("", Command);
                }
            }
            else
            {
                if (!Enabled) throw new IOException("Menu ini terhubung ke salinan Kunci yang berbeda.");
                Registry.CurrentUser.DeleteSubKey(Key + @"\command", false);
                Registry.CurrentUser.DeleteSubKey(Key, false);
            }
            // SHCNE_ASSOCCHANGED refreshes Explorer without restarting the shell.
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
    }
}
