using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;

[assembly: AssemblyTitle("Multi Profile for Claude")]
[assembly: AssemblyProduct("Multi Profile for Claude")]
[assembly: AssemblyCompany("Kodpen")]
[assembly: AssemblyVersion("5.2.0.0")]

namespace ClaudeProfilleri
{
    public static class Ui
    {
        public static Brush Color(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
    }

    // Karttaki tek kota çubuğu
    public class Meter
    {
        public string Label { get; set; }
        public double Percent { get; set; }
        public bool Known { get; set; }
        // Claude'daki gibi kullanılan gösterilir: %100 bitti demektir.
        public double Used { get { return Known ? Math.Min(100, Math.Round(Percent)) : 0; } }
        public string UsedText { get { return Known ? Lang.Percent(Used) : "–"; } }
        public string Note { get { return Known ? Lang.T("used", "kullanıldı") : ""; } }
        public string When { get; set; }
        public double Opacity { get; set; }
        // Yeşil: rahat, sarı: azalıyor, kırmızı: bitmek üzere
        public Brush BarBrush { get { return Ui.Color(Row.LevelColor(Known, Used)); } }
        public Brush PercentBrush { get { return Ui.Color(Known && Used >= Row.Tight ? Row.Alarm : "#F4F4F6"); } }
    }

    public class Row : INotifyPropertyChanged
    {
        const string SessionLabel = Quota.SessionLabel, WeekLabel = Quota.WeekLabel;
        public const double Tight = 90; // bu yüzdeden sonra profil müsait sayılmaz
        public const string Alarm = "#FF7A66";
        public static string LevelColor(bool known, double used) { return !known ? "#A9AAB5" : used >= Tight ? Alarm : used > 50 ? "#F2B84B" : "#4CC38A"; }

        public event PropertyChangedEventHandler PropertyChanged;
        public readonly Profile Profile;
        public int Index;
        bool running, separated;
        QuotaResult quota, file, menu;
        string shown;
        public DateTime NextMenuRead; // simge menüsü en erken ne zaman yeniden okunsun

        public Row(Profile p) { Profile = p; }

        public string Name { get { return Profile.Name; } }
        public string MoreName { get { return Lang.T("Options for " + Name, Name + " seçenekleri"); } }
        public bool Running { get { return running; } }
        public List<QuotaLine> Lines { get { return quota == null ? new List<QuotaLine>() : quota.Lines; } }
        static bool Old(QuotaLine l) { return DateTime.Now - l.At > TimeSpan.FromMinutes(40); }
        public bool Stale { get { return Lines.Any(Old); } }

        // Kartta 5 saatlik önde, haftalık küçük; Fable gibi modele özel haftalıklar okla açılır.
        public Meter Session { get { return MeterFor(SessionLabel); } }
        public Meter Week { get { return MeterFor(WeekLabel); } }
        public List<Meter> Models { get { return Lines.Select(l => l.Label).Where(l => l.StartsWith(WeekLabel + " · ")).Select(MeterFor).ToList(); } }
        public bool HasModels { get { return Models.Count > 0; } }
        public Visibility ArrowVisibility { get { return HasModels ? Visibility.Visible : Visibility.Collapsed; } }
        public double ArrowAngle { get { return Profile.Expanded ? 90 : 0; } }
        public Visibility ModelsVisibility { get { return HasModels && Profile.Expanded ? Visibility.Visible : Visibility.Collapsed; } }
        public string ExpandName
        {
            get
            {
                string names = string.Join(", ", Models.Select(m => m.Label));
                return Name + ": " + (!HasModels ? Lang.T("weekly quota", "haftalık kota") : Profile.Expanded ? Lang.T("hide " + names, names + " kotasını gizle") : Lang.T("show " + names, names + " kotasını göster"));
            }
        }

        static string Short(string label)
        {
            return label == SessionLabel ? Lang.T("5-hour", "5 saatlik") : label == WeekLabel ? Lang.T("Weekly", "Haftalık") : label.Replace(WeekLabel + " · ", "");
        }

        Meter MeterFor(string label)
        {
            var l = Lines.FirstOrDefault(q => q.Label == label);
            if (l == null) return new Meter { Label = Short(label), When = Lang.T("no data yet", "henüz bilgi yok"), Opacity = 0.75 };
            return new Meter
            {
                Label = Short(label), Known = true, Percent = l.Percent, Opacity = Old(l) ? 0.65 : 1,
                When = l.Reset == null ? NoteText(l) : When(l)
            };
        }

        static string At(QuotaLine l) { return (l.Label == SessionLabel ? l.Exact ? "" : "~" : Lang.Date(l.Reset.Value) + " ") + Lang.Time(l.Reset.Value); }

        // 5 saatlik: "1 sa 53 dk sonra yenilenir (04:00)", haftalık: "Pzt 22:00"
        static string When(QuotaLine l)
        {
            if (l.Label != SessionLabel) return Lang.Day(l.Reset.Value) + " " + Lang.Time(l.Reset.Value);
            int minutes = Math.Max(1, (int)Math.Ceiling((l.Reset.Value - DateTime.Now).TotalMinutes));
            string span = minutes < 60 ? minutes + Lang.T(" min", " dk")
                : minutes / 60 + Lang.T(" h", " sa") + (minutes % 60 == 0 ? "" : " " + minutes % 60 + Lang.T(" m", " dk"));
            return Lang.T("Resets in " + span, span + " sonra yenilenir") + " (" + At(l) + ")";
        }

        static string NoteText(QuotaLine l)
        {
            return l.Note == Note.Unused ? Lang.T("not used yet", "henüz kullanım yok") : l.Note == Note.NoDay ? Lang.T("reset day not set", "günü girilmedi")
                : Lang.T("reset time unknown", "sıfırlanma bilinmiyor");
        }

