using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Kunci
{
    class Preview
    {
        static void Submit(App app, string pass, bool create, string expected)
        {
            var w = app.Window;
            ((PasswordBox)w.FindName("Password")).Password = pass;
            if (create)
            {
                ((PasswordBox)w.FindName("Confirmation")).Password = pass;
                ((CheckBox)w.FindName("Consent")).IsChecked = true;
            }
            w.Dispatcher.Invoke(new Action(delegate {
                ((Button)w.FindName("Primary")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }), DispatcherPriority.Normal);
            for (int i=0; i<400; i++)
            {
                Thread.Sleep(40);
                w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate {}));
                if (((FrameworkElement)w.FindName("Busy")).Visibility != Visibility.Visible) break;
            }
            var error = ((TextBlock)w.FindName("Error")).Text;
            if (error.Length > 0 || ((TextBlock)w.FindName("TitleText")).Text != expected)
                throw new Exception("UI: " + expected + " gagal. " + error);
        }
        static void Render(App app, string name)
        {
            var ui = (FrameworkElement)app.Window.Content;
            app.Window.UpdateLayout();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(delegate {}));
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(ui.ActualWidth),(int)Math.Ceiling(ui.ActualHeight),96,96,PixelFormats.Pbgra32);
            var bg = new DrawingVisual();
            using (var dc = bg.RenderOpen()) dc.DrawRectangle(app.Window.Background,null,new Rect(0,0,468,900));
            bmp.Render(bg); bmp.Render(ui);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var file = File.Create(".build\\" + name + ".png")) png.Save(file);
        }
        [STAThread]
        static int Main()
        {
            try
            {
                new Application();
                string explored = null;
                var app = new App(delegate(string opened) { explored = opened; });
                app.Window.ShowActivated = false;
                app.Window.ShowInTaskbar = false;
                app.Window.WindowStartupLocation = WindowStartupLocation.Manual;
                app.Window.Left = -28000; app.Window.Top = -28000;
                app.Window.Show();
                Render(app,"Home");
                var demo = new Vault(Path.GetFullPath(@"Contoh\Berkas pribadi"));
                app.Select(demo, true); Render(app,"Create");
                app.Select(demo, false); Render(app,"Open");
                var temp = Path.GetFullPath(@".build\ui-" + Guid.NewGuid().ToString("N"));
                var path = Path.Combine(temp,"Berkas pribadi");
                Directory.CreateDirectory(path);
                try
                {
                    File.WriteAllText(Path.Combine(path, "uji.txt"), "isi");
                    string pass = Guid.NewGuid().ToString("N");
                    app.Select(new Vault(path),true);
                    Submit(app,pass,true,"Folder terkunci"); Render(app,"Done");
                    app.Select(Vault.FromStore(path + ".kunci"),false);
                    Submit(app,pass,false,"Folder terbuka"); Render(app,"Active");
                    if (File.ReadAllText(Path.Combine(explored,"uji.txt")) != "isi") throw new Exception("Folder salah.");
                    Submit(app,"",false,"Folder terkunci");
                    if (Directory.Exists(explored)) throw new Exception("Folder masih terbuka.");
                    Console.WriteLine("OK   UI: buat, buka, jalur ke Explorer, kunci kembali");
                }
                finally
                {
                    if (Local.Within(temp, Path.GetFullPath(".build")) && Path.GetFileName(temp).StartsWith("ui-"))
                        Directory.Delete(temp,true);
                }
                app.Window.Close();
                Console.WriteLine("Preview OK");
                return 0;
            }
            catch(Exception e) { Console.WriteLine(e); return 1; }
        }
    }
}
