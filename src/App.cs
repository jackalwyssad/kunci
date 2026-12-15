using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Threading;

namespace Kunci
{
    internal sealed class App
    {
        enum Page { Home, Create, Open, Restored, Done, List, Remove }
        Page page;
        bool busy, removing;
        readonly Installation installation;
        internal readonly Window Window;
        Vault vault;
        string[] results;
        readonly PasswordBox password, confirmation;
        readonly CheckBox consent, portable, hide;
        readonly CheckBox explorerIntegration;
        readonly Button primary, secondary;
        readonly ListBox list;
        readonly TextBlock error;
        readonly Action<string> openFolder;
        DateTime lastProgress;
        T Get<T>(string name) where T : class { return (T)Window.FindName(name); }
        void Text(string name, string value) { Get<TextBlock>(name).Text = value; }
        void Visible(string name, bool show)
        {
            Get<FrameworkElement>(name).Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }
        static object Resource(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                return XamlReader.Load(stream);
        }
        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length == 1 && (args[0] == "--install-menu" || args[0] == "--remove-menu"))
            {
                try
                {
                    bool enable = args[0] == "--install-menu";
                    ExplorerMenu.SetEnabled(enable);
                    if (enable)
                    {
                        new Installation().Register();
                        ExplorerMenu.RegisterPortableFiles();
                    }
                }
                catch (Exception) { Environment.ExitCode = 1; }
                return;
            }
            try
            {
                new Application();
                var app = new App();
                if (args.Length == 1 && args[0] == "--uninstall")
                    app.Try(app.BeginRemoval);
                else if (args.Length == 2 && args[0] == "--open")
                    app.Try(delegate { app.Select(Vault.FromReference(args[1]), false); });
                else if (args.Length == 1 && args[0].EndsWith(".kunci", StringComparison.OrdinalIgnoreCase))
                    app.Try(delegate { app.Pick(args[0]); });
                else if (args.Length == 2 && args[0] == "--folder")
                    app.Try(delegate {
                        // Explorer may pass the selected folder as the process working directory.
                        Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
                        string path = Local.PathOf(args[1]);
                        if (!Directory.Exists(path)) throw new IOException("The selected folder is unavailable.");
                        app.Pick(path);
                    });
                Application.Current.Run(app.Window);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Kunci stopped. Check the folder before continuing.\n\n" +
                    ex.GetBaseException().Message, "Kunci", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        internal App(Action<string> openFolder = null, Installation installation = null)
        {
            this.installation = installation ?? new Installation();
            this.openFolder = openFolder ?? Explore;
            Window = (Window)Resource("App.xaml");
            Window.MaxHeight = SystemParameters.WorkArea.Height - 6;
            Get<ContentControl>("Art").Content = Resource("Folder.xaml");
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Kunci.ico"))
                Window.Icon = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            primary = Get<Button>("Primary");
            secondary = Get<Button>("Secondary");
            password = Get<PasswordBox>("Password");
            confirmation = Get<PasswordBox>("Confirmation");
            consent = Get<CheckBox>("Consent");
            portable = Get<CheckBox>("PortableLock");
            hide = Get<CheckBox>("HideLockedFiles");
            portable.Click += StorageChanged;
            hide.Click += StorageChanged;
            explorerIntegration = Get<CheckBox>("ExplorerIntegration");
            explorerIntegration.Click += delegate {
                bool enable = explorerIntegration.IsChecked == true;
                Try(delegate {
                    try { ExplorerMenu.SetEnabled(enable); if (enable) this.installation.Register(); }
                    catch { explorerIntegration.IsChecked = !enable; throw; }
                });
            };
            error = Get<TextBlock>("Error");
            list = Get<ListBox>("Results");
            primary.Click += delegate { Try(Primary); };
            secondary.Click += delegate { Try(Secondary); };
            list.MouseDoubleClick += delegate { if (list.SelectedIndex >= 0) Try(Primary); };
            Get<Button>("Back").Click += delegate { Home(); };
            Get<Button>("Remove").Click += delegate { Try(BeginRemoval); };
            Get<Button>("Help").Click += delegate { Help(); };
            password.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Enter && page == Page.Create) { e.Handled = true; confirmation.Focus(); }
            };
            Window.AllowDrop = true;
            Window.PreviewDragOver += delegate(object sender, DragEventArgs e) {
                e.Effects = !busy && page == Page.Home && e.Data.GetDataPresent(DataFormats.FileDrop)
                    ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            Window.Drop += delegate(object sender, DragEventArgs e) {
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (!busy && page == Page.Home && paths != null && paths.Length == 1) Try(() => Pick(paths[0]));
            };
            Window.Loaded += delegate { if (page == Page.Open || page == Page.Create) password.Focus(); };
            Window.Closing += delegate(object sender, CancelEventArgs e) { if (busy) e.Cancel = true; };
            Window.Closed += delegate {
                Microsoft.Win32.SystemEvents.SessionSwitch -= SessionChanged;
                if (vault != null) vault.Dispose();
            };
            Window.SizeChanged += delegate {
                if (!Window.IsLoaded || Window.WindowState != WindowState.Normal) return;
                var area = SystemParameters.WorkArea;
                if (Window.Left >= area.Left && Window.Left < area.Right && Window.Top >= area.Top && Window.Top < area.Bottom)
                    Window.Top = Math.Max(area.Top, Math.Min(Window.Top, area.Bottom - Window.ActualHeight - 5));
            };
            Microsoft.Win32.SystemEvents.SessionSwitch += SessionChanged;
            Home();
            if (explorerIntegration.IsChecked == true) Try(ExplorerMenu.RefreshLegacyLabel);
        }
        void SessionChanged(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
        {
            if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock)
                Window.Dispatcher.BeginInvoke(new Action(delegate { password.Clear(); confirmation.Clear(); }));
        }
        void Try(Action action)
        {
            if (busy) return;
            try { SetError(null); action(); }
            catch (Exception ex) { SetError(ex.Message); }
        }
        void SetError(string text)
        {
            error.Text = text ?? "";
            Visible("Error", !String.IsNullOrEmpty(text));
        }
        void Show(Page next, string title, string note, string glyph, string action, string second)
        {
            page = next;
            bool auth = page == Page.Open || page == Page.Create;
            bool back = auth || page == Page.List || page == Page.Remove;
            Visible("Remove", page == Page.Home);
            Visible("Brand", !back);
            Visible("Back", back);
            Visible("Hero", !auth && page != Page.List);
            Visible("Location", auth || page == Page.Done || page == Page.Restored);
            Visible("Badge", page == Page.Done);
            Visible("Results", page == Page.List);
            Visible("ExplorerIntegration", page == Page.Home);
            Visible("Credentials", auth);
            Visible("Repeat", page == Page.Create);
            Visible("PortableLock", page == Page.Create);
            Visible("HideLockedFiles", page == Page.Create && vault.Portable);
            Visible("Secondary", second != null);
            password.Clear(); confirmation.Clear(); consent.IsChecked = false;
            SetError(null);
            Text("TitleText", title); Text("Subtitle", note); Text("Glyph", glyph);
            StorageNote();
            Visible("Glyph", glyph != "\uE8B7");
            Visible("FolderIcon", glyph == "\uE8B7");
            ((ScrollViewer)Window.Content).ScrollToTop();
            Text("ActionText", action); secondary.Content = second;
            Text("Label", page == Page.Create ? "New password  ·  at least 12 characters" : "Password");
            if (vault != null)
            {
                bool masked = vault.Hidden && (page == Page.Open || page == Page.Done);
                Text("FolderName", masked ? Vault.LockLabel(vault.Store) : vault.Name);
                var path = masked ? Vault.RestoreParent(vault.Store) : page == Page.Done ? vault.Link : vault.Source;
                Text("FolderPath", path);
                Get<FrameworkElement>("Location").ToolTip = path;
            }
            if (auth) password.Focus();
            else primary.Focus();
        }
        internal void Home()
        {
            if (vault != null) vault.Dispose();
            vault = null;
            removing = false;
            results = null; list.ItemsSource = null;
            Show(Page.Home, "Lock a folder", "Select a folder or drag it here. You’ll choose a password to protect the files inside.",
                "\uE8B7", "Select folder", "Find locked folder");
            Try(delegate { explorerIntegration.IsChecked = ExplorerMenu.Enabled; });
        }
        void StorageChanged(object sender, RoutedEventArgs e)
        {
            if (page != Page.Create || busy) return;
            Try(delegate {
                try
                {
                    bool onDrive = portable.IsChecked == true;
                    var next = Vault.ForLock(vault.Source, onDrive, onDrive && hide.IsChecked == true);
                    vault.Dispose();
                    vault = next;
                }
                finally
                {
                    Text("Subtitle", ConfigureStorage());
                    Visible("HideLockedFiles", vault.Portable);
                    consent.IsChecked = false;
                }
            });
        }
        void StorageNote()
        {
            Text("Footnote", vault != null && vault.Portable
                ? "AES-256 encryption  ·  Stored on this drive"
                : "AES-256 encryption  ·  Stored on this PC");
        }
        string ConfigureStorage()
        {
            var item = vault;
            if (item.Hidden) item.Track = path => installation.TrackHidden(path, item.Name);
            else if (vault.Portable) vault.Track = installation.TrackPortable;
            else vault.Track = installation.Track;
            portable.IsChecked = vault.Portable;
            hide.IsChecked = vault.Hidden;
            StorageNote();
            if (vault.Hidden) return "Kunci will hide the encrypted file under a random name. Use Find locked folder to open it. Apps can still show hidden items.";
            return vault.Portable
                ? "A single encrypted .kunci file will stay on this drive. Open it with Kunci on another PC using the same password."
                : "Kunci will store the encrypted files in your local app data and leave a padlock shortcut here.";
        }
        internal void Select(Vault selected, bool create)
        {
            vault = selected;
            if (create)
            {
                portable.IsEnabled = !Local.UsePortable(vault.Source);
                Show(Page.Create, "Create a password", ConfigureStorage(),
                    "\uE72E", "Lock folder", null);
            }
            else
            {
                string note = "Your folder will return to its original location and stay unlocked until you lock it again.";
                if (vault.Portable) note = "The folder will replace the .kunci file on this drive and stay unlocked. Keep the drive connected until restoration finishes.";
                if (vault.Hidden) note = "Enter the password to restore the original folder here. It will stay unlocked until you lock it again.";
                if (vault.IsOpen) note = "Close the session in the older version of Kunci, then enter your password to restore the folder.";
                else if (vault.Incomplete) note = "The last operation was interrupted. Some files may be readable. Enter your password to restore the folder.";
                if (removing)
                    note = "Enter this folder’s password to restore it to its original location before uninstalling Kunci.";
                Show(Page.Open, removing ? "Unlock before uninstalling" : "Unlock folder", note, "\uE785", "Unlock folder", null);
            }
        }
        internal void BeginRemoval()
        {
            Home();
            var pending = installation.Pending(true);
            if (pending.Count > 0)
            {
                var selected = Vault.FromReference(pending[0]);
                removing = true;
                Select(selected, false);
                Text("Label", "Password  ·  " + pending.Count + (pending.Count == 1 ? " folder left" : " folders left"));
                return;
            }
            installation.CheckRemoval();
            Show(Page.Remove, "Uninstall Kunci?", "All registered folders are unlocked. Check that you’ve also unlocked any older folders. Uninstalling will delete Kunci.exe and disable the right-click menu.",
                "\uE74D", "Uninstall", "Cancel");
        }
        void Pick(string path)
        {
            if (path == null) return;
            if (File.Exists(path) && Local.Paths.Equals(Path.GetFileName(path),Vault.Header) &&
                Path.GetDirectoryName(path).EndsWith(".kunci", StringComparison.OrdinalIgnoreCase))
                path = Path.GetDirectoryName(path);
            if (path.EndsWith(".kunci", StringComparison.OrdinalIgnoreCase))
                Select(Vault.FromStore(path), false);
            else
            {
                string source = Local.PathOf(path);
                Local.AllowSource(source);
                Select(Vault.ForLock(source, Local.UsePortable(source)), true);
            }
        }
        internal void Find()
        {
            results = installation.Pending().ToArray();
            if (results.Length == 0) { Browse(); return; }
            ShowResults();
        }
        void Browse()
        {
            var folder = Picker.Choose(Window, true);
            if (folder == null) return;
            if (folder.EndsWith(".kunci", StringComparison.OrdinalIgnoreCase)) { Pick(folder); return; }
            BrowseAt(folder);
        }
        internal void BrowseAt(string folder)
        {
            results = Vault.FindAt(folder).ToArray();
            if (results.Length == 0) throw new IOException("Choose the original parent folder or drive containing your portable lock or backup.");
            if (results.Length == 1) { Pick(results[0]); return; }
            ShowResults();
        }
        void ShowResults()
        {
            list.ItemsSource = results.Select(x => Vault.InHiddenDirectory(x)
                ? Vault.LockLabel(x) + "  ·  " + Vault.RestoreParent(x)
                : x.EndsWith(".kunci", StringComparison.OrdinalIgnoreCase) ? x.Substring(0, x.Length - 6) : x).ToArray();
            list.SelectedIndex = 0;
            Show(Page.List, "Choose a locked folder", "For a hidden lock, browse to the folder or drive where you locked it.",
                "\uE72E", "Continue", "Browse another location");
        }
        void Primary()
        {
            switch (page)
            {
                case Page.Home: Pick(Picker.Choose(Window,false)); return;
                case Page.List:
                    if (list.SelectedIndex >= 0) Select(Vault.FromReference(results[list.SelectedIndex]), false);
                    return;
                case Page.Done: if (vault.Hidden) Select(Vault.FromStore(vault.Store), false); else Reveal(); return;
                case Page.Restored: openFolder(vault.Source); return;
                case Page.Remove:
                    if (MessageBox.Show(Window, "Remove " + Assembly.GetEntryAssembly().Location + " from this computer?",
                        "Uninstall Kunci", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                    {
                        installation.Remove();
                        Window.Close();
                    }
                    return;
                case Page.Create:
                    if (password.Password.Length < 12 || String.IsNullOrWhiteSpace(password.Password))
                        throw new IOException("Use at least 12 characters for your password.");
                    if (password.Password != confirmation.Password) throw new IOException("The passwords don’t match.");
                    if (consent.IsChecked != true) throw new IOException("Back up your files, then check the box to confirm.");
                    break;
                case Page.Open:
                    if (password.Password.Length == 0) throw new IOException("Enter your password.");
                    break;
            }
            Run();
        }
        void Secondary()
        {
            switch (page)
            {
                case Page.Home: Find(); break;
                case Page.List: Browse(); break;
                case Page.Restored: case Page.Remove:
                case Page.Done: Home(); break;
            }
        }
        void Explore(string path)
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                "\"" + path + "\"") { UseShellExecute = false });
        }
        void Reveal()
        {
            vault.EnsureLink();
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                "/select,\"" + vault.Link + "\"") { UseShellExecute = false });
        }
        void Busy(bool state)
        {
            busy = state;
            Visible("Busy",state); Visible("Actions",!state);
            Visible("Credentials",!state && (page == Page.Create || page == Page.Open));
            Get<Button>("Back").IsEnabled = !state;
            Get<Button>("Help").IsEnabled = !state;
        }
        void Report(string value)
        {
            if ((DateTime.UtcNow - lastProgress).TotalMilliseconds < 125) return;
            lastProgress = DateTime.UtcNow;
            Window.Dispatcher.BeginInvoke(new Action(delegate { Text("Detail",value); }));
        }
        async void Run()
        {
            if (busy) return;
            Page operation = page;
            var job = vault;
            string pass = password.Password;
            password.Clear(); confirmation.Clear();
            SetError(null);
            Busy(true);
            Text("Detail","Preparing folder…");
            job.Progress = Report;
            int count = 0;
            string warning = null;
            try
            {
                await Task.Run(delegate {
                    using (var mutex = new Mutex(false, @"Local\Kunci.Desktop.VaultOperation"))
                    {
                        bool acquired;
                        try { acquired = mutex.WaitOne(0); }
                        catch (AbandonedMutexException) { acquired = true; }
                        if (!acquired) throw new IOException("Wait for the other Kunci operation to finish.");
                        try
                        {
                            if (operation == Page.Create) job.Create(pass);
                            else
                            {
                                job.Unlock(pass);
                                warning = job.CleanupWarning;
                                if (job.Portable) installation.ForgetPortable(job.Reference, job.Hidden ? job.Name : null);
                                else installation.Forget(job.Reference);
                            }
                            count = job.Count;
                        }
                        finally { mutex.ReleaseMutex(); }
                    }
                });
            }
            catch (Exception ex)
            {
                if (job.Restored)
                    warning = "The folder has been restored. " + ex.Message;
                else
                {
                    string message = ex.Message;
                    if (operation == Page.Create && Directory.Exists(job.Source))
                    {
                        Home();
                        message += "\nThe original folder is still in place.";
                        if (Directory.Exists(job.Store) || File.Exists(job.Store)) message += " Check " + job.Store;
                    }
                    else if (job.Saved) Select(job, false);
                    else Home();
                    SetError(message);
                    return;
                }
            }
            finally
            {
                pass = null;
                job.Dispose();
                Busy(false);
            }
            if (operation == Page.Open)
            {
                if (removing && warning == null) { Try(BeginRemoval); return; }
                removing = false;
                Show(Page.Restored, "Folder unlocked", job.Portable
                    ? "The folder is now readable on this drive. Lock it again before sharing or disconnecting the drive."
                    : "Your folder is back in its original location. To lock it again, right-click it and choose Lock with Kunci.",
                    "\uE8B7", "Open in File Explorer", "Back to home");
                Try(delegate { openFolder(job.Source); });
                if (warning != null) SetError(warning);
                return;
            }
            Text("Status", count + (count == 1 ? " file encrypted" : " files encrypted"));
            Show(Page.Done, "Folder locked", job.Hidden
                ? "Save this ID. On any PC, choose Find locked folder and browse to the location below. Keep the hidden .Kunci-Locks folder intact."
                : job.Portable
                ? "The .kunci file contains your encrypted folder. Safely eject the drive and open the file with Kunci on another PC."
                : "Double-click the padlock shortcut and enter your password to restore the folder.",
                "\uE8B7", job.Hidden ? "Go to unlock" : job.Portable ? "Show encrypted file" : "Show shortcut", "Back to home");
        }
        void Help()
        {
            string backup = vault != null && vault.Saved && vault.BackupId != null
                ? "\n\nBackup ID for this folder\n" + vault.BackupId : "";
            MessageBox.Show(Window,
                "1. Back up your files. Select a folder on an NTFS or exFAT drive or drag it into Kunci.\n\n" +
                "2. Double-click the padlock shortcut and enter your password. The folder returns to its original location and stays unlocked until you lock it again.\n\n" +
                "3. Portable lock keeps all data in one .kunci file. Open it with Kunci and your password on another PC. Keep the drive connected during each operation. Other locks use local app data on this PC.\n\n" +
                "4. With Hide locked files, use Find locked folder and browse to the original parent folder. The ID identifies your file inside .Kunci-Locks. Anyone who can show hidden items may see or delete it.\n\n" +
                "5. Choose Uninstall Kunci to unlock each registered folder with its password before removing the app. Unlock any unregistered folders from older versions manually.\n\n" +
                "Lost passwords can’t be recovered. Deleting Kunci.exe directly skips the uninstall checks." + backup,
                "Kunci help", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