        // Küçük görünüm: her profil tek satır
        public bool Compact;
        public Visibility CompactVisibility { get { return Compact ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility FullVisibility { get { return Compact ? Visibility.Collapsed : Visibility.Visible; } }
        public Thickness CardPadding { get { return Compact ? new Thickness(10, 7, 10, 7) : new Thickness(14, 12, 14, 13); } }
        public Thickness CardMargin { get { return new Thickness(0, 0, 0, Compact ? 5 : 8); } }
        public Visibility NoLicenseVisibility { get { return NoLicense ? Visibility.Visible : Visibility.Collapsed; } }
        public bool Locked { get { return Profile.Locked; } }
        public Visibility LockVisibility { get { return Locked ? Visibility.Visible : Visibility.Collapsed; } }
        // Uzun ad kilit simgesini dışarı itmesin
        public double NameWidth { get { return Locked ? 150 : double.PositiveInfinity; } }
        public double CompactNameWidth { get { return Locked ? 80 : double.PositiveInfinity; } }

        // Kart
        public string Letter { get { return Badge.LetterFor(Name); } }
        public Brush AvatarBrush { get { return Ui.Color(Badge.ColorFor(Index)); } }
        public string PlanText { get { return Plans.Text(Profile); } }
        public bool NoLicense { get { return Profile.Plan == Plans.None; } }
        public Visibility PlanVisibility { get { return Profile.Plan == null || NoLicense ? Visibility.Collapsed : Visibility.Visible; } }
        public Visibility QuotaVisibility { get { return NoLicense ? Visibility.Collapsed : Visibility.Visible; } }
        public string ButtonText { get { return running ? Lang.T("Show", "Göster") : Lang.T("Open", "Aç"); } }
        public string ButtonName { get { return ButtonText + ": " + Name; } }
        public Visibility DotVisibility { get { return running ? Visibility.Visible : Visibility.Collapsed; } }
        public bool NeedsRestart { get { return running && !Profile.BuiltIn && !separated; } }

        // Profili durduran kotalar: 5 saatlik ve genel haftalık. Fable dolunca diğer modeller çalışmaya devam eder.
        IEnumerable<QuotaLine> General { get { return Lines.Where(l => l.Label == SessionLabel || l.Label == WeekLabel); } }
        public bool Known { get { return General.Any(); } }
        public double Used { get { return General.Select(l => l.Percent).DefaultIfEmpty(0).Max(); } }
        public bool Free { get { return Known && Used < Tight; } }
        // Sıkışan kotaların hepsi sıfırlandığında yer açılır.
        public DateTime? Opens
        {
            get
            {
                var tight = General.Where(l => l.Percent >= Tight).ToList();
                return tight.Count == 0 || tight.Any(l => l.Reset == null) ? null : tight.Max(l => l.Reset);
            }
        }
        public string OpensIn { get { return Opens == null ? null : Remaining(Opens.Value - DateTime.Now); } }

        public string Verdict
        {
            get
            {
                if (NoLicense) return Lang.T("No license assigned", "Lisans atanmamış");
                if (!Known) return running ? Lang.T("Waiting for quota data", "Kota bilgisi bekleniyor") : Lang.T("Open and sign in to see the quota", "Kotayı görmek için aç ve giriş yap");
                double left = 100 - Math.Round(Used);
                if (Free) return left >= 50 ? Lang.T("Available", "Kullanılabilir") : Lang.T("Running low", "Kotası azalıyor");
                bool session = General.OrderByDescending(l => l.Percent).First().Label == SessionLabel;
                return Lang.T(session ? "5-hour quota " : "Weekly quota ", session ? "5 saatlik kotası " : "Haftalık kotası ")
                    + (left > 0 ? Lang.T("almost out", "bitmek üzere") : Lang.T("used up", "bitti"));
            }
        }
        public Brush VerdictBrush { get { return Ui.Color(NoLicense ? "#F2B84B" : LevelColor(Known, Math.Round(Used))); } }

        public string Detail
        {
            get
            {
                var s = new List<string> { Name + "  ·  " + (running ? Lang.T("open", "açık") : Lang.T("closed", "kapalı")) + (NoLicense || PlanText == "" ? "" : "  ·  " + PlanText) };
                s.AddRange(Lines.Select(l => Short(l.Label) + ": " + Lang.Percent(l.Percent) + Lang.T(" used", " kullanıldı") + "  ·  " + (l.Reset == null ? "" : Lang.T("resets ", "yenilenme ")) + ResetText(l, DateTime.Now)));
                if (NoLicense) s.Add(Lang.T("This account has no plan or seat, so Claude reports no quota for it.", "Bu hesaba plan ya da koltuk atanmamış, bu yüzden Claude kota bildirmiyor."));
                else if (quota == null) s.Add(running ? Lang.T("No quota data yet, it arrives a few minutes after sign-in.", "Kota bilgisi henüz yok, girişten birkaç dakika sonra gelir.") : Lang.T("Open the profile and sign in to get its quota.", "Kota bilgisi, profili açıp giriş yapınca gelir."));
                else s.Add(Lang.T("Last update: ", "Son kota bilgisi: ") + (quota.At.Date == DateTime.Today ? "" : Lang.Date(quota.At) + " ") + Lang.Time(quota.At) + (running ? "" : Lang.T(" (not updated while closed)", " (kapalıyken yenilenmez)")));
                s.Add(Profile.BuiltIn ? Lang.T("Code settings are shared by the installed Claude apps", "Code ayarları kurulu Claude'lar arasında ortak")
                    : running && !separated ? Lang.T("Code settings are still shared. Quit this Claude and open it from here.", "Code ayarları henüz ortak. Bu Claude'dan çıkıp buradan aç.") : Lang.T("Separate Code settings", "Code ayarları ayrı"));
                if (Locked) s.Add(Lang.T("Locked with a PIN", "PIN ile kilitli") + (Profile.PinEnds == null ? "" : ", " + LockEnds));
                return string.Join("\n", s);
            }
        }

        public string Summary
        {
            get { return Name + (Lines.Count == 0 ? "" : Lang.T("  ·  Used: ", "  ·  Kullanılan: ") + string.Join(", ", Lines.Select(l => Short(l.Label) + " " + Lang.Percent(l.Percent)))); }
        }
        public Badge ToBadge() { return new Badge { Profile = Profile, Tip = Summary, Letter = Letter, Color = Badge.ColorFor(Index) }; }

        // PIN unutulduysa: "kilidin kalkacağı zaman: 31 Ara Per 02:40"
        public string LockEnds { get { return Profile.PinEnds == null ? null : Lang.T("lock ends ", "kilidin kalkacağı zaman: ") + Lang.Date(Profile.PinEnds.Value) + " " + Lang.Time(Profile.PinEnds.Value); } }

        static string Remaining(TimeSpan left)
        {
            int min = Math.Max(1, (int)Math.Ceiling(left.TotalMinutes)), days = min / 1440, hours = min % 1440 / 60;
            string d = Lang.Count(days, "day", "days", "gün"), h = Lang.Count(hours, "hour", "hours", "saat"), m = min % 60 + Lang.T(" min", " dk");
            return days > 0 ? d + (hours > 0 ? " " + h : "") : hours > 0 ? h + (min % 60 > 0 ? " " + m : "") : m;
        }

        public static string ResetText(QuotaLine l, DateTime now)
        {
            if (l.Reset == null) return NoteText(l);
            return At(l) + "  ·  " + Lang.After(Remaining(l.Reset.Value - now));
        }

        public void SetRunning(bool value, bool hasCodeDir)
        {
            if (running == value && separated == hasCodeDir) return;
            running = value; separated = hasCodeDir; Changed();
        }

        public void SetPlan(Profile read)
        {
            if (Profile.Plan == read.Plan && Profile.Seat == read.Seat && Profile.SeatAccount == read.SeatAccount) return;
            Profile.Plan = read.Plan; Profile.Seat = read.Seat; Profile.SeatAccount = read.SeatAccount;
            Changed();
        }

        public void SetMenu(QuotaResult q) { if (q == null) return; menu = q; SetQuota(null); }

        public void SetQuota(QuotaResult q)
        {
            // Dosya tam yazılırken okunamazsa eldeki bilgiyi koru; değişiklik yoksa ekranı yenileme.
            if (q != null) file = q;
            quota = Quota.Merge(file, menu, DateTime.Now);
            string now = Detail + Stale;
            if (now == shown) return;
            shown = now;
            Changed();
        }

        public void Changed() { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(null)); }
    }

