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
using Microsoft.Win32;

namespace Kunci
{
    internal sealed class App
    {
        enum Page { Home, Create, Open, Active, Done, List }
        Page page;
        bool busy, closing, closeFailed, lockRequested;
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
                try { ExplorerMenu.SetEnabled(args[0] == "--install-menu"); }
                catch (Exception) { Environment.ExitCode = 1; }
                return;
            }
            try
            {
                new Application();
                var app = new App();
                if (args.Length == 2 && args[0] == "--open")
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
                MessageBox.Show("Kunci berhenti. Jika tadi folder terbuka, jalankan pintasan dan kunci kembali.\n\n" +
                    ex.GetBaseException().Message, "Kunci", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        internal App(Action<string> openFolder = null)
        {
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
                    try { ExplorerMenu.SetEnabled(enable); }
                    catch { explorerIntegration.IsChecked = !enable; throw; }
                });
            };
            error = Get<TextBlock>("Error");
            list = Get<ListBox>("Results");
            primary.Click += delegate { Try(Primary); };
            secondary.Click += delegate { Try(Secondary); };
            list.MouseDoubleClick += delegate { if (list.SelectedIndex >= 0) Try(Primary); };
            Get<Button>("Back").Click += delegate { Home(); };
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
            Window.Closing += OnClosing;
            Window.Closed += delegate {
                SystemEvents.SessionSwitch -= SessionChanged;
                if (vault != null) vault.Dispose();
            };
            Window.SizeChanged += delegate {
                if (!Window.IsLoaded || Window.WindowState != WindowState.Normal) return;
                var area = SystemParameters.WorkArea;
                if (Window.Left >= area.Left && Window.Left < area.Right && Window.Top >= area.Top && Window.Top < area.Bottom)
                    Window.Top = Math.Max(area.Top, Math.Min(Window.Top, area.Bottom - Window.ActualHeight - 5));
            };
            SystemEvents.SessionSwitch += SessionChanged;
            Home();
        }
        void SessionChanged(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock)
                Window.Dispatcher.BeginInvoke(new Action(delegate {
                    if (busy) { if (page == Page.Open) lockRequested = true; return; }
                    if (page == Page.Active) Run();
                    else { password.Clear(); confirmation.Clear(); }
                }));
        }
        void OnClosing(object sender, CancelEventArgs e)
        {
            if (busy) { e.Cancel = true; return; }
            if (page != Page.Active) return;
            if (closeFailed && MessageBox.Show(Window,
                "Folder masih terbuka dan isinya tetap bisa dibaca. Keluar tanpa mengunci?\n\nPilih Tidak untuk mencoba mengunci kembali.",
                "Penguncian gagal", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
                return;
            e.Cancel = true;
            closing = true;
            Run();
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
            bool back = auth || page == Page.List;
            Visible("Brand", !back);
            Visible("Back", back);
            Visible("Hero", !auth && page != Page.List);
            Visible("Location", auth || page == Page.Done || page == Page.Active);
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
                var path = page == Page.Create ? vault.Source : page == Page.Active ? vault.OpenFolder : vault.Link;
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
            results = null; list.ItemsSource = null;
            Show(Page.Home, "Kunci folder pribadi", "Pilih atau seret satu folder ke sini untuk melindungi isinya dengan kata sandi.",
                "\uE8B7", "Pilih folder", "Cari folder terkunci");
            Try(delegate { explorerIntegration.IsChecked = ExplorerMenu.Enabled; });
        }
        internal void Select(Vault selected, bool create)
        {
            vault = selected;
            if (create)
                Show(Page.Create, "Buat kata sandi", "Folder akan diganti dengan pintasan bergembok. Klik dua kali untuk membukanya.",
                    "\uE72E", "Kunci folder", null);
            else
            {
                string note = "Masukkan kata sandi untuk membuka folder di File Explorer.";
                if (vault.IsOpen) note = "Sesi sebelumnya belum terkunci. Isi masih bisa dibaca. Masukkan sandi untuk melanjutkan.";
                else if (vault.Incomplete) note = "Proses sebelumnya terputus. Sebagian isi bisa terbaca. Masukkan sandi untuk memulihkan folder.";
                Show(Page.Open, "Buka folder", note, "\uE785", "Buka folder", null);
                if (!File.Exists(vault.Link)) Text("FolderPath", vault.Store);
            }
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
                case Page.Active: openFolder(vault.OpenFolder); break;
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
            lockRequested = false;
            var job = vault;
            string pass = password.Password;
            password.Clear(); confirmation.Clear();
            SetError(null); Busy(true); Text("Detail","Menyiapkan folder…");
            job.Progress = Report;
            try
            {
                await Task.Run(delegate {
                    if (operation == Page.Create) job.Create(pass);
                    else if (operation == Page.Open) job.Unlock(pass);
                    else job.Relock();
                });
            }
            catch (Exception ex)
            {
                closeFailed = closing;
                closing = false;
                Busy(false);
                string message = ex.Message;
                if (operation == Page.Active && job.IsOpen)
                    message = "Folder masih terbuka. " + message;
                else
                {
                    job.Dispose();
                    if (operation == Page.Create && Directory.Exists(job.Source))
                    {
                        Home();
                        message += "\nFolder asli masih ada. Periksa lokasi tersebut sebelum mencoba lagi.";
                        if (Directory.Exists(job.Store))
                            message += "\nData proses yang gagal ada di " + job.Store + ".";
                    }
                    else if (job.Saved)
                    {
                        Select(job, false);
                        if (job.Incomplete) message += "\nProses belum selesai. Buka kembali dengan sandi yang sama.";
                    }
                    else Home();
                }
                SetError(message);
                return;
            }
            finally { pass = null; }
            Busy(false);
            if (operation == Page.Open)
            {
                Show(Page.Active, "Folder terbuka", "Isi bisa dibaca selama sesi ini. Simpan perubahan dan tutup semua berkas sebelum mengunci.",
                    "\uE72E", "Kunci kembali", "Buka di File Explorer");
                if (lockRequested) { Run(); return; }
                Try(delegate { openFolder(job.OpenFolder); job.EnsureLink(); });
                return;
            }
            int count = job.Count;
            closeFailed = false;
            job.Dispose();
            Text("Status", count + " berkas terenkripsi");
            Show(Page.Done, "Folder terkunci", "Klik dua kali pintasan bergembok untuk membukanya. Simpan folder data .kunci bersama pintasan.",
                "\uE8B7", "Tampilkan pintasan", "Kembali ke beranda");
            if (closing) Window.Close();
        }
        void Help()
        {
            MessageBox.Show(Window,
                "1. Siapkan cadangan terpisah. Klik kanan satu folder pribadi di drive NTFS lokal, lalu pilih Kunci folder ini. Di Windows 11, buka Tampilkan opsi lainnya jika perlu. Menu bisa diaktifkan di beranda Kunci.\n\n" +
                "2. Klik dua kali pintasan bergembok. Setelah memasukkan sandi, gunakan folder di File Explorer seperti biasa.\n\n" +
                "3. Simpan dan tutup dokumen, lalu klik Kunci kembali. Menutup File Explorer saja tidak mengunci folder.\n\n" +
                "Jika aplikasi berhenti mendadak, buka pintasan dan kunci kembali. Salinan biasa bisa tertinggal sampai proses selesai.\n\n" +
                "Data ada di folder tersembunyi Nama.kunci di sebelah pintasan. Jangan hapus atau ubah isinya. Untuk memulihkan pintasan, pilih Cari folder terkunci lalu pilih lokasi induknya.\n\n" +
                "Lupa sandi berarti kehilangan akses. Kunci tidak menyediakan pengaturan ulang sandi.",
                "Panduan Kunci", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
