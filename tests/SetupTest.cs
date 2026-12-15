using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Kunci.Setup
{
    static class SetupTest
    {
        static void Check(bool ok, string test)
        {
            if (!ok) throw new Exception(test);
            Console.WriteLine("OK   " + test);
        }

        static bool Rejected(Action action)
        {
            try { action(); return false; }
            catch (IOException) { return true; }
        }

        static void Preview(bool present)
        {
            var window = new Setup(present).Window;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = window.Top = -28000;
            window.ShowActivated = window.ShowInTaskbar = false;
            window.Show();
            window.UpdateLayout();
            var option = (CheckBox)window.FindName("Modern");
            Check(option.IsChecked == true && option.IsEnabled != present, "Extension choice, installed = " + present);
            var ui = (FrameworkElement)window.Content;
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(ui.ActualWidth), (int)Math.Ceiling(ui.ActualHeight),
                96, 96, PixelFormats.Pbgra32);
            var background = new DrawingVisual();
            using (var dc = background.RenderOpen())
                dc.DrawRectangle(window.Background, null, new Rect(ui.RenderSize));
            bmp.Render(background);
            bmp.Render(ui);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var output = File.Create(present ? @".build\SetupReady.png" : @".build\Setup.png")) png.Save(output);
            window.Close();
        }

        [STAThread]
        static int Main()
        {
            var root = Path.GetFullPath(Path.Combine(".build", "install-" + Guid.NewGuid().ToString("N")));
            try
            {
                var start = Path.Combine(root, "My Start Menu");
                var files = new AppFiles(Path.Combine(root, "My apps & files", "Kunci"), start);
                string link = Path.Combine(start, "Kunci.lnk");
                var packed = Assembly.LoadFile(Path.GetFullPath("KunciSetup.exe"));
                foreach (var name in new[] { "Kunci.exe", "KunciMenu.msix" })
                {
                    using (var input = packed.GetManifestResourceStream(name))
                    using (var copy = new MemoryStream())
                    {
                        input.CopyTo(copy);
                        Check(copy.ToArray().SequenceEqual(File.ReadAllBytes(name)), "Embedded " + name);
                    }
                }
                Check(Rejected(() => files.Deploy(null, delegate { throw new IOException("Simulated failure"); })) &&
                    !File.Exists(link) && !File.Exists(files.Exe), "Failed registration rolls back new files");
                Directory.CreateDirectory(start);
                File.WriteAllText(link, "unrelated");
                Check(Rejected(() => files.Deploy(null, delegate {})) && File.ReadAllText(link) == "unrelated"
                    && !File.Exists(files.Exe), "Unrelated shortcut preserved");
                File.Delete(link);
                File.WriteAllText(files.Exe, "unrelated");
                Check(Rejected(() => files.Deploy(null, delegate {})) && File.ReadAllText(files.Exe) == "unrelated",
                    "Unrelated executable preserved");
                File.Delete(files.Exe);
                string hash = null;
                files.Deploy(null, value => hash = value);
                Check(hash.Length == 64 && File.ReadAllBytes(files.Exe).SequenceEqual(File.ReadAllBytes("Kunci.exe")),
                    "Per-user app installation");
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic shortcut = shell.CreateShortcut(link);
                Check(shortcut.TargetPath == files.Exe && shortcut.Arguments == "", "Start menu shortcut opens Kunci");
                files.Deploy(hash, value => Check(hash == value, "Repeat installation"));
                Check(Directory.GetFiles(start).Length == 1 && Directory.GetFiles(Path.GetDirectoryName(files.Exe)).Length == 1,
                    "No duplicate files");
                File.WriteAllText(files.Exe, "previous build");
                string previous;
                using (var sha = SHA256.Create())
                    previous = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(files.Exe))).Replace("-", "");
                Check(Rejected(() => files.Deploy(previous, delegate { throw new IOException("Simulated failure"); })) &&
                    File.ReadAllText(files.Exe) == "previous build" && File.Exists(link), "Failed update restores previous build");
                files.Deploy(previous, value => Check(hash == value, "Update a known previous build"));
                Check(MenuPackage.Deploy("invalid-user") != 0, "Wrong user cannot deploy package");
                new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Preview(false);
                Preview(true);
                return 0;
            }
            catch (Exception ex) { Console.WriteLine(ex); return 1; }
            finally
            {
                if (Path.GetDirectoryName(root) == Path.GetFullPath(".build") &&
                    Path.GetFileName(root).StartsWith("install-") && Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }
    }
}
