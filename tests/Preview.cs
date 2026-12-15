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
        static void Submit(App app, string pass, bool create, string expected, bool wrongPassword = false)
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
            if ((wrongPassword ? !error.Contains("Incorrect password") : error.Length > 0) ||
                ((TextBlock)w.FindName("TitleText")).Text != expected)
                throw new Exception("UI: " + expected + " failed. " + error);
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
            var testId = Guid.NewGuid().ToString("N");
            try
            {
                new Application();
                string explored = null;
                var registration = new Installation(testId);
                var app = new App(delegate(string opened) { explored = opened; }, registration);
                app.Window.ShowActivated = false;
                app.Window.ShowInTaskbar = false;
                app.Window.WindowStartupLocation = WindowStartupLocation.Manual;
                app.Window.Left = -28000; app.Window.Top = -28000;
                app.Window.Show();
                Render(app,"Home");
                var demo = new Vault(Path.Combine(Path.GetPathRoot(Environment.SystemDirectory), @"Personal\Travel photos"));
                app.Select(demo, true); Render(app,"Create");
                app.Select(demo, false); Render(app,"Open");
                app.Select(demo, true);
                var portable = (CheckBox)app.Window.FindName("PortableLock");
                portable.IsChecked = true;
                portable.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!((TextBlock)app.Window.FindName("Footnote")).Text.Contains("this drive"))
                    throw new Exception("Storage choice did not switch to portable.");
                Render(app,"Portable");
                var hide = (CheckBox)app.Window.FindName("HideLockedFiles");
                if (!hide.IsVisible || hide.IsChecked == true) throw new Exception("Hiding must be optional.");
                hide.IsChecked = true;
                hide.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Render(app,"Hidden");
                var temp = Path.GetFullPath(@".build\ui-" + Guid.NewGuid().ToString("N"));
                Vault.StorageRoot = Path.Combine(temp, "Kunci", "Vaults");
                var path = Path.Combine(temp,"Personal files");
                Directory.CreateDirectory(path);
                try
                {
                    File.WriteAllText(Path.Combine(path, "sample.txt"), "sample");
                    string pass = Guid.NewGuid().ToString("N");
                    app.Select(new Vault(path),true);
                    Submit(app,pass,true,"Folder locked"); Render(app,"Done");
                    if (registration.Pending().Count != 1 || registration.Pending()[0] != path ||
                        Directory.Exists(path + ".kunci")) throw new Exception("Unexpected catalog or storage location.");
                    File.Delete(path + ".lnk");
                    app.Home();
                    app.Find();
                    ((Button)app.Window.FindName("Primary")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (((TextBlock)app.Window.FindName("FolderPath")).Text != path)
                        throw new Exception("Missing shortcut recovery failed.");
                    Submit(app,pass,false,"Folder unlocked"); Render(app,"Active");
                    if (File.ReadAllText(Path.Combine(explored,"sample.txt")) != "sample") throw new Exception("Unexpected folder.");
                    if (!Local.Paths.Equals(path, explored) || Directory.Exists(path + ".kunci") || File.Exists(path + ".lnk") ||
                        Directory.GetDirectories(Vault.StorageRoot).Length != 0 || registration.Pending().Count != 0)
                        throw new Exception("Could not restore the original folder path.");
                    app.Home();
                    if (!File.Exists(Path.Combine(path,"sample.txt"))) throw new Exception("Folder was locked again.");
                    var second = Path.Combine(temp, "Z second");
                    Directory.CreateDirectory(second);
                    var secondPass = Guid.NewGuid().ToString("N");
                    app.Select(new Vault(path), true);
                    Submit(app, pass, true, "Folder locked");
                    app.Select(Vault.ForLock(second, true), true);
                    Submit(app, secondPass, true, "Folder locked");
                    if (!File.Exists(second + ".kunci") || !registration.Pending().Contains(second + ".kunci"))
                        throw new Exception("Portable lock not registered.");
                    app.BeginRemoval();
                    bool blocked = false;
                    try { registration.CheckRemoval(); } catch (IOException) { blocked = true; }
                    if (!blocked || registration.Pending().Count != 2) throw new Exception("Uninstall was not blocked.");
                    Submit(app, secondPass, false, "Unlock before uninstalling", true);
                    if (registration.Pending().Count != 2 || Directory.Exists(path) || Directory.Exists(second))
                        throw new Exception("An incorrect password changed the folder state.");
                    Submit(app, pass, false, "Unlock before uninstalling");
                    if (registration.Pending().Count != 1 || !Directory.Exists(path) || Directory.Exists(second))
                        throw new Exception("Unexpected uninstall state.");
                    Submit(app, secondPass, false, "Uninstall Kunci?");
                    registration.CheckRemoval();
                    if (!Directory.Exists(second)) throw new Exception("Could not restore the second folder.");
                    app.Home();
                    app.Select(Vault.ForLock(second, true), true);
                    Submit(app, secondPass, true, "Folder locked");
                    using (var other = Vault.FromReference(second + ".kunci")) other.Unlock(secondPass);
                    if (registration.Pending(true).Count != 0) throw new Exception("Stale lock after remote unlock.");
                    app.Home();
                    app.Select(Vault.ForLock(second, true), true);
                    hide.IsChecked = true;
                    hide.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Submit(app, secondPass, true, "Folder locked");
                    var hidden = registration.Pending();
                    if (hidden.Count != 1 || !Vault.InHiddenDirectory(hidden[0])) throw new Exception("Missing hidden registration.");
                    app.Home();
                    app.BrowseAt(temp);
                    if (!((TextBlock)app.Window.FindName("FolderName")).Text.StartsWith("Hidden lock "))
                        throw new Exception("Hidden browse did not find the lock.");
                    Submit(app, secondPass, false, "Folder unlocked");
                    if (registration.Pending().Count != 0 || !Local.Paths.Equals(explored, second))
                        throw new Exception("Hidden recovery failed.");
                    app.Home();
                    app.Select(Vault.ForLock(second, true, true), true);
                    Submit(app, secondPass, true, "Folder locked");
                    app.BeginRemoval();
                    Submit(app, "incorrect", false, "Unlock before uninstalling", true);
                    Submit(app, secondPass, false, "Uninstall Kunci?");
                    app.Home();
                    app.Select(Vault.ForLock(second, true, true), true);
                    Submit(app, secondPass, true, "Folder locked");
                    using (var remote = Vault.FromReference(registration.Pending()[0])) remote.Unlock(secondPass);
                    registration.CheckRemoval();
                    Console.WriteLine("OK   UI: hidden selection, discovery, uninstall authentication and remote restore");
                    Console.WriteLine("OK   UI: local and portable lock, two passwords before uninstall, remote unlock");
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
            finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Kunci.Tests\" + testId, false); }
        }
    }
}
