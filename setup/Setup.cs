using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

[assembly: AssemblyTitle("Kunci Setup")]
[assembly: AssemblyProduct("Kunci")]
[assembly: AssemblyVersion("0.6.0.0")]

namespace Kunci.Setup
{
    sealed class Setup
    {
        internal readonly Window Window;
        readonly Button install, cancel;
        readonly CheckBox modern;
        readonly bool ready;
        bool busy;

        static object Resource(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                return XamlReader.Load(stream);
        }

        internal Setup(bool present)
        {
            ready = present;
            Window = (Window)Resource("Setup.xaml");
            Window.MaxHeight = SystemParameters.WorkArea.Height - 6;
            ((ContentControl)Window.FindName("Art")).Content = Resource("Folder.xaml");
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Kunci.ico"))
                Window.Icon = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            install = (Button)Window.FindName("Install");
            cancel = (Button)Window.FindName("Cancel");
            modern = (CheckBox)Window.FindName("Modern");
            if (ready)
            {
                modern.IsEnabled = false;
                ((TextBlock)Window.FindName("Note")).Text = "The Explorer extension is already installed.";
            }
            install.Click += delegate { Install(); };
            cancel.Click += delegate { if (!busy) Window.Close(); };
            Window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) { e.Cancel = busy; };
        }

        void SetBusy(bool value)
        {
            busy = value;
            install.IsEnabled = cancel.IsEnabled = !value;
            modern.IsEnabled = !value && !ready;
            install.Content = value ? "Installing…" : "Install and open";
            ((ProgressBar)Window.FindName("Busy")).Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }

        async void Install()
        {
            if (busy) return;
            var error = (TextBlock)Window.FindName("Error");
            error.Visibility = Visibility.Collapsed;
            SetBusy(true);
            try
            {
                var files = AppFiles.ForUser();
                await Task.Run((Action)files.Install);
                bool skipped = false;
                if (modern.IsChecked == true && !ready)
                {
                    install.Content = "Setting up File Explorer…";
                    try
                    {
                        skipped = !await Task.Run((Func<bool>)MenuPackage.RequestInstall);
                        if (!skipped)
                        {
                            using (var key = Registry.CurrentUser.OpenSubKey(AppFiles.Uninstall, true))
                                key.SetValue("SetupPackage", MenuPackage.FullName);
                        }
                    }
                    catch (Exception) { skipped = true; }
                }
                // The desktop app always launches under the original account.
                Process.Start(new ProcessStartInfo(files.Exe)
                {
                    UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(files.Exe)
                });
                if (skipped)
                    MessageBox.Show(Window, "Kunci is installed. The optional Windows 11 extension was not installed. " +
                        "Right-click a folder and choose Show more options → Lock with Kunci. " +
                        "You can run setup again to retry.", "Kunci Setup", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                error.Text = ex.GetBaseException().Message;
                error.Visibility = Visibility.Visible;
                return;
            }
            finally { SetBusy(false); }
            Window.Close();
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == MenuPackage.Switch)
            {
                try { return Task.Run(() => MenuPackage.Deploy(args[1])).GetAwaiter().GetResult(); }
                catch (Exception) { return 2; }
            }
            if (args.Length != 0) return 1;
            try
            {
                bool first;
                using (var mutex = new Mutex(true, @"Local\Kunci.Desktop.Setup", out first))
                {
                    if (!first) throw new IOException("Kunci Setup is already open.");
                    var app = new Application();
                    bool present;
                    try { present = MenuPackage.Ready(); }
                    catch (Exception) { present = false; }
                    return app.Run(new Setup(present).Window);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.GetBaseException().Message, "Kunci Setup", MessageBoxButton.OK, MessageBoxImage.Warning);
                return 1;
            }
        }
    }
}
