using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClaudeProfilleri
{
    public static class Tests
    {
        static int failed;
        static void Check(string what, bool ok) { Console.WriteLine((ok ? "OK    " : "HATA  ") + what); if (!ok) failed++; }
        static bool Throws(Action a) { try { a(); return false; } catch (InvalidOperationException) { return true; } }

        static System.Windows.Controls.Button FindButton(DependencyObject o, string tag, Row row)
        {
            var b = o as System.Windows.Controls.Button;
            if (b != null && b.Tag as string == tag && b.DataContext == row) return b;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            {
                var found = FindButton(VisualTreeHelper.GetChild(o, i), tag, row);
                if (found != null) return found;
            }
            return null;
        }

        static void Shot(MainView view, string file, bool close = true)
        {
            var w = view.Window;
            w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -5000; w.Top = 0;
            w.Show(); w.UpdateLayout();
            var frame = new System.Windows.Threading.DispatcherFrame();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(0.2) };
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            var bmp = new RenderTargetBitmap((int)w.ActualWidth, (int)w.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(w);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(file)) enc.Save(f);
            if (close) w.Close();
        }

        [STAThread]
        public static int Main(string[] args)
        {
            // args[0]: geçici klasör, args[1]: sahte claude.exe, args[2]: ekran görüntüsü
            string tmp = args[0], root = Path.Combine(tmp, "ClaudeProfiles"), data = Path.Combine(tmp, "data");
            var app = new InstalledApp { PackageName = "Claude", FamilyName = "Claude_test", Version = new Version(1, 0), Exe = args[1] };
            Func<List<InstalledApp>> apps = () => new List<InstalledApp> { app };
            var s = new Store(root, data, apps);
            Check("dil Windows'tan geliyor", Lang.Turkish == (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr"));
            Lang.Turkish = true;

            Check("kurulu uygulama listede", s.List().Count == 1 && s.List()[0].BuiltIn);
            var a = s.Add("Işıl Çağrı");
            Check("Türkçe isim klasöre çevrildi: " + a.Id, a.Id == "isil-cagri");
            Check("aynı isim reddedildi", Throws(() => s.Add("Işıl Çağrı")));
            Check("boş isim reddedildi", Throws(() => s.Add("  ")));
            Check("..\\ kaçışı engellendi", Store.Slug("..\\..\\x") == "x");
            Check("ayrılmış ad", Store.Slug("CON") == "con-profil" && Store.Slug("Proje Code") == "proje-code-profil");
            Check("aynı klasör adı çakışmıyor", s.Add("Isil Cagri").Id == "isil-cagri-2");
            s.Rename(a, "Tasarım");
            Check("isim kalıcı", new Store(root, data, apps).List().Any(p => p.Name == "Tasarım" && p.Id == a.Id));
            Directory.CreateDirectory(Path.Combine(root, "eski"));
            Check("komutla açılmış eski profil bulundu", s.List().Any(p => p.Id == "eski"));

            // Kayıtlar gerçek yerlerine değil, geçici bir anahtar ve klasöre yazılır.
            string testKey = @"Software\ClaudeProfilleriTest-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var reg = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(testKey))
                {
                    string self = System.Reflection.Assembly.GetExecutingAssembly().Location, start = Path.Combine(tmp, "Baslat", "x.lnk"), other = Path.Combine(tmp, "baska.lnk");
                    var setup = new Setup(reg, self, start, other);
                    Func<string, string, object> val = (k, v) => { using (var r = reg.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\" + k)) return r == null ? null : r.GetValue(v); };
                    using (var r = reg.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) r.SetValue("Baska", "dokunma");
                    setup.Install();
                    Check("başlangıca sessiz eklendi", (string)val("Run", Setup.Key) == "\"" + self + "\" --gizli");
                    Check("yüklü uygulamalarda", (string)val(@"Uninstall\" + Setup.Key, "DisplayName") == Setup.AppName && (string)val(@"Uninstall\" + Setup.Key, "Publisher") == "Kodpen");
                    Check("Başlat menüsü kısayolu", string.Equals(Setup.Target(start), self, StringComparison.OrdinalIgnoreCase));
                    Check("başlangıç ayarı açık okunuyor", setup.AtStartup(null) == Startup.On);
                    using (var r = reg.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run")) r.SetValue(Setup.Key, new byte[] { 3, 0, 0, 0 });
                    Check("Görev Yöneticisi'nde kapatılmışsa zorlanmıyor", setup.AtStartup(true) == Startup.Blocked);
                    using (var r = reg.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run")) r.SetValue(Setup.Key, new byte[] { 2, 0, 0, 0 });
                    Check("başlangıç kapatılıyor", setup.AtStartup(false) == Startup.Off && val("Run", Setup.Key) == null);
                    setup.Install();
                    Check("güncelleme kapatılan başlangıcı açmıyor", val("Run", Setup.Key) == null);
                    Check("başlangıç yeniden açılıyor", setup.AtStartup(true) == Startup.On);
                    Setup.Shortcut(other, args[1]);
                    setup.Uninstall();
                    Check("kaldırınca kayıtlar gitti", val("Run", Setup.Key) == null && val(@"Uninstall\" + Setup.Key, "DisplayName") == null && !File.Exists(start));
                    Check("başka kayıt ve kısayola dokunulmadı", (string)val("Run", "Baska") == "dokunma" && File.Exists(other));
                    Check("kaldırınca profiller duruyor", Directory.Exists(a.DataDir));

                    // Kurulum programı
                    string home = Path.Combine(tmp, "Kurulum", "Uygulama"), appExe = Path.Combine(home, Setup.AppName + ".exe");
                    Check("ilk kurulum kendi klasörüne", Installer.Folder(reg, home) == home);
                    using (var f = File.OpenRead(self)) Installer.Place(f, home);
                    Check("dosya aynen kondu", File.ReadAllBytes(appExe).SequenceEqual(File.ReadAllBytes(self)) && Directory.GetFiles(home).Length == 1);
                    var fresh = new Setup(reg, appExe, start); fresh.Install(); fresh.AtStartup(false);
                    Check("kurulunca kayıtlı, başlangıç kapalı", (string)val(@"Uninstall\" + Setup.Key, "InstallLocation") == home && val("Run", Setup.Key) == null && string.Equals(Setup.Target(start), appExe, StringComparison.OrdinalIgnoreCase));
                    Check("güncelleme aynı yere", Installer.Folder(reg, tmp) == home);
                    using (var f = new MemoryStream(new byte[] { 1, 2, 3 })) Installer.Place(f, home);
                    Check("üstüne yazıldı, artık kalmadı", File.ReadAllBytes(appExe).Length == 3 && Directory.GetFiles(home).Length == 1);
                    File.Copy(args[1], appExe, true);
                    using (new FileStream(appExe, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                    using (var f = new MemoryStream(new byte[] { 4 })) Installer.Place(f, home);
                    Check("açıkken de güncellendi", File.ReadAllBytes(appExe).Length == 1);
                    fresh.Uninstall();

                    string qn = "MpcTest.Cik" + Guid.NewGuid().ToString("N"), mn = "MpcTest.Tek" + Guid.NewGuid().ToString("N");
                    Check("açık uygulama yoksa beklemiyor", Installer.Quit(qn, mn, 0));
                    using (var ready = new System.Threading.ManualResetEvent(false))
                    {
                        var running = new System.Threading.Thread(() =>
                        {
                            using (var exit = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, qn))
                            using (new System.Threading.Mutex(false, mn)) { ready.Set(); exit.WaitOne(5000); System.Threading.Thread.Sleep(300); }
                        });
                        running.Start(); ready.WaitOne();
                        Check("açık uygulama kapanınca devam", Installer.Quit(qn, mn, 4000));
                        running.Join();
                    }
                    foreach (bool turkish in new[] { true, false })
                    {
                        Lang.Turkish = turkish;
                        var dlg = Installer.Dialog(@"C:\Ornek\Klasor", false, false);
                        Check("kurulum penceresi " + (turkish ? "Türkçe" : "İngilizce"), (string)((System.Windows.Controls.Button)dlg.FindName("Go")).Content == (turkish ? "Kur" : "Install"));
                        dlg.Close();
                    }
                    Lang.Turkish = true;
                }
            }
            finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(testKey, false); }

            Check("kapalı profil", !Store.IsRunning(a));
            using (new FileStream(Path.Combine(a.DataDir, "lockfile"), FileMode.Create, FileAccess.Write, FileShare.Read))
            {
                Check("açık profil algılandı", Store.IsRunning(a));
                Check("açık profil silinemiyor", Throws(() => s.Delete(a, d => Directory.Delete(d, true))));
            }
            Check("kurulu uygulama silinemiyor", Throws(() => s.Delete(s.List()[0], d => { throw new Exception("silinmemeli"); })));
            var bad = new Profile { Id = "..", Name = "x", DataDir = root };
            Check("kök dışına silme engellendi", Throws(() => s.Delete(bad, d => { throw new Exception("silinmemeli"); })));

            Environment.SetEnvironmentVariable("ANTHROPIC_BASE_URL", "sizmamali");
            Environment.SetEnvironmentVariable("CLAUDECODE", "1");
            s.Open(a).WaitForExit();
            var log = File.ReadAllLines(Path.Combine(a.CodeDir, "fake-log.txt"));
            Check("ayrı veri klasörüyle açıldı", log[0].Contains("--user-data-dir=" + a.DataDir));
            Check("ayrı Code klasörü verildi", log[1] == a.CodeDir);
            Check("üst oturum ayarları sızmadı", log[2] == "" && log[3] == "");

            var t0 = new DateTime(2026, 12, 30, 1, 50, 0);
            var menu = MenuUsage.Parse(new[] { "Uygulamayı göster", "Team planı", "5 saatlik sınır: %63 · sıfırlanma tarihi: 30 Ara 4:00", "Haftalık · tüm modeller: %76 · sıfırlanma tarihi: 4 Oca 22:00",
                "Haftalık · Fable: %17 · sıfırlanma tarihi: 4 Oca 22:00", "Usage credits · $5 of $10: 50% · resets Jan 1, 3:00 AM", "Az önce güncellendi", "Çık" }, t0);
            Check("menüden üç kota", menu.Lines.Count == 3 && menu.Lines[2].Label == "week · Fable" && menu.Lines[2].Percent == 17);
            Check("menü tarihi, yıl dönümü", menu.Lines[0].Reset == new DateTime(2026, 12, 30, 4, 0, 0) && menu.Lines[2].Reset == new DateTime(2027, 1, 4, 22, 0, 0));
            var en = MenuUsage.Parse(new[] { "5-hour limit: 0%", "Weekly · all models: 100% · resets Dec 30, 2:00\u202fAM", "Weekly · Fable: 75% · resets Jan 4, 10:00\u202fPM" }, t0);
            Check("İngilizce menü", en.Lines.Count == 3 && en.Lines[0].Note == Note.Unused && en.Lines[1].Label == "week" && en.Lines[2].Reset == new DateTime(2027, 1, 4, 22, 0, 0));
            Check("kotasız menü", MenuUsage.Parse(new[] { "Çık", "Usage unavailable" }, t0) == null);
            var older = new QuotaResult { At = t0.AddMinutes(-9), Lines = { new QuotaLine { Label = "week", Percent = 75 } } };
            var newer = new QuotaResult { At = t0.AddMinutes(9), Lines = { new QuotaLine { Label = "week", Percent = 80 } } };
            Check("yeni yüzde kazanıyor", Quota.Merge(older, menu, t0).Lines[1].Percent == 76 && Quota.Merge(newer, menu, t0.AddMinutes(9)).Lines[1].Percent == 80);
            Check("kesin tarih kullanılıyor", Quota.Merge(newer, menu, t0.AddMinutes(9)).Lines[1].Reset == new DateTime(2027, 1, 4, 22, 0, 0));
            Check("sıfırlanınca Fable gizleniyor", Quota.Merge(older, menu, new DateTime(2027, 1, 4, 22, 1, 0)).Lines.All(l => l.Label != "week · Fable"));
            s.SaveMenu(a, menu);
            var back = new Store(root, data, apps).LoadMenu(a);
            Check("okunan kota kalıcı", back.Lines.Count == 3 && back.At == t0 && back.Lines[2].Reset == menu.Lines[2].Reset);
            s.SaveMenu(a, null);
            File.WriteAllText(Path.Combine(root, ".kotalar.json"), "{\"" + a.Id + "\":[[\"5 saatlik\",\"0\",\"\",\"henüz kullanım yok\",\"2026-12-30 01:50:00\"],[\"Haftalık · Fable\",\"17\",\"2027-01-04 22:00:00\",\"\",\"2026-12-30 01:50:00\"]]}");
            back = s.LoadMenu(a);
            Check("önceki sürümün kotaları okunuyor", back.Lines[0].Label == "session" && back.Lines[0].Note == Note.Unused && back.Lines[1].Label == "week · Fable");
            s.SaveMenu(a, null);
            Check("silinen profilin kotası kalmıyor", s.LoadMenu(a) == null);
            var fableRow = new Row(a);
            fableRow.SetMenu(MenuUsage.Parse(new[] { "Haftalık · Fable: %17 · sıfırlanma tarihi: " + DateTime.Now.AddDays(3).ToString("d MMM H:mm", new System.Globalization.CultureInfo("tr-TR")) }, DateTime.Now));
            Check("kartta Fable", fableRow.Models.Count == 1 && fableRow.Models[0].Label == "Fable" && fableRow.Models[0].UsedText == "%17" && fableRow.Summary.Contains("Kullanılan: Fable %17"));

            // Lisans
            Check("plan adı menüden", Plans.FromMenu(new[] { "Uygulamayı göster", "Team planı", "Çık" }) == "Team" && Plans.FromMenu(new[] { "Show App", "Max plan", "Quit" }) == "Max" && Plans.FromMenu(new[] { "Uygulamayı göster", "Çık" }) == null);
            {
                string me = "11111111-2222-3333-4444-555555555555", baska = "99999999-2222-3333-4444-555555555555", hist0 = "{\"version\":2,\"samples\":[{\"t\":1,\"org\":\"o\",\"u\":";
                var lp = new Profile { Id = "lisans", Name = "L", DataDir = Path.Combine(tmp, "lisans"), CodeDir = Path.Combine(tmp, "lisans-c") };
                Directory.CreateDirectory(lp.CodeDir); Directory.CreateDirectory(lp.DataDir);
                Action<string, string, string> code = (acc, seat, tier) => File.WriteAllText(Plans.CodeConfig(lp), "{\"oauthAccount\":{\"accountUuid\":\"" + acc + "\",\"seatTier\":" + (seat == null ? "null" : "\"" + seat + "\"") + ",\"organizationRateLimitTier\":\"" + tier + "\"}}");
                string[] team = { "Uygulamayı göster", "Team planı", "Çık" }, bare = { "Uygulamayı göster", "Çık" };
                Func<string[], bool, string> read = (m, quota) => { var r = Plans.Read(lp, m.ToList(), quota); lp.Plan = r.Plan; lp.Seat = r.Seat; lp.SeatAccount = r.SeatAccount; return Plans.Text(lp); };
                Check("giriş yokken lisans söylenmiyor", read(bare, false) == "" && lp.Plan == null);
                Check("tür bilinmiyorsa yalnızca Team", read(team, true) == "Team");
                Directory.CreateDirectory(Path.Combine(lp.DataDir, "claude-code-sessions", me));
                code(me, "team_standard", "default_raven");
                Check("Team Standard", read(team, true) == "Team Standard");
                code(me, "team_tier_1", "default_raven");
                Check("Team Premium", read(team, true) == "Team Premium");
                code(baska, "team_standard", "default_raven");
                Check("başka hesabın türü kullanılmıyor", read(team, true) == "Team Premium");
                Directory.CreateDirectory(Path.Combine(lp.DataDir, "claude-code-sessions", "77777777-2222-3333-4444-555555555555"));
                Directory.SetLastWriteTimeUtc(Path.Combine(lp.DataDir, "claude-code-sessions", me), DateTime.UtcNow.AddDays(-1));
                Check("hesap değişince eski tür siliniyor", read(team, true) == "Team");
                Directory.Delete(Path.Combine(lp.DataDir, "claude-code-sessions", "77777777-2222-3333-4444-555555555555"));
                code(me, null, "default_claude_max_20x");
                Check("Max 20x", read(new[] { "Max plan" }, true) == "Max 20x" && read(team, true) == "Team");
                File.WriteAllText(Path.Combine(lp.DataDir, "plan-usage-history.json"), hist0 + "{\"fh\":3}}]}");
                Check("menü eksik okununca plan siliniyor değil", read(bare, false) == "Team");
                File.WriteAllText(Path.Combine(lp.DataDir, "plan-usage-history.json"), hist0 + "{}}]}");
                Check("lisans atanmamış", read(bare, false) == "Lisans yok" && new Row(lp).Verdict == "Lisans atanmamış" && new Row(lp).QuotaVisibility == Visibility.Collapsed);
                Check("lisans atanınca düzeliyor", read(team, true) == "Team");
                a.Plan = "Team"; a.Seat = "Premium"; a.SeatAccount = "11111111"; s.SavePlan(a);
                Check("lisans kalıcı", Plans.Text(new Store(root, data, apps).List().First(p => p.Id == a.Id)) == "Team Premium");
            }

            // Sıralama ve ayarlar
            {
                var os = new Store(Path.Combine(tmp, "sira"), data, apps);
                var p1 = os.Add("Bir"); var p2 = os.Add("İki");
                Func<string> order = () => string.Join(",", new Store(Path.Combine(tmp, "sira"), data, apps).List().Select(p => p.Name));
                os.Move(p2, -1);
                Check("yukarı taşındı ve hatırlandı", order() == "Claude,İki,Bir");
                os.Move(p2, -1); os.Move(p2, -1);
                Check("en üstte duruyor", order() == "İki,Claude,Bir" && os.List()[0].Number == 2);
                os.Move(p1, 1); os.Move(p2, 1);
                Check("aşağı taşındı", order() == "Claude,İki,Bir");
                os.Add("Üç");
                Check("yeni profil sona geliyor", order() == "Claude,İki,Bir,Üç");
                os.Delete(p2, d => Directory.Delete(d, true));
                Check("silinince sıra bozulmuyor", order() == "Claude,Bir,Üç");
                Check("ayar varsayılanları", os.Flag("azalinca", true) && !os.Flag("sabit", false) && os.Setting("dil") == null);
                os.SetFlag("azalinca", false); os.SetSetting("dil", "en");
                var again = new Store(Path.Combine(tmp, "sira"), data, apps);
                Check("ayarlar kalıcı", !again.Flag("azalinca", true) && again.Setting("dil") == "en" && again.List().Count == 3);
                Lang.Use("en"); bool e1 = !Lang.Turkish; Lang.Use("tr");
                Check("dil seçimi", e1 && Lang.Turkish);

                var sv = new MainView(os);
                Check("panel seçilen dilde", ((Overview)sv.Window.DataContext).Headline == "Profiles");
                var asked = new List<bool?>(); string lang = null;
                var sp = sv.SettingsPanel(w => { asked.Add(w); return w == true ? Startup.Blocked : Startup.Off; }, x => lang = x ?? "auto");
                var checks = sp.Children.OfType<System.Windows.Controls.CheckBox>().ToList();
                Action<int, bool> flip = (i, v) => { checks[i].IsChecked = v; checks[i].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); };
                flip(0, true);
                Check("engellenen başlangıç açık görünmüyor", asked.Count == 2 && asked[1] == true && checks[0].IsChecked == false && sp.Children[1].Visibility == Visibility.Visible);
                flip(1, true); flip(3, false); flip(4, true);
                Check("düğmeler anında kaydediyor", os.Flag("azalinca", false) && !os.Flag("adlar", true) && os.Flag("sabit", false));
                var radios = sp.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().Single().Children.Cast<System.Windows.Controls.RadioButton>().ToList();
                Check("dil düğmeleri", radios[1].IsChecked == true);
                radios[0].IsChecked = true;
                Check("otomatik dil seçiliyor", lang == "auto");
                sv.Close();
                Lang.Turkish = true;
            }

            // Bildirimler
            {
                var al = new Alerts(); var n0 = new DateTime(2026, 12, 30, 12, 0, 0);
                Func<int, int, DateTime, List<QuotaLine>> ls = (five, week, r5) => new List<QuotaLine> { new QuotaLine { Label = "session", Percent = five, Reset = r5 }, new QuotaLine { Label = "week", Percent = week, Reset = n0.AddDays(2) } };
                Func<List<QuotaLine>, DateTime, string> news = (l, t) => string.Join("|", al.Check("x", "Ali", l, t, true, true));
                Check("ilk görülen durum haber değil", news(ls(50, 95, n0.AddHours(1)), n0) == "");
                Check("5 saatlik azalınca haber", news(ls(92, 95, n0.AddHours(1)), n0) == "Ali: 5 saatlik kotası %92 doldu. Yenilenme: Çar 13:00");
                Check("aynı haber iki kez gelmiyor", news(ls(99, 95, n0.AddHours(1)), n0) == "");
                Check("bitince bir haber daha", news(ls(100, 95, n0.AddHours(1)), n0) == "Ali: 5 saatlik kotası bitti. Yenilenme: Çar 13:00" && news(ls(100, 95, n0.AddHours(1)), n0) == "");
                Check("haftalığı bitmişken 5 saatlik haberi yok", news(ls(0, 95, n0.AddHours(6)), n0.AddHours(1.1)) == "");
                Check("haftalık yenilenince haber", news(ls(0, 1, n0.AddHours(60)), n0.AddDays(2.1)) == "Ali: haftalık kotası yenilendi.");
                al = new Alerts(); news(ls(50, 5, n0.AddHours(1)), n0); news(ls(100, 5, n0.AddHours(1)), n0);
                Check("bilgi geçici yokken sessiz", news(new List<QuotaLine>(), n0) == "" && news(ls(100, 5, n0.AddHours(1)), n0) == "");
                Check("5 saatlik satır kalkınca haber", news(ls(0, 5, n0).Skip(1).ToList(), n0.AddHours(1.1)) == "Ali: 5 saatlik kotası yenilendi." && news(ls(2, 5, n0.AddHours(6)), n0.AddHours(1.2)) == "");
                Check("kapalı bildirim gelmiyor", al.Check("x", "A", ls(95, 5, n0.AddHours(9)), n0.AddHours(2), false, false).Count == 0);
            }

            // Başlık: kim müsait?
            Func<string, int, int, Row> person = (n, five, week) =>
            {
                var r = new Row(new Profile { Id = n, Name = n, DataDir = tmp });
                r.SetMenu(new QuotaResult { At = DateTime.Now, Lines = {
                    new QuotaLine { Label = "session", Percent = five, Reset = DateTime.Now.AddHours(2), At = DateTime.Now },
                    new QuotaLine { Label = "week", Percent = week, Reset = DateTime.Now.AddDays(week == 100 ? 1 : 3), At = DateTime.Now },
                    new QuotaLine { Label = "week · Fable", Percent = 100, Reset = DateTime.Now.AddDays(3), At = DateTime.Now } } });
                return r;
            };
            // Müsait profil önerisi
            {
                Row busy = person("Dolu", 95, 10), some = person("Yarım", 60, 10), free = person("Boş", 5, 10), locked = person("Kilitli", 1, 1), near = person("Sınırda", 92, 5);
                locked.Profile.Pin = "x:y";
                Check("en rahat profil öneriliyor, kilitli değil", MainView.Suggest(new[] { busy, some, free, locked, near }) == free);
                Check("kimse müsait değilse öneri yok", MainView.Suggest(new[] { busy, locked, near, new Row(new Profile { Id = "b", Name = "b", DataDir = tmp }) }) == null);
                Check("öneri metni", MainView.Offer(free) == "Boş müsait. Açmak için buna tıkla.");
            }

            // PIN, birlikte açma, küçük görünüm
            {
                string kr = Path.Combine(tmp, "kilit");
                var ks = new Store(kr, data, apps);
                ks.SetSetting("dil", "tr");
                var kp = ks.Add("Kilitli"); var kq = ks.Add("Öteki");
                Check("başta kilit yok", !kp.Locked);
                ks.SetPin(kp, "4821");
                Func<Profile> fresh = () => new Store(kr, data, apps).List().First(p => p.Id == kp.Id);
                Check("PIN hatırlanıyor, dosyada açık yazmıyor", fresh().Locked && !File.ReadAllText(Path.Combine(kr, "profiller.json")).Contains("4821"));
                Check("doğru ve yanlış PIN", Store.PinMatches(fresh(), "4821") && !Store.PinMatches(fresh(), "4822") && !Store.PinMatches(fresh(), "") && !Store.PinMatches(new Profile { Pin = "bozuk:!" }, "4821") && !Store.PinMatches(new Profile(), ""));
                ks.EndPin(kp, DateTime.Now.AddHours(24));
                Check("unutulan PIN hemen kalkmıyor", fresh().Locked && fresh().PinEnds > DateTime.Now.AddHours(23));
                ks.EndPin(kp, DateTime.Now.AddSeconds(-1));
                Check("süre dolunca kilit kalkıyor", !fresh().Locked);
                ks.SetPin(kp, "4821");
                Check("yeni PIN süreyi siliyor", fresh().Locked && fresh().PinEnds == null);

                Check("seçim yokken herkes", ks.Together().Count == 3);
                var kv = new MainView(ks);
                var chosen = new HashSet<string>(ks.Together().Select(p => p.Id)); System.Windows.Controls.CheckBox atStart;
                var state = Startup.Off;
                var tp = kv.TogetherPanel(chosen, w => { if (w == true) state = Startup.On; return state; }, out atStart);
                var boxes = tp.Children.OfType<System.Windows.Controls.CheckBox>().ToList();
                Action<System.Windows.Controls.CheckBox, bool> flick = (c, v) => { c.IsChecked = v; c.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); };
                Check("her profile bir düğme", boxes.Count == 4 && boxes.Take(3).All(b => b.IsChecked == true) && atStart.IsChecked == false);
                flick(boxes[0], false);
                Check("seçim kaydediliyor", new Store(kr, data, apps).Together().Select(p => p.Id).SequenceEqual(new[] { kp.Id, kq.Id }));
                flick(atStart, true);
                Check("Windows'la açma, uygulamayı da başlangıca ekliyor", state == Startup.On && ks.Flag("birlikteacilis", false));
                Action<double> pump = sec => { var f = new System.Windows.Threading.DispatcherFrame(); var tm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(sec) }; tm.Tick += delegate { tm.Stop(); f.Continue = false; }; tm.Start(); System.Windows.Threading.Dispatcher.PushFrame(f); };
                Func<Profile, bool> started = p => File.Exists(Path.Combine(p.CodeDir, "fake-log.txt"));
                kv.OpenAtStart(); pump(2.5);
                Check("Windows'la açılınca kilitli profil atlanıyor", !started(kp) && started(kq));
                File.Delete(Path.Combine(kq.CodeDir, "fake-log.txt"));
                kv.Launch(new[] { kp, kq }, 0.3); pump(2.5);
                Check("birlikte açma ikisini de açıyor", started(kp) && started(kq));
                Directory.CreateDirectory(kq.DataDir);
                File.Delete(Path.Combine(kq.CodeDir, "fake-log.txt"));
                using (new FileStream(Path.Combine(kq.DataDir, "lockfile"), FileMode.Create, FileAccess.ReadWrite, FileShare.None)) { kv.Launch(new[] { kq }, 0.1); pump(1); }
                Check("açık olan yeniden açılmıyor", !started(kq));

                var kr0 = kv.Rows.First(r => r.Profile.Id == kp.Id);
                Check("kilit kartta görünüyor", kr0.LockVisibility == Visibility.Visible && kr0.Detail.Contains("PIN ile kilitli"));
                Check("geniş görünüm başlangıçta", kr0.FullVisibility == Visibility.Visible && kr0.CompactVisibility == Visibility.Collapsed);
                Shot(kv, args[2].Replace(".png", "-genis.png"));
                double tall = kv.Window.ActualHeight;
                ks.SetFlag("kucuk", true);
                var kc = new MainView(ks);
                kc.Rows[1].SetPlan(new Profile { Plan = Plans.None });
                Shot(kc, args[2].Replace(".png", "-kucuk.png"));
                Check("küçük görünüm yarıdan kısa", kc.Rows[0].FullVisibility == Visibility.Collapsed && kc.Window.ActualHeight < tall / 2);
                ks.Delete(kp, d => Directory.Delete(d, true));
                Check("silinen profilden iz kalmıyor", !File.ReadAllText(Path.Combine(kr, "profiller.json")).Contains(kp.Id));
            }

            // Pencereleri dizme
            {
                var area = new System.Drawing.Rectangle(100, 50, 1920, 1040);
                for (int n = 1; n <= 7; n++)
                {
                    var cells = Tiles.Layout(area, n, 500);
                    bool clash = cells.Any(x => cells.Any(y => x != y && x.IntersectsWith(y)));
                    Check(n + " pencere alanı boşluksuz dolduruyor", cells.Count == n && !clash && cells.Sum(c => (long)c.Width * c.Height) == (long)area.Width * area.Height && cells.All(c => area.Contains(c)));
                }
                Check("üç pencere yan yana", Tiles.Layout(area, 3, 500).All(c => c.Width == 640 && c.Height == 1040));
                Check("dar ekranda ikişerli", Tiles.Layout(area, 3, 700).Select(c => c.Width).SequenceEqual(new[] { 960, 960, 1920 }) && Tiles.Layout(area, 2, 5000).All(c => c.Width == 1920));
                var ws = Enumerable.Range(0, 3).Select(i => new Window { Title = "deneme " + i, Left = -9000 + i * 50, Top = 100, Width = 500, Height = 400, MinWidth = 300, ShowActivated = false, ShowInTaskbar = false }).ToList();
                foreach (var w in ws) w.Show();
                var hs = ws.Select(w => new System.Windows.Interop.WindowInteropHelper(w).Handle).ToList();
                Check("en küçük genişlik okunuyor", Tiles.MinWidth(hs[0]) >= 300);
                var off = new System.Drawing.Rectangle(-9000, 0, 1500, 900);
                var th = System.Threading.Tasks.Task.Run(() => Tiles.Arrange(hs, off));
                var fr = new System.Windows.Threading.DispatcherFrame(); var tk = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; tk.Tick += delegate { tk.Stop(); fr.Continue = false; }; tk.Start(); System.Windows.Threading.Dispatcher.PushFrame(fr);
                double dpi = PresentationSource.FromVisual(ws[0]).CompositionTarget.TransformToDevice.M11;
                Check("gerçek pencereler dizildi: " + string.Join(" ", ws.Select(w => Math.Round(w.Left * dpi) + "," + Math.Round(w.ActualWidth * dpi) + "x" + Math.Round(w.ActualHeight * dpi))),
                    th.IsCompleted && ws.Select((w, i) => Math.Abs(w.Left * dpi + 9000 - i * 500) < 15 && Math.Abs(w.ActualWidth * dpi - 500) < 30).All(x => x));
                foreach (var w in ws) w.Close();
            }

            // Kısayol tuşları
            {
                using (var h1x = new Hotkeys(i => { }, 0x400F)) using (var h2x = new Hotkeys(i => { }, 0x400F))
                {
                    h1x.Set(2); h2x.Set(3);
                    Check("tuşlar ayrıldı, dolu olan atlandı", h1x.Has(0) && h1x.Has(1) && !h2x.Has(0) && !h2x.Has(1) && h2x.Has(2));
                    h1x.Set(0);
                    h2x.Set(0); h2x.Set(20);
                    Check("tuşlar bırakılıyor, en çok 9", h2x.Has(0) && !h2x.Has(9));
                }
                Check("tuş adı", Hotkeys.Name(0) == "Ctrl+Alt+F1");
            }

            var view2 = new Overview();
            Row pa = person("Ali", 65, 76), pe = person("Can", 0, 100), pj = person("Deniz", 40, 99);
            view2.Update(new[] { pa, pe, pj });
            Check("başlık: en çok kotası kalan", view2.Headline == "Profiller" && view2.Subline == "En çok kotası kalan: Ali");
            Check("dolu Fable profili kapatmıyor", pa.Free && pa.Verdict == "Kotası azalıyor");
            Check("sınırdaki profil", !pj.Free && pj.Verdict == "Haftalık kotası bitmek üzere" && pe.Verdict == "Haftalık kotası bitti" && person("X", 100, 5).Verdict == "5 saatlik kotası bitti" && person("Y", 1, 5).Verdict == "Kullanılabilir");
            Check("5 saatlik ve küçük haftalık", pa.Session.UsedText == "%65" && pa.Session.When.Contains("sonra yenilenir (") && pa.Week.UsedText == "%76" && pa.Week.When == Lang.Day(DateTime.Now.AddDays(3)) + " " + Lang.Time(pa.Lines[1].Reset.Value));
            Check("biten kota dolu ve kırmızı", pe.Week.Used == 100 && ((SolidColorBrush)pe.Week.BarBrush).Color == ((SolidColorBrush)Ui.Color(Row.Alarm)).Color && ((SolidColorBrush)pe.Session.BarBrush).Color == ((SolidColorBrush)Ui.Color("#4CC38A")).Color);
            view2.Update(new[] { pe, pj });
            Check("başlık: herkes sınırda", view2.Subline.StartsWith("Şu an kimsede yer yok. İlk açılacak: Can"));
            view2.Update(new Row[0]);
            Check("bilgi yokken alt yazı yok", view2.SublineVisibility == Visibility.Collapsed);

            // İngilizce
            Lang.Turkish = false;
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("en-US");
            view2.Update(new[] { pe, pj });
            Check("İngilizce başlık", view2.Headline == "Profiles" && view2.Subline == "Everyone is out right now. First to refill: Can, in 1 day");
            Check("İngilizce kart", pa.Week.UsedText == "76%" && pa.Verdict == "Running low" && pa.Session.Label == "5-hour" && pa.Session.When.StartsWith("Resets in 2 h") && pa.Summary == "Ali  ·  Used: 5-hour 65%, Weekly 76%, Fable 100%");
            var enLine = new QuotaLine { Label = "week", Reset = new DateTime(2027, 1, 4, 22, 0, 0) };
            Check("İngilizce tarih, 12 saat", Row.ResetText(enLine, new DateTime(2026, 12, 30, 1, 30, 0)) == "Mon, Jan 4 10:00 PM  ·  in 5 days 20 hours");
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("en-GB");
            Check("İngilizce tarih, 24 saat", Row.ResetText(enLine, new DateTime(2027, 1, 4, 20, 59, 0)) == "Mon, Jan 4 22:00  ·  in 1 hour 1 min");
            var turkishOnly = new System.Text.RegularExpressions.Regex("[çğışöüÇĞİŞÖÜ]");
            foreach (var r in new[] { pa, pe, pj, new Row(new Profile { Id = "n", Name = "n", DataDir = tmp }) })
                Check("İngilizcede Türkçe kalmamış: " + r.Name, !turkishOnly.IsMatch(r.Detail + r.Verdict + r.ButtonName + r.MoreName + r.ExpandName + string.Concat(r.Models.Concat(new[] { r.Session, r.Week }).Select(z => z.Label + z.When + z.Note))));
            Check("İngilizce pencere metinleri", Lang.Fill("a=\"[[Quit|Çık]]\"") == "a=\"Quit\"");
            Lang.Turkish = true;
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");

            Check("kota dosyası yoksa bilgi yok", Quota.Read(a, DateTime.UtcNow) == null);
            var utc = DateTime.UtcNow;
            Func<double, string> ms = h => ((long)(utc.AddHours(-h) - new DateTime(1970, 1, 1)).TotalMilliseconds).ToString();
            string usage = Path.Combine(a.DataDir, "plan-usage-history.json");
            Action<double> write = h => File.WriteAllText(usage, "{\"version\":2,\"samples\":[{\"t\":" + ms(h) + ",\"org\":\"x\",\"u\":{\"fh\":51,\"sd\":74.4,\"sn\":93,\"yeni\":5}},{\"t\":" + ms(h + 1) + ",\"org\":\"y\",\"u\":{\"fh\":1,\"sd\":2}}]}");
            write(6);
            Check("5 saatten eski yüzde gizleniyor", Quota.Read(a, utc).Lines.All(l => l.Label != "session") && Quota.Read(a, utc).Lines.Count == 2);
            write(200);
            Check("haftadan eski yüzde gizleniyor", Quota.Read(a, utc).Lines.Count == 0);
            write(0.1);
            var q = Quota.Read(a, utc);
            Check("en yeni örnek okundu", q.Lines.Count == 3 && q.Lines[0].Label == "session" && q.Lines[0].Percent == 51 && q.Lines[1].Percent == 74.4);
            Check("her profil kendi kotasını okuyor", Quota.Read(s.List().First(p => p.Id == "eski"), utc) == null);
            foreach (var broken in new[] { "", "{", "[]", "{\"samples\":3}", "{\"samples\":[{\"t\":\"x\",\"u\":{}}]}" })
            {
                File.WriteAllText(usage, broken);
                Check("bozuk dosya sorun çıkarmıyor: " + broken, Quota.Read(a, utc) == null);
            }
            write(0.1);
            using (new FileStream(usage, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
                Check("Claude yazarken de okunuyor", Quota.Read(a, utc) != null);

            // Sıfırlanma: gerçek geçmişteki 22:49=%90 -> 23:04=%4 düşüşü, bilinen sıfırlanma 04:00
            Func<DateTime, double, string> smp = (when, fh) => "{\"t\":" + ((long)(when.ToUniversalTime() - new DateTime(1970, 1, 1)).TotalMilliseconds) + ",\"u\":{\"fh\":" + fh + ",\"sd\":74}}";
            Action<string[]> hist = x => File.WriteAllText(usage, "{\"version\":2,\"samples\":[" + string.Join(",", x) + "]}");
            var d0 = new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Local);
            var now0 = d0.AddHours(25.3).ToUniversalTime();
            hist(new[] { smp(d0.AddMinutes(22 * 60 + 49), 90), smp(d0.AddMinutes(23 * 60 + 4), 4), smp(d0.AddMinutes(25 * 60 + 4), 51) });
            var h1 = Quota.Read(a, now0);
            Check("5 saatlik sıfırlanma 04:00", h1.Lines[0].Reset == d0.AddHours(28));
            Check("5 saatlik kalan zaman", Row.ResetText(h1.Lines[0], d0.AddHours(25).AddMinutes(19)) == "~04:00  ·  2 saat 41 dk sonra");
            Check("haftalık gün girilmeden uydurulmuyor", h1.Lines[1].Reset == null && h1.Lines[1].Note == Note.NoDay);
            hist(new[] { smp(d0.AddHours(20), 90), smp(d0.AddHours(23), 4) });
            Check("kayıt arası uzunsa tahmin yok", Quota.Read(a, d0.AddHours(24).ToUniversalTime()).Lines[0].Reset == null);
            hist(new[] { smp(d0.AddHours(23), 39) });
            Check("tek kayıtta tahmin yok", Quota.Read(a, d0.AddHours(24).ToUniversalTime()).Lines[0].Reset == null);
            hist(new[] { smp(d0.AddHours(23), 0) });
            Check("kullanım yokken", Quota.Read(a, d0.AddHours(24).ToUniversalTime()).Lines[0].Note == Note.Unused);
            hist(new[] { smp(d0.AddMinutes(22 * 60 + 49), 90), smp(d0.AddMinutes(23 * 60 + 4), 4) });
            Check("sıfırlanan pencerenin yüzdesi gizleniyor", Quota.Read(a, d0.AddHours(28.02).ToUniversalTime()).Lines.All(l => l.Label != "session"));

            Check("saat doğrulaması", WeeklyReset.Parse("1 24:00") == null && WeeklyReset.Parse("1 ") == null && WeeklyReset.Parse("1 9.05").ToString() == "1 09:05");
            var mon = WeeklyReset.Parse("1 22:00");
            Check("haftalık: 4 Ocak 22:00", mon.Next(d0.AddHours(25)) == new DateTime(2027, 1, 4, 22, 0, 0));
            Check("sıfırlanma anında sonraki haftaya geçiyor", mon.Next(new DateTime(2027, 1, 4, 22, 0, 0)) == new DateTime(2027, 1, 11, 22, 0, 0) && mon.Next(new DateTime(2027, 1, 4, 21, 59, 0)).Day == 4);
            s.SetWeekly(a, mon);
            var a2 = new Store(root, data, apps).List().First(p => p.Id == a.Id);
            Check("haftalık gün kalıcı, isim duruyor", a2.Weekly.ToString() == "1 22:00" && a2.Name == "Tasarım");
            hist(new[] { smp(d0.AddHours(25), 51) });
            var h2 = Quota.Read(a, now0);
            Check("haftalık kalan zaman", Row.ResetText(h2.Lines[1], d0.AddHours(25.5)) == "4 Oca Pzt 22:00  ·  5 gün 20 saat sonra");
            Check("haftalık sıfırlanınca eski yüzde gizleniyor", Quota.Read(a, new DateTime(2027, 1, 4, 23, 0, 0).ToUniversalTime()).Lines.Count == 0);
            write(0.1);

            // Saatin yanındaki simgeler
            var badges = s.List().Select((p, i) => new Badge { Profile = p, Letter = Badge.LetterFor(p.Name), Color = Badge.ColorFor(i), Tip = p.Name }).ToList();
            string exe = @"C:\Program Files\WindowsApps\Claude_20.1.0.0_x64__test\app\claude.exe";
            Func<string, string> who = cmd => { var b = TrayLabels.Identify(exe, cmd, badges); return b == null ? null : b.Profile.Id; };
            Check("kurulu uygulamanın simgesi tanındı", who("\"" + exe + "\"") == "Claude_test");
            Check("profilin simgesi tanındı", who("\"" + exe + "\" --user-data-dir=\"" + a.DataDir + "\"") == a.Id && who("\"" + exe + "\" \"--user-data-dir=" + a.DataDir + "\"") == a.Id && who(exe + " --user-data-dir=" + a.DataDir.ToUpperInvariant() + " --x") == a.Id);
            Check("tanınmayan klasöre ad verilmiyor", who("\"" + exe + "\" --user-data-dir=\"C:\\baska\"") == null && TrayLabels.Identify(@"C:\Baska\app.exe", "app.exe", badges) == null);
            Check("Türkçe baş harf", Badge.LetterFor(" işler") == "İ" && Badge.LetterFor("ılgaz") == "I" && Badge.LetterFor("--") == "C");
using (var bm = badges[1].Picture(32)) Check("harfli simge çizildi", bm.Width == 32 && bm.GetPixel(16, 2).A > 200);
            using (var ms2 = new MemoryStream(badges[1].Ico())) using (var ic = new System.Drawing.Icon(ms2, 48, 48)) Check("simge dosyası geçerli", ic.Width == 48);
            Check("başlığa ad ekleniyor", TrayLabels.TitleFor("Sohbet — Claude", null, "Deniz") == "Deniz · Sohbet — Claude");
            Check("ad iki kez eklenmiyor", TrayLabels.TitleFor("Deniz · Sohbet", "Deniz · ", "Deniz") == "Deniz · Sohbet");
            Check("yeniden adlandırınca eski ad kalkıyor", TrayLabels.TitleFor("Deniz · Sohbet", "Deniz · ", "Ayşe") == "Ayşe · Sohbet");

            // Arayüz
            s.SetSetting("dil", "tr");
            var view = new MainView(s);
            Check("kota kartta görünüyor", view.Rows.First(r => r.Profile.Id == a.Id).Lines.Count == 3);
            var rowA = view.Rows.First(r => r.Profile.Id == a.Id);
            Check("kartta 5 saatlik", rowA.Session.UsedText == "%51");
            Check("kartta haftalık ve sıfırlanma", rowA.Week.UsedText == "%74" && rowA.Week.When == "Pzt 22:00");
            Directory.CreateDirectory(a.OldQuotaDir);
            // Haftalık satırındaki ok: yalnızca kendi kartını açar ve hatırlanır
            var first = view.Rows[0];
            Check("Fable yoksa ok da yok", first.HasModels || first.ArrowVisibility == Visibility.Collapsed);
            fableRow.Profile.Expanded = false;
            Check("ok kapalıyken Fable gizli", fableRow.ArrowVisibility == Visibility.Visible && fableRow.ModelsVisibility == Visibility.Collapsed && fableRow.ExpandName.EndsWith("Fable kotasını göster"));
            Shot(view, args[2], false);
            FindButton(view.Window, "expand", rowA).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var saved = new Store(root, data, apps).List();
            Check("ok kartı açıyor ve hatırlanıyor", rowA.Profile.Expanded && saved.Single(p => p.Id == rowA.Profile.Id).Expanded && saved.Count(p => p.Expanded) == 1);
            Shot(view, args[2]);

            // Kalabalık panel, İngilizce
            Lang.Turkish = false;
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("en-US");
            foreach (int count in new[] { 6, 9 })
            {
                string many = Path.Combine(tmp, "cok" + count);
                var store = new Store(many, data, apps);
                store.SetSetting("dil", "en");
                for (int i = 1; i < count; i++)
                {
                    var p = store.Add(new[] { "Alice", "Bob", "Carol", "Dave", "Erin", "Frank", "Grace", "Heidi" }[i - 1]);
                    store.SaveMenu(p, MenuUsage.Parse(new[] { "5-hour limit: " + i * 7 + "% · resets " + DateTime.Now.AddHours(3).ToString("MMM d, h:mm tt", new System.Globalization.CultureInfo("en-US")),
                        "Weekly · all models: " + (i * 23 % 101) + "% · resets " + DateTime.Now.AddDays(4).ToString("MMM d, h:mm tt", new System.Globalization.CultureInfo("en-US")), "Weekly · Fable: " + i * 9 + "%" }, DateTime.Now));
                }
                var crowd = new MainView(store);
                ((System.Windows.Controls.ScrollViewer)crowd.Window.FindName("Scroll")).MaxHeight = 760;
                Shot(crowd, args[2].Replace(".png", count + ".png"));
                Check(count + " profil listede", crowd.Rows.Count == count);

            }
            // Claude kurulu değil
            var installed = new List<InstalledApp>();
            var emptyStore = new Store(Path.Combine(tmp, "bos"), data, () => installed);
            foreach (bool turkish in new[] { false, true })
            {
                emptyStore.SetSetting("dil", turkish ? "tr" : "en");
                var none = new MainView(emptyStore);
                var head = (Overview)none.Window.DataContext;
                Check("Claude yoksa indirmeye yönlendiriyor", head.Headline == (turkish ? "Claude kurulu değil" : "Claude isn't installed") && head.MissingVisibility == Visibility.Visible && head.ProfilesVisibility == Visibility.Collapsed);
                Shot(none, args[2].Replace(".png", turkish ? "-yok-tr.png" : "-yok-en.png"));
                installed.Add(app);
                none.CheckInstalled();
                Check("Claude kurulunca profiller geliyor", !head.Missing && none.Rows.Count == 1 && head.ProfilesVisibility == Visibility.Visible);
                installed.Clear();
                none.CheckInstalled();
                Check("Claude kaldırılınca indirme ekranı dönüyor", head.Missing);
            }

            s.Delete(a, d => Directory.Delete(d, true));
            Check("silinince üç klasör de gitti", !Directory.Exists(a.DataDir) && !Directory.Exists(a.CodeDir) && !Directory.Exists(a.OldQuotaDir));
            Check("silinen profilin günü de silindi", !File.ReadAllText(Path.Combine(root, "profiller.json")).Contains(a.Id + "|"));
            Check("diğer profiller duruyor", s.List().Count == 3);
            Console.WriteLine(failed == 0 ? "TÜM TESTLER GEÇTİ" : failed + " HATA");
            return failed;
        }
    }
}
