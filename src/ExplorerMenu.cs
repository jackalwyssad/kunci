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
        const string Label = "Lock with Kunci";
        const string Owner = "Kunci.Desktop.1";
        static string Exe { get { return Assembly.GetEntryAssembly().Location; } }
        static string Command { get { return "\"" + Exe + "\" --folder \"%1\""; } }

        [DllImport("shell32.dll")]
        static extern void SHChangeNotify(uint eventId, uint flags, IntPtr first, IntPtr second);

        internal static void RegisterPortableFiles()
        {
            const string progId = "Kunci.Portable.1";
            const string key = @"Software\Classes\" + progId;
            using (var existing = Registry.CurrentUser.OpenSubKey(key))
                if (existing != null && !Owner.Equals(existing.GetValue("KunciOwner"))) return;
            using (var entry = Registry.CurrentUser.CreateSubKey(key))
            {
                entry.SetValue("KunciOwner", Owner);
                entry.SetValue("", "Kunci encrypted folder");
                using (var icon = entry.CreateSubKey("DefaultIcon"))
                    icon.SetValue("", "\"" + Exe + "\",0");
                using (var command = entry.CreateSubKey(@"shell\open\command"))
                    command.SetValue("", "\"" + Exe + "\" --open \"%1\"");
            }
            // Respect an existing handler and Windows' per-user default app choice.
            using (var current = Registry.ClassesRoot.OpenSubKey(".kunci"))
                if (current != null && !String.IsNullOrEmpty(current.GetValue("") as string)) return;
            using (var extension = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.kunci"))
                extension.SetValue("", progId);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        static bool IsRegistered(RegistryKey entry)
        {
            if (entry == null || !Owner.Equals(entry.GetValue("KunciOwner"))) return false;
            using (var command = entry.OpenSubKey("command"))
                return command != null && String.Equals(Command, command.GetValue("") as string,
                    StringComparison.OrdinalIgnoreCase);
        }

        internal static bool Enabled
        {
            get
            {
                using (var entry = Registry.CurrentUser.OpenSubKey(Key))
                    return IsRegistered(entry);
            }
        }

        // Upgrade the old classic menu caption only for this registered copy.
        internal static void RefreshLegacyLabel()
        {
            using (var entry = Registry.CurrentUser.OpenSubKey(Key, true))
            {
                if (!IsRegistered(entry) || !Equals(entry.GetValue(""), "Kunci folder ini")) return;
                entry.SetValue("", Label);
            }
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        internal static void SetEnabled(bool enable)
        {
            using (var current = Registry.CurrentUser.OpenSubKey(Key))
            {
                if (current != null && !Owner.Equals(current.GetValue("KunciOwner")))
                    throw new IOException("Another application already uses this menu command.");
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
                if (!Enabled) throw new IOException("This menu command points to a different copy of Kunci.");
                Registry.CurrentUser.DeleteSubKey(Key + @"\command", false);
                Registry.CurrentUser.DeleteSubKey(Key, false);
            }
            // SHCNE_ASSOCCHANGED refreshes Explorer without restarting the shell.
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
    }
}