    // Panelin başlığı: şu an kim çalışabilir?
    public class Overview : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public string Headline { get; private set; }
        public string Subline { get; private set; }
        public bool Missing; // bilgisayarda Claude kurulu değil
        public Visibility MissingVisibility { get { return Missing ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility ProfilesVisibility { get { return Missing ? Visibility.Collapsed : Visibility.Visible; } }
        public bool Compact;
        public Visibility CompactVisibility { get { return Compact && !Missing ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility HeadVisibility { get { return Missing ? Visibility.Visible : SublineVisibility; } }
        public Visibility SublineVisibility { get { return string.IsNullOrEmpty(Subline) ? Visibility.Collapsed : Visibility.Visible; } }

        public void Update(IList<Row> rows)
        {
            var known = rows.Where(r => r.Known).ToList();
            var free = known.Where(r => r.Free).OrderBy(r => r.Used).ToList();
            var next = known.Where(r => !r.Free && r.Opens != null).OrderBy(r => r.Opens).FirstOrDefault();
            Headline = Lang.T("Profiles", "Profiller");
            Subline = null;
            if (Missing)
            {
                Headline = Lang.T("Claude isn't installed", "Claude kurulu değil");
                Subline = Lang.T("This app opens and tracks Claude for Windows, so install that first.", "Bu uygulama Windows için Claude'u açıp takip eder, önce onu kurman gerekiyor.");
            }
            else if (free.Count > 0) { if (rows.Count > 1) Subline = Lang.T("Most quota left: ", "En çok kotası kalan: ") + free[0].Name; }
            else if (known.Count > 0) Subline = Lang.T("Everyone is out right now", "Şu an kimsede yer yok") + (next == null ? "" : Lang.T(". First to refill: ", ". İlk açılacak: ") + next.Name + ", " + Lang.After(next.OpensIn));
            if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(null));
        }
    }

    public class MainView
    {
        readonly Overview overview = new Overview();
        public readonly Window Window;
        public readonly ObservableCollection<Row> Rows = new ObservableCollection<Row>();
        readonly Store store;
        readonly TextBlock status, info;
        readonly TrayLabels labels;
        readonly List<DispatcherTimer> timers = new List<DispatcherTimer>();
        readonly Alerts alerts = new Alerts();
        System.Windows.Forms.NotifyIcon tray;
        bool exiting, modal, pinned, alertLow, alertRefill, compact, keysOn;
        Hotkeys keys;
        Row offer; // son bildirimde önerilen profil
        static bool reading; // dil değişince pencere yenilenir, okuma sürüyor olabilir
        public Action<MainView> Rebuild; // dil değişti: pencere yeni dilde baştan kurulsun
        public const string DownloadPage = "https://claude.com/download"; // Anthropic'in resmi sayfası
        DateTime hiddenAt;

        public MainView(Store store, TrayLabels labels = null)
        {
            this.store = store;
            Lang.Use(store.Setting("dil"));
            this.labels = labels ?? new TrayLabels(store.IconDir, Package.LaunchPath);
            LoadSettings();
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml"))
            using (var r = new System.IO.StreamReader(s))
                Window = (Window)XamlReader.Parse(Lang.Fill(r.ReadToEnd()).Replace("ASSEMBLY", Assembly.GetExecutingAssembly().GetName().Name));
            Window.DataContext = overview;
            status = (TextBlock)Window.FindName("Status");
            info = (TextBlock)Window.FindName("Info");
            var list = (ItemsControl)Window.FindName("List");
            list.ItemsSource = Rows;
            list.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnTileClick));
            list.PreviewMouseRightButtonUp += (s, e) =>
            {
                var el = e.OriginalSource as FrameworkElement;
                var row = el == null ? null : el.DataContext as Row;
                if (row != null) { ShowMenu(row, el); e.Handled = true; }
            };
            ((Button)Window.FindName("AddButton")).Click += delegate { Guard(AddProfile); };
            ((Button)Window.FindName("DownloadButton")).Click += delegate { Guard(() => { using (System.Diagnostics.Process.Start(DownloadPage)) { } }); };
            ((Button)Window.FindName("HideButton")).Click += delegate { Hide(); };
            var more = (Button)Window.FindName("MenuButton");
            more.Click += delegate { ShowAppMenu(more); };
            Window.SourceInitialized += delegate { Native.RoundCorners(new WindowInteropHelper(Window).Handle); };
            ((ScrollViewer)Window.FindName("Scroll")).MaxHeight = Math.Max(300, SystemParameters.WorkArea.Height - 170);
            Reload();
        }

        void LoadSettings()
        {
            pinned = store.Flag("sabit", false);
            compact = store.Flag("kucuk", false);
            keysOn = store.Flag("kisayol", true);
            alertLow = store.Flag("azalinca", true);
            alertRefill = store.Flag("yenilenince", true);
            // Mağaza sürümü Claude'un simgelerine ancak kullanıcı kabul edince dokunur (ilk açılışta sorulur).
            labels.Turn(store.Flag("adlar", !Package.Active));
        }

        void Every(double seconds, Action a)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            t.Tick += delegate { a(); };
            t.Start();
            timers.Add(t);
        }

        // Pencere ilk kez gösterilmeden önce çağrılır.
        public void Start()
        {
            Every(2, UpdateRunning);
            Every(15, RefreshQuotas);
            Every(3, CheckInstalled);
            Every(1.5, LabelTray);
            LabelTray();

            tray = new System.Windows.Forms.NotifyIcon
            {
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),
                Text = "Multi Profile for Claude", Visible = true
            };
            tray.MouseUp += (s, e) =>
            {
                if (e.Button != System.Windows.Forms.MouseButtons.Left && e.Button != System.Windows.Forms.MouseButtons.Right) return;
                // Panel açıkken simgeye basmak onu zaten kapattı; aynı tıklamayla geri açma.
                if (DateTime.UtcNow - hiddenAt < TimeSpan.FromMilliseconds(400)) return;
                if (modal) return;
                if (Window.IsVisible) Hide(); else Show();
            };
            tray.BalloonTipClicked += delegate
            {
                if (modal) return;
                var row = offer == null ? null : Rows.FirstOrDefault(r => r.Profile.Id == offer.Profile.Id);
                offer = null;
                if (row == null) Show(); else Guard(() => Open(row));
            };
            keys = new Hotkeys(i => { if (!modal && i < Rows.Count) Guard(() => Open(Rows[i])); });
            SetKeys();
            Every(0.15, CloseWhenLeft);
            Window.SizeChanged += delegate { Place(); };
            Window.Deactivated += delegate { if (!modal && !reading && !pinned) Hide(); };
            Window.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Hide(); };
            Window.Closing += (s, e) => { if (!exiting) { e.Cancel = true; Hide(); } };
        }

        // Saatin hemen üstü
        void Place()
        {
            var area = SystemParameters.WorkArea;
            Window.Left = area.Right - Window.ActualWidth - 12;
            Window.Top = Math.Max(area.Top, area.Bottom - Window.ActualHeight - 12);
        }

        public void Show()
        {
            Say(null);
            CheckInstalled();
            UpdateRunning();
            RefreshQuotas();
            Native.Clicked(); // paneli açan tıklamayı sayma
            Window.Show();
            Place();
            Window.Activate();
            ReadMenus();
            if (Package.Active && store.Setting("adlar") == null && !overview.Missing) Window.Dispatcher.BeginInvoke(new Action(() => { if (!modal && store.Setting("adlar") == null) Guard(AskLabels); }));
        }

        void AskLabels()
        {
            bool yes = Ask(Lang.T("Show profile names on Claude's icons?", "Claude simgelerinde profil adı görünsün mü?"),
                Lang.T("Each Claude's tray icon, window title and taskbar button gets the profile's name and letter, so you can tell them apart. You can turn this off in Settings, and everything goes back when you quit.",
                    "Her Claude'un saatin yanındaki simgesine, pencere başlığına ve alt bardaki düğmesine profilin adı ve harfi eklenir, böylece karışmazlar. Ayarlar'dan kapatabilirsin, uygulamadan çıkınca da eski haline döner."),
                null, Lang.T("Show names", "Adları göster"), null, Lang.T("Not now", "Şimdi değil"));
            store.SetFlag("adlar", yes);
            LoadSettings();
            LabelTray();
        }

