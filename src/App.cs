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
        readonly CheckBox consent;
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
                    if (enable) new Installation().Register();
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
                    app.Try(delegate { app.Select(Vault.FromStore(args[1]), false); });
                else if (args.Length == 2 && args[0] == "--folder")
                    app.Try(delegate {
                        // Explorer may pass the selected folder as the process working directory.
                        Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
                        string path = Local.PathOf(args[1]);
                        if (!Directory.Exists(path)) throw new IOException("Folder yang dipilih tidak tersedia.");
                        app.Pick(path);
                    });
                Application.Current.Run(app.Window);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Kunci berhenti. Periksa folder sebelum melanjutkan.\n\n" +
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
            Visible("Secondary", second != null);
            password.Clear(); confirmation.Clear(); consent.IsChecked = false;
            SetError(null);
            Text("TitleText", title); Text("Subtitle", note); Text("Glyph", glyph);
            Visible("Glyph", glyph != "\uE8B7");
            Visible("FolderIcon", glyph == "\uE8B7");
            ((ScrollViewer)Window.Content).ScrollToTop();
            Text("ActionText", action); secondary.Content = second;
            Text("Label", page == Page.Create ? "Kata sandi baru  ·  minimal 12 karakter" : "Kata sandi");
            if (vault != null)
            {
                Text("FolderName", vault.Name);
                var path = page == Page.Create ? vault.Source : page == Page.Restored ? vault.Source : vault.Link;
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
            Show(Page.Home, "Kunci folder pribadi", "Pilih atau seret satu folder ke sini untuk melindungi isinya dengan kata sandi.",
                "\uE8B7", "Pilih folder", "Cari folder terkunci");
            Try(delegate { explorerIntegration.IsChecked = ExplorerMenu.Enabled; });
        }
        internal void Select(Vault selected, bool create)
        {
            vault = selected;
            if (create) vault.Track = installation.Track;
            if (create)
                Show(Page.Create, "Buat kata sandi", "Folder akan diganti dengan pintasan bergembok. Klik dua kali untuk membukanya.",
                    "\uE72E", "Kunci folder", null);
            else
            {
                string note = "Folder akan kembali ke lokasi semula dan tetap terbuka sampai Anda menguncinya lagi.";
                if (vault.IsOpen) note = "Sesi versi lama terdeteksi. Tutup sesi itu dahulu, lalu buka dengan sandi untuk memulihkan folder.";
                else if (vault.Incomplete) note = "Proses sebelumnya terputus. Sebagian isi bisa terbaca. Masukkan sandi untuk memulihkan folder.";
                if (removing)
                    note = "Masukkan sandi folder ini untuk mengembalikannya ke lokasi semula sebelum menghapus Kunci.";
                Show(Page.Open, removing ? "Buka sebelum menghapus" : "Buka folder", note, "\uE785", "Buka folder", null);
                if (!File.Exists(vault.Link)) Text("FolderPath", vault.Store);
            }
        }
        internal void BeginRemoval()
        {
            Home();
            var pending = installation.Pending();
            if (pending.Count > 0)
            {
                string store = pending[0];
                if (!Directory.Exists(store))
                    throw new IOException("Sambungkan drive atau kembalikan penyimpanan ke " + store + " untuk melanjutkan.");
                var selected = Vault.FromStore(store);
                removing = true;
                Select(selected, false);
                Text("Label", "Kata sandi  ·  " + pending.Count + " folder tersisa");
                return;
            }
            installation.CheckRemoval();
            Show(Page.Remove, "Hapus Kunci?", "Semua folder tercatat sudah terbuka. Pastikan folder versi lama juga sudah dibuka. Kunci.exe akan dihapus dan menu dinonaktifkan.",
                "\uE74D", "Hapus aplikasi", "Batal");
        }
        void Pick(string path)
        {
            if (path == null) return;
            if (File.Exists(path) && Local.Paths.Equals(Path.GetFileName(path),Vault.Header))
                path = Path.GetDirectoryName(path);
            if (path.EndsWith(".kunci", StringComparison.OrdinalIgnoreCase))
                Select(Vault.FromStore(path), false);
            else
            {
                var v = new Vault(path);
                Local.AllowSource(v.Source);
                Select(v, true);
            }
        }
        void Find()
        {
            var folder = Picker.Choose(Window, true);
            if (folder == null) return;
            if (folder.EndsWith(".kunci", StringComparison.OrdinalIgnoreCase)) { Pick(folder); return; }
            results = Directory.GetDirectories(folder, "*.kunci")
                .Where(x => x.EndsWith(".kunci",StringComparison.OrdinalIgnoreCase) &&
                    (File.GetAttributes(x) & FileAttributes.ReparsePoint) == 0 &&
                    File.Exists(Path.Combine(x, Vault.Header))).OrderBy(x => x).ToArray();
            if (results.Length == 0) throw new IOException("Tidak ada data Kunci di lokasi ini. Pilih folder tempat pintasan dibuat.");
            if (results.Length == 1) { Pick(results[0]); return; }
            list.ItemsSource = results.Select(Path.GetFileNameWithoutExtension).ToArray();
            list.SelectedIndex = 0;
            Show(Page.List, "Pilih folder terkunci", "Pilih nama folder untuk memasukkan kata sandi.",
                "\uE72E", "Lanjutkan", "Cari di lokasi lain");
        }
        void Primary()
        {
            switch (page)
            {
                case Page.Home: Pick(Picker.Choose(Window,false)); return;
                case Page.List: if (list.SelectedIndex >= 0) Pick(results[list.SelectedIndex]); return;
                case Page.Done: Reveal(); return;
                case Page.Restored: openFolder(vault.Source); return;
                case Page.Remove:
                    if (MessageBox.Show(Window, "Hapus " + Assembly.GetEntryAssembly().Location + " dari komputer ini?",
                        "Hapus Kunci", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                    {
                        installation.Remove();
                        Window.Close();
                    }
                    return;
                case Page.Create:
                    if (password.Password.Length < 12 || String.IsNullOrWhiteSpace(password.Password))
                        throw new IOException("Gunakan minimal 12 karakter untuk kata sandi.");
                    if (password.Password != confirmation.Password) throw new IOException("Kedua kata sandi belum sama.");
                    if (consent.IsChecked != true) throw new IOException("Baca dan centang persetujuan setelah membuat cadangan.");
                    break;
                case Page.Open:
                    if (password.Password.Length == 0) throw new IOException("Masukkan kata sandi.");
                    break;
            }
            Run();
        }
        void Secondary()
        {
            switch (page)
            {
                case Page.Home: case Page.List: Find(); break;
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
            Text("Detail","Menyiapkan folder…");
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
                        if (!acquired) throw new IOException("Tunggu proses Kunci lainnya selesai.");
                        try
                        {
                            if (operation == Page.Create) job.Create(pass);
                            else
                            {
                                job.Unlock(pass);
                                warning = job.CleanupWarning;
                                installation.Forget(job.Store);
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
                    warning = "Folder sudah dipulihkan. " + ex.Message;
                else
                {
                    string message = ex.Message;
                    if (operation == Page.Create && Directory.Exists(job.Source))
                    {
                        Home();
                        message += "\nFolder asli masih ada.";
                        if (Directory.Exists(job.Store)) message += " Periksa " + job.Store;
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
                Show(Page.Restored, "Folder terbuka", "Folder kembali ke lokasi semula. Gunakan menu klik kanan untuk menguncinya lagi.",
                    "\uE8B7", "Buka di File Explorer", "Kembali ke beranda");
                Try(delegate { openFolder(job.Source); });
                if (warning != null) SetError(warning);
                return;
            }
            Text("Status", count + " berkas terenkripsi");
            Show(Page.Done, "Folder terkunci", "Klik dua kali pintasan bergembok dan masukkan sandi untuk mengembalikan folder.",
                "\uE8B7", "Tampilkan pintasan", "Kembali ke beranda");
        }
        void Help()
        {
            MessageBox.Show(Window,
                "1. Cadangkan data. Klik kanan satu folder di drive NTFS lokal, lalu pilih Kunci folder ini.\n\n" +
                "2. Buka pintasan bergembok dengan kata sandi. Folder kembali ke lokasi asal dan tetap terbuka sampai Anda menguncinya lagi.\n\n" +
                "3. Saat terkunci, data ada di folder tersembunyi Nama.kunci. Jangan hapus isinya. Jika pintasan hilang, gunakan Cari folder terkunci.\n\n" +
                "4. Pilih Hapus Kunci untuk membuka setiap folder yang tercatat dengan sandinya sebelum menghapus aplikasi. Buka folder versi lama yang belum tercatat secara manual.\n\n" +
                "Sandi yang hilang tidak bisa dipulihkan. Menghapus berkas EXE secara langsung melewati proses ini.",
                "Panduan Kunci", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