        // Açık Claude'ların simge menüsünden Fable gibi kotaları ve kesin tarihleri okur, en sık 5 dakikada bir.
        void ReadMenus()
        {
            var due = Rows.Where(r => r.Running && DateTime.Now >= r.NextMenuRead).ToDictionary(r => r.Profile.Id);
            if (reading || due.Count == 0) return;
            reading = true;
            Inform(Lang.T("Updating quotas…", "Kotalar güncelleniyor…"));
            labels.Set(Rows.Select(r => r.ToBadge()).ToList());
            ThreadPool.QueueUserWorkItem(delegate
            {
                var found = new Dictionary<string, QuotaResult>();
                var plans = new Dictionary<string, Profile>();
                try
                {
                    foreach (var h in labels.Hosts())
                    {
                        if (!due.ContainsKey(h.Key) || found.ContainsKey(h.Key)) continue;
                        var items = MenuUsage.Read(h.Value);
                        found[h.Key] = items == null ? null : MenuUsage.Parse(items, DateTime.Now);
                        if (items != null) plans[h.Key] = Plans.Read(due[h.Key].Profile, items, found[h.Key] != null);
                    }
                }
                finally { Window.Dispatcher.BeginInvoke(new Action(() => MenusRead(due, found, plans))); }
            });
        }

        void MenusRead(Dictionary<string, Row> due, Dictionary<string, QuotaResult> found, Dictionary<string, Profile> plans)
        {
            reading = false;
            foreach (var r in due.Values)
            {
                Profile plan;
                if (plans.TryGetValue(r.Profile.Id, out plan)) { r.SetPlan(plan); store.SavePlan(r.Profile); }
                QuotaResult q;
                found.TryGetValue(r.Profile.Id, out q);
                r.NextMenuRead = DateTime.Now.AddMinutes(q == null && !r.NoLicense ? 1 : 5);
                if (q == null) continue;
                store.SaveMenu(r.Profile, q);
                r.SetMenu(q);
            }
            RefreshQuotas();
            if (Window.IsVisible && !modal) Window.Activate();
        }

        // Windows odağı panele vermezse Deactivated hiç gelmez; dışarıya tıklanınca yine de kapat.
        void CloseWhenLeft()
        {
            if (!Window.IsVisible || modal || reading || pinned || Window.IsActive) return;
            if (Native.Clicked() && !Native.CursorOverProcess(System.Diagnostics.Process.GetCurrentProcess().Id)) Hide();
        }

        void Hide()
        {
            if (!Window.IsVisible) return;
            hiddenAt = DateTime.UtcNow;
            Window.Hide();
        }

        // Pencereyi ve simgeyi bırakır; Claude simgelerindeki adlar kalır.
        public TrayLabels Close()
        {
            exiting = true;
            foreach (var t in timers) t.Stop();
            if (tray != null) tray.Dispose();
            if (keys != null) keys.Dispose();
            Window.Close();
            return labels;
        }

        public void Exit()
        {
            Close().Restore();
            Application.Current.Shutdown();
        }

        void LabelTray()
        {
            labels.Set(Rows.Select(r => r.ToBadge()).ToList());
            ThreadPool.QueueUserWorkItem(delegate { labels.Apply(); });
        }

        void Say(string text)
        {
            status.Text = text ?? "";
            status.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        void Inform(string text)
        {
            info.Text = text;
            info.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        void Guard(Action a)
        {
            try { a(); }
            catch (Exception e) { Ask(Lang.T("That didn't work", "Olmadı"), e.Message, null, null, null); }
        }

        // Claude kurulunca ya da kaldırılınca panel kendiliğinden değişir.
        public void CheckInstalled() { if (overview.Missing == store.HasClaude) Reload(); }

        public void Reload()
        {
            overview.Missing = !store.HasClaude;
            overview.Compact = compact;
            var old = Rows.ToDictionary(r => r.Profile.Id);
            Rows.Clear();
            foreach (var p in store.List())
            {
                Row r;
                if (old.TryGetValue(p.Id, out r)) { r.Profile.Name = p.Name; r.Profile.Weekly = p.Weekly; r.Profile.Number = p.Number; r.Profile.Pin = p.Pin; r.Profile.PinEnds = p.PinEnds; }
                else { r = new Row(p); r.SetMenu(store.LoadMenu(p)); }
                r.Index = p.Number;
                r.Compact = compact;
                r.Changed();
                Rows.Add(r);
            }
            SetKeys();
            UpdateRunning();
            RefreshQuotas();
        }

        void UpdateRunning()
        {
            foreach (var r in Rows)
                r.SetRunning(Store.IsRunning(r.Profile), r.Profile.CodeDir != null && System.IO.Directory.Exists(r.Profile.CodeDir));
        }

        void RefreshQuotas()
        {
            foreach (var r in Rows) r.SetQuota(Quota.Read(r.Profile, DateTime.UtcNow));
            overview.Update(Rows);
            var news = Rows.SelectMany(r => alerts.Check(r.Profile.Id, r.Name, r.Lines, DateTime.Now, alertLow, alertRefill)).ToList();
            if (news.Count > 0 && tray != null)
            {
                offer = news.Any(n => n.Low) ? Suggest(Rows) : null;
                tray.ShowBalloonTip(8000, Setup.AppName, string.Join("\n", news) + (offer == null ? "" : "\n" + Offer(offer)), System.Windows.Forms.ToolTipIcon.None);
            }
            if (overview.Missing) { if (!reading) Inform(""); return; }
            var restart = Rows.FirstOrDefault(r => r.NeedsRestart);
            var unlocking = Rows.FirstOrDefault(r => r.Locked && r.Profile.PinEnds != null);
            if (!reading) Inform(unlocking != null ? unlocking.Name + ": " + unlocking.LockEnds : restart != null ? restart.Name + Lang.T(": quit and reopen to separate Code settings", ": Code ayarları için kapatıp yeniden aç") : Rows.Any(r => r.Stale) ? Lang.T("Faded values are old", "Soluk değerler eski") : "");
        }

        // Kotası azalan için: şu an rahat çalışabilecek profil. Kilitli olan önerilmez.
        public static Row Suggest(IEnumerable<Row> rows) { return rows.Where(r => r.Free && !r.NoLicense && !r.Locked && Math.Round(r.Used) < 100 - Alerts.LowLeft).OrderBy(r => r.Used).FirstOrDefault(); }
        public static string Offer(Row r) { return Lang.T(r.Name + " has quota left. Click to open it.", r.Name + " müsait. Açmak için buna tıkla."); }

        void SetKeys() { if (keys != null) keys.Set(keysOn && !overview.Missing ? Rows.Count : 0); }

        // Profili açan her yol buradan geçer. Claude zaten açıksa kilit sorulmaz, penceresi ortadadır.
        void Open(Row row)
        {
            if (row.Locked && !Store.IsRunning(row.Profile) && !AskPin(row, Lang.T("Open " + row.Name, row.Name + " profilini aç"), Lang.T("Open", "Aç"))) return;
            store.Open(row.Profile);
            Hide();
        }

        // Alt bardaki düğmeden açılış: panel gösterilmez.
        public void Open(string id) { Guard(() => Open(Rows.First(r => r.Profile.Id == id))); }

        void OnTileClick(object sender, RoutedEventArgs e)
        {
            var b = e.OriginalSource as Button;
            var row = b == null ? null : b.DataContext as Row;
            if (row == null) return;
            if (b.Tag as string == "more") ShowMenu(row, b);
            else if (b.Tag as string == "expand") Guard(() => { try { store.SetExpanded(row.Profile, !row.Profile.Expanded); } finally { row.Changed(); } });
            else Guard(() => Open(row));
        }

        void ShowMenu(Row row, FrameworkElement at)
        {
            var menu = new ContextMenu { PlacementTarget = at, Placement = PlacementMode.MousePoint, Style = (Style)Window.FindResource(typeof(ContextMenu)) };
            Action<string, Action> add = (text, run) =>
            {
                var i = new MenuItem { Header = text, Style = (Style)Window.FindResource(typeof(MenuItem)) };
                i.Click += delegate { Guard(run); };
                menu.Items.Add(i);
            };
            add(row.Running ? Lang.T("Show", "Göster") : Lang.T("Open", "Aç"), () => Open(row));
            if (keys != null && keys.Has(Rows.IndexOf(row))) ((MenuItem)menu.Items[0]).InputGestureText = Hotkeys.Name(Rows.IndexOf(row));
            add(Lang.T("Weekly reset day", "Haftalık sıfırlanma günü"), () => SetWeekly(row));
            if (row.Profile.Plan == "Team") add(Lang.T("Team seat type", "Team lisans türü"), () => SetSeat(row));
            add(Lang.T("Rename", "Yeniden adlandır"), () => Rename(row));
            add(row.Locked ? Lang.T("Remove the PIN lock", "PIN kilidini kaldır") : Lang.T("Lock with a PIN", "PIN ile kilitle"), () => SetLock(row));
            int at2 = Rows.IndexOf(row);
            if (at2 > 0) add(Lang.T("Move up", "Yukarı taşı"), () => Move(row, -1));
            if (at2 >= 0 && at2 < Rows.Count - 1) add(Lang.T("Move down", "Aşağı taşı"), () => Move(row, 1));
            if (!row.Profile.BuiltIn) add(Lang.T("Delete", "Sil"), () => Delete(row));
            menu.IsOpen = true;
        }

        void Move(Row row, int step)
        {
            store.Move(row.Profile, step);
            Reload();
        }

        void ShowAppMenu(Button at)
        {
            var menu = new ContextMenu { PlacementTarget = at, Placement = PlacementMode.Bottom, Style = (Style)Window.FindResource(typeof(ContextMenu)) };
            Action<string, string, Action> add = (icon, text, run) =>
            {
                var i = new MenuItem
                {
                    Header = text, Style = (Style)Window.FindResource(typeof(MenuItem)),
                    Icon = new System.Windows.Shapes.Path { Data = (Geometry)Window.FindResource(icon), Style = (Style)Window.FindResource("MenuIcon") }
                };
                i.Click += delegate { Guard(run); };
                menu.Items.Add(i);
            };
            if (!overview.Missing)
            {
                add(compact ? "IconWide" : "IconCompact", compact ? Lang.T("Detailed view", "Geniş görünüm") : Lang.T("Compact view", "Küçük görünüm"), () => { store.SetFlag("kucuk", !compact); LoadSettings(); Reload(); });
                add("IconTile", Lang.T("Arrange windows", "Pencereleri yan yana diz"), TileWindows);
                add("IconTogether", Lang.T("Open together", "Birlikte aç"), ShowTogether);
                menu.Items.Add(new Separator { Style = (Style)Window.FindResource("Line") });
            }
            if (!overview.Missing) add("IconRefresh", Lang.T("Refresh quotas", "Kotaları yenile"), RefreshNow);
            add("IconSettings", Lang.T("Settings", "Ayarlar"), ShowSettings);
            add("IconAbout", Lang.T("About", "Hakkında"), ShowAbout);
            menu.Items.Add(new Separator { Style = (Style)Window.FindResource("Line") });
            add("IconExit", Lang.T("Quit", "Çıkış"), Exit);
            menu.IsOpen = true;
        }

        // Açık Claude'lar paneldeki sırayla ana ekrana paylaştırılır.
        void TileWindows()
        {
            var ids = Rows.Select(r => r.Profile.Id).ToList();
            var area = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            labels.Set(Rows.Select(r => r.ToBadge()).ToList());
            ThreadPool.QueueUserWorkItem(delegate
            {
                var open = labels.MainWindows();
                var list = ids.Where(open.ContainsKey).Select(id => open[id]).ToList();
                if (list.Count > 0) Tiles.Arrange(list, area);
                Window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (list.Count == 0) Say(Lang.T("There are no open Claude windows to arrange.", "Dizilecek açık Claude penceresi yok."));
                    else if (!pinned) Hide();
                }));
            });
        }

        void ShowTogether()
        {
            var chosen = new HashSet<string>(store.Together().Select(p => p.Id));
            CheckBox atStart = null;
            var panel = TogetherPanel(chosen, AtStartup, out atStart);
            if (!Ask(Lang.T("Open together", "Birlikte aç"), Lang.T("Choose the profiles to open with one click.", "Tek tıkla açılacak profilleri seç."), panel, Lang.T("Open now", "Şimdi aç"),
                () => chosen.Count == 0 ? Lang.T("Choose at least one profile.", "En az bir profil seç.") : null, Lang.T("Close", "Kapat"))) return;
            foreach (var row in Rows.Where(r => chosen.Contains(r.Profile.Id) && r.Locked && !Store.IsRunning(r.Profile)).ToList())
                if (!AskPin(row, Lang.T("Open " + row.Name, row.Name + " profilini aç"), Lang.T("Open", "Aç"))) chosen.Remove(row.Profile.Id);
            Launch(Rows.Where(r => chosen.Contains(r.Profile.Id)).Select(r => r.Profile));
            Hide();
        }

        // Seçimler basıldığı anda kaydedilir.
        public StackPanel TogetherPanel(HashSet<string> chosen, Func<bool?, Startup> atStartup, out CheckBox atStart)
        {
            var panel = new StackPanel();
            foreach (var r in Rows)
            {
                var row = r;
                Switch(panel, row.Name, chosen.Contains(row.Profile.Id), on =>
                {
                    if (on) chosen.Add(row.Profile.Id); else chosen.Remove(row.Profile.Id);
                    store.SetTogether(Rows.Select(x => x.Profile).Where(p => chosen.Contains(p.Id)));
                });
            }
            panel.Children.Add(new Separator { Style = (Style)Window.FindResource("Line"), Margin = new Thickness(-8, 4, -8, 4) });
            atStart = Switch(panel, Lang.T("Also open them when Windows starts", "Windows açılınca da aç"), store.Flag("birlikteacilis", false) && atStartup(null) == Startup.On, on =>
            {
                // Profilleri bu uygulama açar, bu yüzden kendisi de Windows'la başlamalı.
                if (on && atStartup(true) != Startup.On) throw new InvalidOperationException(Lang.T("This app is turned off in Windows' Startup apps. Turn it on there first.", "Bu uygulama Windows'un Başlangıç uygulamalarında kapatılmış. Önce oradan aç."));
                store.SetFlag("birlikteacilis", on);
            });
            if (Rows.Any(r => r.Locked)) panel.Children.Add(new TextBlock { Text = Lang.T("Profiles locked with a PIN don't open by themselves when Windows starts.", "PIN ile kilitli profiller Windows açılınca kendiliğinden açılmaz."), Foreground = Ui.Color("#A9AAB5"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            return panel;
        }

        // Windows açılırken çağrılır.
        public void OpenAtStart()
        {
            if (store.Flag("birlikteacilis", false)) Launch(store.Together().Where(p => !p.Locked));
        }

        // Bilgisayarı aynı anda yormamak için arka arkaya açar. Zaten açık olana dokunmaz.
        public void Launch(IEnumerable<Profile> list, double seconds = 2)
        {
            var queue = new Queue<Profile>(list.Where(p => !Store.IsRunning(p)));
            if (queue.Count == 0) return;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            Action next = () =>
            {
                try { store.Open(queue.Dequeue()); }
                catch (Exception e) { queue.Clear(); t.Stop(); Guard(() => { throw e; }); }
                if (queue.Count == 0) t.Stop();
            };
            t.Tick += delegate { if (queue.Count == 0) t.Stop(); else next(); };
            t.Start();
            next();
        }

        void RefreshNow()
        {
            foreach (var r in Rows) r.NextMenuRead = DateTime.MinValue;
            RefreshQuotas();
            ReadMenus();
        }

        void ShowAbout()
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            Ask(Setup.AppName, Lang.T("Version ", "Sürüm ") + v.ToString(3) + "  ·  " + Setup.Publisher + "\n\n"
                + Lang.T("An unofficial helper. It is not made or endorsed by Anthropic. Claude is a trademark of Anthropic.", "Resmi olmayan bir yardımcıdır, Anthropic tarafından yapılmadı ve onaylanmadı. Claude, Anthropic'in ticari markasıdır.") + "\n\n"
                + Lang.T("Your profiles stay on this computer. The app sends nothing over the internet and never reads your passwords or sign-in keys.", "Profillerin bu bilgisayarda kalır. Uygulama internete hiçbir şey göndermez, parolalarını ve giriş anahtarlarını okumaz."), null, null, null);
        }

        static Startup AtStartup(bool? wanted) { return Package.Active ? Package.Task(wanted) : Setup.Default().AtStartup(wanted); }

        void ShowSettings()
        {
            string before = store.Setting("dil"), language = before;
            Ask(Lang.T("Settings", "Ayarlar"), null, SettingsPanel(AtStartup, x => language = x), null, null, Lang.T("Close", "Kapat"));
            if (language == before) return;
            store.SetSetting("dil", language);
            if (Rebuild != null) Rebuild(this);
        }

        static CheckBox Switch(Panel panel, string text, bool value, Action<bool> set)
        {
            var c = new CheckBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = value };
            System.Windows.Automation.AutomationProperties.SetName(c, text);
            c.Click += delegate
            {
                try { set(c.IsChecked == true); }
                catch (Exception e) { c.IsChecked = !c.IsChecked; MessageBox.Show(e.Message, Setup.AppName, MessageBoxButton.OK, MessageBoxImage.Warning); }
            };
            panel.Children.Add(c);
            return c;
        }

        // Her düğme basıldığı anda geçerli olur.
        public StackPanel SettingsPanel(Func<bool?, Startup> atStartup, Action<string> setLanguage)
        {
            var panel = new StackPanel();
            Func<string, bool, Action<bool>, CheckBox> add = (text, value, set) => Switch(panel, text, value, set);

            var blocked = new Button { Content = new TextBlock { Text = Lang.T("Turned off in Windows. Open Startup apps to allow it.", "Windows'ta kapatılmış. İzin vermek için Başlangıç uygulamalarını aç."), TextWrapping = TextWrapping.Wrap, TextDecorations = TextDecorations.Underline },
                Style = (Style)Window.FindResource("Link"), Foreground = Ui.Color("#F2B84B"), FontSize = 12, Padding = new Thickness(0, 0, 0, 6), HorizontalAlignment = HorizontalAlignment.Left };
            blocked.Click += delegate { using (System.Diagnostics.Process.Start("ms-settings:startupapps")) { } };
            CheckBox start = null;
            Action<Startup> show = s => { start.IsChecked = s == Startup.On; blocked.Visibility = s == Startup.Blocked ? Visibility.Visible : Visibility.Collapsed; };
            start = add(Lang.T("Start with Windows", "Windows açılınca başlat"), false, on => show(atStartup(on)));
            panel.Children.Add(blocked);
            show(atStartup(null));

            add(Lang.T("Notify when a quota is running out", "Kota bitmeye yaklaşınca bildir"), alertLow, on => { store.SetFlag("azalinca", on); LoadSettings(); });
            add(Lang.T("Notify when a used-up quota refills", "Biten kota yenilenince bildir"), alertRefill, on => { store.SetFlag("yenilenince", on); LoadSettings(); });
            add(Lang.T("Show profile names on Claude's icons", "Claude simgelerinde profil adını göster"), store.Flag("adlar", !Package.Active), on => { store.SetFlag("adlar", on); LoadSettings(); LabelTray(); });
            add(Lang.T("Keep this panel open", "Panel hep açık kalsın"), pinned, on => { store.SetFlag("sabit", on); LoadSettings(); });
            add(Lang.T("Open profiles with Ctrl+Alt+F1, F2…", "Ctrl+Alt+F1, F2… ile profil aç"), keysOn, on => { store.SetFlag("kisayol", on); LoadSettings(); SetKeys(); });

            panel.Children.Add(new TextBlock { Text = Lang.T("Language", "Dil"), Margin = new Thickness(0, 10, 0, 5) });
            var langs = new UniformGrid { Columns = 3 };
            foreach (var l in new[] { new[] { null, Lang.T("Automatic", "Otomatik") }, new[] { "en", "English" }, new[] { "tr", "Türkçe" } })
            {
                string code = l[0];
                var r = new RadioButton { Content = l[1], GroupName = "Dil", Style = (Style)Window.FindResource("Segment"), IsChecked = store.Setting("dil") == code };
                r.Checked += delegate { setLanguage(code); };
                langs.Children.Add(r);
            }
            panel.Children.Add(langs);
            return panel;
        }

        PasswordBox PinBox(string name)
        {
            var box = new PasswordBox { MaxLength = 12 };
            System.Windows.Automation.AutomationProperties.SetName(box, name);
            box.PreviewTextInput += (s, e) => { e.Handled = !e.Text.All(char.IsDigit); };
            return box;
        }

        static int wrongPins;
        static DateTime pinWait;

        // Doğru PIN, varsa "unuttum" isteğini de iptal eder.
        bool AskPin(Row row, string title, string ok)
        {
            var box = PinBox("PIN");
            box.Loaded += delegate { box.Focus(); };
            var panel = new StackPanel();
            panel.Children.Add(box);
            bool forgot = false;
            if (row.Profile.PinEnds != null) panel.Children.Add(new TextBlock { Text = Capital(row.LockEnds), Foreground = Ui.Color("#F2B84B"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
            else
            {
                var link = new Button { Content = Lang.T("I forgot the PIN", "PIN'i unuttum"), Style = (Style)Window.FindResource("Link"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-4, 4, 0, 0) };
                link.Click += delegate { forgot = true; System.Windows.Window.GetWindow(link).Close(); };
                panel.Children.Add(link);
            }
            bool right = Ask(title, Lang.T("Enter the PIN of " + row.Name + ".", row.Name + " için PIN'i gir."), panel, ok, () =>
            {
                if (DateTime.UtcNow < pinWait) return Lang.T("Too many tries. Wait a minute.", "Çok fazla deneme oldu. Bir dakika bekle.");
                if (Store.PinMatches(row.Profile, box.Password)) { wrongPins = 0; return null; }
                if (++wrongPins % 5 == 0) pinWait = DateTime.UtcNow.AddMinutes(1);
                box.Clear(); box.Focus();
                return Lang.T("Wrong PIN.", "PIN yanlış.");
            });
            if (right) store.EndPin(row.Profile, null);
            else if (forgot && Ask(Lang.T("Remove the lock in 24 hours?", "Kilit 24 saat sonra kalksın mı?"), Lang.T("Everyone sees this in the panel until then. Entering the PIN cancels it.", "O zamana kadar bunu panelde herkes görür. PIN girilirse iptal olur."), null, Lang.T("Remove in 24 hours", "24 saat sonra kaldır"), null))
                store.EndPin(row.Profile, DateTime.Now.AddHours(24));
            row.Changed();
            RefreshQuotas();
            return right;
        }

        static string Capital(string s) { return char.ToUpper(s[0], Lang.Culture) + s.Substring(1); }

        void SetLock(Row row)
        {
            if (row.Locked)
            {
                if (!AskPin(row, Lang.T("Remove the PIN lock", "PIN kilidini kaldır"), Lang.T("Remove", "Kaldır"))) return;
                store.SetPin(row.Profile, null);
            }
            else
            {
                PasswordBox one = PinBox(Lang.T("New PIN", "Yeni PIN")), two = PinBox(Lang.T("PIN again", "PIN tekrar"));
                one.Loaded += delegate { one.Focus(); };
                var panel = new StackPanel();
                panel.Children.Add(new TextBlock { Text = Lang.T("New PIN (4 to 12 digits)", "Yeni PIN (4-12 rakam)"), Margin = new Thickness(0, 0, 0, 5) }); panel.Children.Add(one);
                panel.Children.Add(new TextBlock { Text = Lang.T("Again", "Tekrar"), Margin = new Thickness(0, 10, 0, 5) }); panel.Children.Add(two);
                if (!Ask(Lang.T("Lock " + row.Name, row.Name + " profilini kilitle"),
                    Lang.T("This app asks for the PIN when the profile is closed and someone opens it, so quit Claude when you're done. It keeps curious eyes out, but it is not real security: anyone using this Windows account can still reach the files.",
                        "Profil kapalıyken bu uygulamadan açmak isteyene PIN sorulur, bu yüzden işin bitince Claude'dan çık. Meraklı gözlere karşı işe yarar ama gerçek bir güvenlik değildir: aynı Windows hesabını kullanan biri dosyalara yine ulaşabilir.")
                    + (row.Profile.BuiltIn ? Lang.T("\n\nThis Claude can also be opened from the Start menu, where no PIN is asked.", "\n\nBu Claude Başlat menüsünden de açılabilir, orada PIN sorulmaz.") : ""), panel, Lang.T("Lock", "Kilitle"), () =>
                {
                    if (one.Password.Length < 4 || !one.Password.All(char.IsDigit)) return Lang.T("Enter at least 4 digits.", "En az 4 rakam yaz.");
                    return one.Password != two.Password ? Lang.T("The two PINs don't match.", "İki PIN aynı değil.") : null;
                })) return;
                store.SetPin(row.Profile, one.Password);
            }
            row.Changed();
            RefreshQuotas();
        }

        // Claude türü bildirmiyorsa kullanıcı kendisi seçer.
        void SetSeat(Row row)
        {
            string account = Plans.Account(row.Profile);
            if (account == null) throw new InvalidOperationException(Lang.T("Sign in to this profile first.", "Önce bu profilde giriş yap."));
            var grid = new UniformGrid { Columns = 2 };
            foreach (var seat in new[] { "Standard", "Premium" })
                grid.Children.Add(new RadioButton { Content = seat, GroupName = "Koltuk", Style = (Style)Window.FindResource("Segment"), IsChecked = row.Profile.Seat == seat });
            RadioButton picked = null;
            if (!Ask(Lang.T("Team seat type", "Team lisans türü"), Lang.T("Claude doesn't always tell this app which seat " + row.Name + " has. If it does, that wins over your choice.", "Claude, " + row.Name + " hesabının türünü her zaman bildirmiyor. Bildirirse senin seçimin yerine o geçer."), grid, Lang.T("Save", "Kaydet"), () =>
            {
                picked = grid.Children.Cast<RadioButton>().FirstOrDefault(x => x.IsChecked == true);
                return picked == null ? Lang.T("Pick one.", "Birini seç.") : null;
            })) return;
            row.SetPlan(new Profile { Plan = row.Profile.Plan, Seat = (string)picked.Content, SeatAccount = account.Substring(0, 8) });
            store.SavePlan(row.Profile);
        }

        void AddProfile()
        {
            string name = AskName(Lang.T("New profile", "Yeni profil"), Lang.T("Who will use this profile?", "Bu profili kim kullanacak?"), "", Lang.T("Add", "Ekle"));
            if (name == null) return;
            store.Add(name);
            Reload();
            Say(name.Trim() + Lang.T(" was added. Press Open and sign in with that person's account.", " eklendi. Aç düğmesine basıp o kişinin hesabıyla giriş yap."));
        }

        void Rename(Row row)
        {
            string name = AskName(Lang.T("Rename", "Yeniden adlandır"), Lang.T("New name for " + row.Name, row.Name + " için yeni ad"), row.Name, Lang.T("Save", "Kaydet"));
            if (name == null) return;
            store.Rename(row.Profile, name);
            Reload();
        }

        void Delete(Row row)
        {
            if (!Ask(Lang.T("Delete " + row.Name + "?", row.Name + " silinsin mi?"), Lang.T("Its sign-in on this computer and its Code settings go to the Recycle Bin. The Claude account itself is not deleted.", "Bu bilgisayardaki oturumu ve Code ayarları Geri Dönüşüm Kutusu'na taşınır. Claude hesabının kendisi silinmez."), null, Lang.T("Delete", "Sil"), null)) return;
            store.SaveMenu(row.Profile, null);
            store.Delete(row.Profile, dir => FileSystem.DeleteDirectory(dir, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin));
            Reload();
            Say(row.Name + Lang.T(" was moved to the Recycle Bin.", " Geri Dönüşüm Kutusu'na taşındı."));
        }

        void SetWeekly(Row row)
        {
            string[] days = Lang.Turkish ? new[] { "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz" } : new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
            var current = row.Profile.Weekly;
            var grid = new UniformGrid { Columns = 7 };
            for (int i = 0; i < 7; i++)
                grid.Children.Add(new RadioButton
                {
                    Content = days[i], Tag = (i + 1) % 7, GroupName = "Gun", Style = (Style)Window.FindResource("Segment"),
                    IsChecked = current != null && (int)current.Day == (i + 1) % 7
                });
            var time = new TextBox { Width = 76, MaxLength = 5, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 0), Text = current == null ? "" : current.Time.ToString(@"hh\:mm") };
            System.Windows.Automation.AutomationProperties.SetName(time, Lang.T("Time", "Saat"));
            var clock = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            clock.Children.Add(new TextBlock { Text = Lang.T("Time", "Saat"), VerticalAlignment = VerticalAlignment.Center });
            clock.Children.Add(time);
            var panel = new StackPanel();
            panel.Children.Add(grid); panel.Children.Add(clock);
            WeeklyReset value = null;
            bool ok = Ask(Lang.T("Weekly reset", "Haftalık sıfırlanma"), Lang.T("Enter the weekly reset day and time shown in " + row.Name + "'s Claude under Settings > Usage. Once is enough.", row.Name + " profilinin Claude'unda Ayarlar > Kullanım sayfasındaki haftalık sıfırlanma gününü ve saatini gir. Bir kez yeterli."), panel, Lang.T("Save", "Kaydet"), () =>
            {
                var day = grid.Children.Cast<RadioButton>().FirstOrDefault(d => d.IsChecked == true);
                if (day == null) return Lang.T("Pick a day.", "Bir gün seç.");
                value = WeeklyReset.Parse(day.Tag + " " + time.Text.Trim());
                return value == null ? Lang.T("Enter the time in 24-hour form, like 22:00.", "Saati 22:00 gibi yaz.") : null;
            });
            if (!ok) return;
            store.SetWeekly(row.Profile, value);
            RefreshQuotas();
        }

        string AskName(string title, string text, string value, string ok)
        {
            var box = new TextBox { Text = value, MaxLength = 60 };
            System.Windows.Automation.AutomationProperties.SetName(box, Lang.T("Name", "Ad"));
            box.Loaded += delegate { box.Focus(); box.SelectAll(); };
            return Ask(title, text, box, ok, () => box.Text.Trim().Length == 0 ? Lang.T("Enter a name.", "Bir ad yaz.") : null) ? box.Text : null;
        }

        // ok boşsa yalnızca bilgi verir. check hata metni döndürürse pencere açık kalır.
        bool Ask(string title, string text, UIElement input, string ok, Func<string> check, string no = null)
        {
            var error = new TextBlock { Foreground = Ui.Color("#FF7A6B"), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            var panel = new StackPanel { Margin = new Thickness(18) };
            panel.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (text != null) panel.Children.Add(new TextBlock { Text = text, Foreground = Ui.Color("#C9C9CE"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, input == null ? 0 : 14) });
            else panel.Children.Add(new Border { Height = 8 });
            if (input != null) panel.Children.Add(input);
            panel.Children.Add(error); panel.Children.Add(buttons);
            var w = new Window
            {
                Title = title, Content = panel, Width = 330, SizeToContent = SizeToContent.Height, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, Topmost = true, Background = Ui.Color("#1D1E25"), Foreground = Window.Foreground, FontFamily = Window.FontFamily, FontSize = 13, UseLayoutRounding = true
            };
            TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
            w.Resources.MergedDictionaries.Add(Window.Resources);
            if (Window.IsVisible) { w.Owner = Window; w.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            w.SourceInitialized += delegate { Native.RoundCorners(new WindowInteropHelper(w).Handle); };
            buttons.Children.Add(new Button { Content = no ?? (ok == null ? Lang.T("OK", "Tamam") : Lang.T("Cancel", "Vazgeç")), IsCancel = true, IsDefault = ok == null, MinWidth = 78 });
            if (ok != null)
            {
                // Silme gibi girdisiz onaylarda Enter yanlışlıkla onaylamasın.
                var yes = new Button { Content = ok, IsDefault = input != null, MinWidth = 78, Margin = new Thickness(8, 0, 0, 0), Style = (Style)Window.FindResource("Primary") };
                yes.Click += delegate
                {
                    string problem = check == null ? null : check();
                    if (problem == null) { w.DialogResult = true; return; }
                    error.Text = problem; error.Visibility = Visibility.Visible;
                };
                buttons.Children.Add(yes);
            }
            modal = true;
            try { return w.ShowDialog() == true; }
            finally { modal = false; if (Window.IsVisible) Window.Activate(); }
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            // Alt bara sabitlenen profil düğmesi: yalnızca o profili aç.
            if (args.Length == 2 && args[0] == "--ac")
            {
                try
                {
                    var s = Store.Default();
                    Lang.Use(s.Setting("dil"));
                    var p = s.List().FirstOrDefault(x => x.Id == args[1]);
                    if (p == null) throw new InvalidOperationException(Lang.T("This profile no longer exists.", "Bu profil artık yok."));
                    if (p.Locked && !Store.IsRunning(p)) new MainView(s).Open(p.Id); // PIN sorulur
                    else s.Open(p);
                }
                catch (Exception e) { MessageBox.Show(e.Message, "Multi Profile for Claude", MessageBoxButton.OK, MessageBoxImage.Warning); }
                return;
            }
            string arg = args.Length == 1 ? args[0] : "";
            if (!Package.Active && (arg == "--kur" || arg == "--kaldir")) // mağaza sürümünü Windows kurar ve kaldırır
            {
                try { if (arg == "--kur") Setup.Default().Install(); else Uninstall(); }
                catch (Exception e) { MessageBox.Show(e.Message, Setup.AppName, MessageBoxButton.OK, MessageBoxImage.Error); Environment.ExitCode = 1; }
                return;
            }
            bool quiet = arg == "--gizli" || Package.StartedWithWindows; // Windows başlarken: panel açılmadan yalnızca simge
            bool first;
            using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "ClaudeProfilleri.Cik"))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "ClaudeProfilleri.Goster"))
            using (new Mutex(true, "ClaudeProfilleri.TekPencere", out first))
            {
                if (!first && quiet) return;
                if (!first) { Native.AllowSetForegroundWindow(-1); show.Set(); return; } // çalışan panel açılır
                try
                {
                    // Dosya adı 2.2'de değişti; eskisi kalmasın.
                    if (!Package.Active) try { System.IO.File.Delete(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "ClaudeProfilleri.exe")); } catch (Exception) { }
                    if (!Package.Active) try { System.IO.File.Delete(Assembly.GetExecutingAssembly().Location + ".eski"); } catch (Exception) { }
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    var store = Store.Default();
                    var view = new MainView(store);
                    Action<MainView> rebuild = null;
                    rebuild = old => { view = new MainView(store, old.Close()) { Rebuild = rebuild }; view.Start(); view.Show(); };
                    view.Rebuild = rebuild;
                    app.Startup += delegate { view.Start(); if (quiet) view.OpenAtStart(); else view.Show(); };
                    app.SessionEnding += delegate { view.Exit(); };
                    var wait = ThreadPool.RegisterWaitForSingleObject(show, delegate { app.Dispatcher.BeginInvoke(new Action(() => view.Show())); }, null, -1, false);
                    var waitQuit = ThreadPool.RegisterWaitForSingleObject(quit, delegate { app.Dispatcher.BeginInvoke(new Action(() => view.Exit())); }, null, -1, true);
                    app.Run();
                    wait.Unregister(null);
                    waitQuit.Unregister(null);
                }
                catch (Exception e) { MessageBox.Show(Lang.T("The app could not start:\n", "Uygulama açılamadı:\n") + e.Message, "Multi Profile for Claude", MessageBoxButton.OK, MessageBoxImage.Error); }
            }
        }

        static void Uninstall()
        {
            if (MessageBox.Show(Lang.T("Uninstall Multi Profile for Claude?\n\nYour Claude apps, profiles and sign-ins are kept.", "Multi Profile for Claude kaldırılsın mı?\n\nClaude uygulamaları, profiller ve oturumlar silinmez."), Setup.AppName,
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            EventWaitHandle quit;
            if (EventWaitHandle.TryOpenExisting("ClaudeProfilleri.Cik", out quit)) using (quit) quit.Set();
            var setup = Setup.Default();
            setup.Uninstall();
            setup.DeleteProgramAfterExit();
        }
    }
}
