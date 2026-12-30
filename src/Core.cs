using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace ClaudeProfilleri
{
    public class Profile
    {
        public string Id;          // klasör adı ya da kurulu paketin aile adı
        public string Name;
        public bool BuiltIn;       // Windows'a kurulu Claude uygulaması
        public string DataDir;
        public string CodeDir;     // yalnızca eklenen profillerde
        public bool Expanded;
        public int Number;         // sıralamadan bağımsız: rengi yer değiştirince değişmesin
        public string Plan;        // "Team", "Max"… | Plans.None: lisans atanmamış | null: bilinmiyor
        public string Seat;        // "Premium", "Standard", "5x"… bilinmiyorsa null
        public string SeatAccount; // Seat hangi hesap için geçerli
        public WeeklyReset Weekly; // kullanıcı girer, boş olabilir
        public string Pin;         // "tuz:özet", PIN'in kendisi saklanmaz
        public DateTime? PinEnds;  // PIN unutuldu: kilit bu anda kalkar
        public bool Locked { get { return Pin != null && (PinEnds == null || PinEnds > DateTime.Now); } }
        public string OldQuotaDir; // ilk sürümün kota girişi klasörü, yalnızca silerken temizlenir
    }

    public enum Note { Unknown, Unused, NoDay }

    public class QuotaLine
    {
        public string Label;
        public double Percent;
        public DateTime? Reset;    // yerel saat
        public Note Note;          // zaman bilinmiyorsa nedeni
        public DateTime At;        // okunduğu an, yerel saat
        public bool Exact;         // sıfırlanma zamanı tahmin değil, Claude'un yazdığı
    }

    // Haftalık kota her hafta aynı gün ve saatte sıfırlanır.
    public class WeeklyReset
    {
        public DayOfWeek Day;
        public TimeSpan Time;

        public DateTime Next(DateTime now)
        {
            var d = now.Date.AddDays(((int)Day - (int)now.DayOfWeek + 7) % 7) + Time;
            return d > now ? d : d.AddDays(7);
        }

        public override string ToString() { return (int)Day + " " + Time.ToString(@"hh\:mm"); }

        public static WeeklyReset Parse(string s)
        {
            var m = Regex.Match(s ?? "", @"^([0-6]) (\d{1,2})[:.](\d{2})$");
            if (!m.Success) return null;
            int h = int.Parse(m.Groups[2].Value), min = int.Parse(m.Groups[3].Value);
            if (h > 23 || min > 59) return null;
            return new WeeklyReset { Day = (DayOfWeek)int.Parse(m.Groups[1].Value), Time = new TimeSpan(h, min, 0) };
        }
    }

    public class QuotaResult
    {
        public DateTime At;        // yerel saat
        public List<QuotaLine> Lines = new List<QuotaLine>();
    }

    public class InstalledApp
    {
        public string PackageName;
        public string FamilyName;
        public Version Version;
        public string Exe;
    }

    public class Store
    {
        readonly string root;
        readonly string appDataRoot;
        readonly Func<List<InstalledApp>> findApps;
        readonly Dictionary<string, string> names = new Dictionary<string, string>();

        public Store(string root, string appDataRoot, Func<List<InstalledApp>> findApps)
        {
            this.root = Path.GetFullPath(root);
            this.appDataRoot = appDataRoot;
            this.findApps = findApps;
            Directory.CreateDirectory(this.root);
            LoadNames();
        }

        public static Store Default()
        {
            return new Store(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "ClaudeProfiles"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Claude-Data"),
                Installed.Find);
        }

        public string IconDir { get { return Path.Combine(root, ".simgeler"); } }
        string UsageFile { get { return Path.Combine(root, ".kotalar.json"); } }
        const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

        Dictionary<string, List<string[]>> LoadUsage()
        {
            try { return new JavaScriptSerializer().Deserialize<Dictionary<string, List<string[]>>>(File.ReadAllText(UsageFile, Encoding.UTF8)) ?? new Dictionary<string, List<string[]>>(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return new Dictionary<string, List<string[]>>();
        }

        // Simge menüsünden okunan son kotalar; null verilirse siler.
        public void SaveMenu(Profile p, QuotaResult q)
        {
            var all = LoadUsage();
            all.Remove(p.Id);
            if (q != null)
                all[p.Id] = q.Lines.Select(l => new[] { l.Label, l.Percent.ToString(CultureInfo.InvariantCulture), l.Reset == null ? "" : l.Reset.Value.ToString(TimeFormat, CultureInfo.InvariantCulture), "", q.At.ToString(TimeFormat, CultureInfo.InvariantCulture) }).ToList();
            try { File.WriteAllText(UsageFile, new JavaScriptSerializer().Serialize(all), new UTF8Encoding(false)); }
            catch (IOException) { } // yalnızca önbellek, bir sonraki okumada yazılır
            catch (UnauthorizedAccessException) { }
        }

        public QuotaResult LoadMenu(Profile p)
        {
            List<string[]> rows;
            if (!LoadUsage().TryGetValue(p.Id, out rows) || rows == null) return null;
            var r = new QuotaResult();
            foreach (var c in rows)
            {
                double percent; DateTime reset, at;
                if (c == null || c.Length != 5 || !double.TryParse(c[1], NumberStyles.Float, CultureInfo.InvariantCulture, out percent)
                    || !DateTime.TryParseExact(c[4], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out at)) continue;
                bool known = DateTime.TryParseExact(c[2], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out reset);
                r.At = at;
                // 3.0 ve öncesi etiketleri Türkçe yazıyordu.
                string label = (c[0] ?? "").Replace("5 saatlik", Quota.SessionLabel).Replace("Haftalık", Quota.WeekLabel);
                r.Lines.Add(new QuotaLine { Label = label, Percent = percent, Reset = known ? reset : (DateTime?)null, Note = Quota.NoteFor(label, percent), At = at, Exact = true });
            }
            return r.Lines.Count == 0 ? null : r;
        }

        // Uygulama ayarları: "|" ile başlayan anahtarlar profil kimliğiyle karışmaz.
        public string Setting(string key) { string v; return names.TryGetValue("|" + key, out v) ? v : null; }
        public void SetSetting(string key, string value)
        {
            if (value == null) names.Remove("|" + key); else names["|" + key] = value;
            SaveNames();
        }
        public bool Flag(string key, bool byDefault) { string v = Setting(key); return v == null ? byDefault : v == "1"; }
        public void SetFlag(string key, bool value) { SetSetting(key, value ? "1" : "0"); }

        string NamesFile { get { return Path.Combine(root, "profiller.json"); } }

        void LoadNames()
        {
            if (!File.Exists(NamesFile)) return;
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(File.ReadAllText(NamesFile, Encoding.UTF8));
            if (d == null) return;
            foreach (var kv in d) names[kv.Key] = kv.Value;
        }

        void SaveNames()
        {
            string tmp = NamesFile + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(names), new UTF8Encoding(false));
            if (File.Exists(NamesFile)) File.Replace(tmp, NamesFile, null);
            else File.Move(tmp, NamesFile);
        }

        static bool IsSideDir(string name)
        {
            return name.StartsWith(".") || name.EndsWith("-code", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("-kota", StringComparison.OrdinalIgnoreCase);
        }

        public bool HasClaude { get { return findApps().Count > 0; } }

        public List<Profile> List()
        {
            var result = new List<Profile>();
            int n = 0;
            foreach (var app in findApps())
            {
                n++;
                string name;
                if (!names.TryGetValue(app.FamilyName, out name)) name = n == 1 ? "Claude" : "Claude " + n;
                result.Add(Load(new Profile
                {
                    Id = app.FamilyName, Name = name, BuiltIn = true,
                    DataDir = Path.Combine(appDataRoot, app.FamilyName.ToLowerInvariant())
                }));
            }
            // Klasörler esas alınır: komutla açılmış eski profiller de listede çıkar.
            foreach (var dir in Directory.GetDirectories(root).OrderBy(d => Directory.GetCreationTimeUtc(d)))
            {
                string id = Path.GetFileName(dir);
                if (IsSideDir(id)) continue;
                string name;
                if (!names.TryGetValue(id, out name)) name = id;
                result.Add(Make(id, name));
            }
            for (int i = 0; i < result.Count; i++) result[i].Number = i;
            var order = (Setting("sira") ?? "").Split('|').ToList();
            return result.OrderBy(p => { int at = order.IndexOf(p.Id); return at < 0 ? int.MaxValue : at; }).ToList(); // yeni eklenen sona
        }

        // Kartı bir yukarı (-1) ya da bir aşağı (1) taşır.
        public void Move(Profile p, int step)
        {
            var ids = List().Select(x => x.Id).ToList();
            int at = ids.IndexOf(p.Id), to = at + step;
            if (at < 0 || to < 0 || to >= ids.Count) return;
            ids.RemoveAt(at); ids.Insert(to, p.Id);
            SetSetting("sira", string.Join("|", ids));
        }

        // Profile ait kalıcı bilgiler
        Profile Load(Profile p)
        {
            string v;
            p.Weekly = LoadWeekly(p.Id);
            p.Expanded = names.ContainsKey(ExpandedKey(p.Id));
            DateTime ends;
            p.Pin = names.TryGetValue(p.Id + PinKey, out v) ? v : null;
            p.PinEnds = names.TryGetValue(p.Id + PinEndsKey, out v) && DateTime.TryParseExact(v, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out ends) ? ends : (DateTime?)null;
            if (names.TryGetValue(p.Id + PlanKey, out v)) p.Plan = v;
            if (names.TryGetValue(p.Id + SeatKey, out v) && v.Contains(":")) { p.Seat = v.Substring(0, v.IndexOf(':')); p.SeatAccount = v.Substring(v.IndexOf(':') + 1); }
            return p;
        }

        // Kilit yalnızca bu uygulamadan açarken sorulur; aynı Windows hesabındaki dosyaları korumaz.
        const string PinKey = "|pin", PinEndsKey = "|pinbitis";

        static string Hash(string pin, byte[] salt)
        {
            using (var k = new Rfc2898DeriveBytes(pin, salt, 200000, HashAlgorithmName.SHA256)) return Convert.ToBase64String(k.GetBytes(32));
        }

        // pin boşsa kilidi kaldırır.
        public void SetPin(Profile p, string pin)
        {
            names.Remove(p.Id + PinEndsKey);
            if (pin == null) names.Remove(p.Id + PinKey);
            else
            {
                var salt = new byte[16];
                using (var r = RandomNumberGenerator.Create()) r.GetBytes(salt);
                names[p.Id + PinKey] = Convert.ToBase64String(salt) + ":" + Hash(pin, salt);
            }
            SaveNames();
            Load(p);
        }

        public static bool PinMatches(Profile p, string pin)
        {
            var parts = (p.Pin ?? "").Split(':');
            try { return parts.Length == 2 && Hash(pin, Convert.FromBase64String(parts[0])) == parts[1]; }
            catch (FormatException) { return false; }
        }

        // Unutulan PIN: kilit verilen anda kalkar. null: vazgeçildi.
        public void EndPin(Profile p, DateTime? at)
        {
            if (at == null && p.PinEnds == null) return;
            if (at == null) names.Remove(p.Id + PinEndsKey); else names[p.Id + PinEndsKey] = at.Value.ToString(TimeFormat, CultureInfo.InvariantCulture);
            SaveNames();
            Load(p);
        }

        // Birlikte açılacak profiller. Hiç seçilmediyse lisansı olan herkes.
        public List<Profile> Together()
        {
            string chosen = Setting("birlikte");
            var ids = (chosen ?? "").Split('|');
            return List().Where(p => chosen == null ? p.Plan != Plans.None : ids.Contains(p.Id)).ToList();
        }
        public void SetTogether(IEnumerable<Profile> list) { SetSetting("birlikte", string.Join("|", list.Select(p => p.Id))); }

        const string PlanKey = "|plan", SeatKey = "|koltuk";
        public void SavePlan(Profile p)
        {
            string old, plan = p.Plan, seat = p.Seat == null ? null : p.Seat + ":" + p.SeatAccount;
            bool same = (names.TryGetValue(p.Id + PlanKey, out old) ? old : null) == plan;
            same &= (names.TryGetValue(p.Id + SeatKey, out old) ? old : null) == seat;
            if (same) return;
            if (plan == null) names.Remove(p.Id + PlanKey); else names[p.Id + PlanKey] = plan;
            if (seat == null) names.Remove(p.Id + SeatKey); else names[p.Id + SeatKey] = seat;
            SaveNames();
        }

        // "|" klasör adında bulunamaz, bu yüzden profil adlarıyla karışmaz.
        static string WeeklyKey(string id) { return id + "|haftalik"; }

        WeeklyReset LoadWeekly(string id)
        {
            string v;
            return names.TryGetValue(WeeklyKey(id), out v) ? WeeklyReset.Parse(v) : null;
        }

        // Karttaki ok: açıksa Fable gibi modele özel kotalar da görünür.
        static string ExpandedKey(string id) { return id + "|acik"; }
        public void SetExpanded(Profile p, bool value)
        {
            if (value) names[ExpandedKey(p.Id)] = "1"; else names.Remove(ExpandedKey(p.Id));
            p.Expanded = value;
            SaveNames();
        }

        public void SetWeekly(Profile p, WeeklyReset w)
        {
            if (w == null) names.Remove(WeeklyKey(p.Id)); else names[WeeklyKey(p.Id)] = w.ToString();
            SaveNames();
            p.Weekly = w;
        }

        Profile Make(string id, string name)
        {
            return Load(new Profile
            {
                Id = id, Name = name,
                DataDir = Path.Combine(root, id),
                CodeDir = Path.Combine(root, id + "-code"),
                OldQuotaDir = Path.Combine(root, id + "-kota")
            });
        }

        public static string Slug(string name)
        {
            string s = name.Trim().Replace('ı', 'i').Replace('İ', 'i').ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);
                else if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
            }
            string r = sb.ToString().Trim('-');
            if (r.Length > 40) r = r.Substring(0, 40).Trim('-');
            if (r.Length == 0) r = "profil";
            if (Regex.IsMatch(r, "^(con|prn|aux|nul|com[0-9]|lpt[0-9])$") || IsSideDir(r)) r = r + "-profil";
            return r;
        }

        string CheckName(string name, string exceptId)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) throw new InvalidOperationException(Lang.T("Give the profile a name.", "Profile bir isim ver."));
            if (name.Length > 60) throw new InvalidOperationException(Lang.T("The name can be up to 60 characters.", "İsim en fazla 60 karakter olabilir."));
            if (List().Any(p => p.Id != exceptId && string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase)))
                throw new InvalidOperationException(Lang.T("There is already a profile with this name.", "Bu isimde bir profil zaten var."));
            return name;
        }

        public Profile Add(string name)
        {
            name = CheckName(name, null);
            string slug = Slug(name), id = slug;
            for (int i = 2; new[] { "", "-code", "-kota" }.Any(x => Directory.Exists(Path.Combine(root, id + x))); i++) id = slug + "-" + i;
            var p = Make(id, name);
            Directory.CreateDirectory(p.DataDir);
            names[id] = name;
            SaveNames();
            return p;
        }

        public void Rename(Profile p, string name)
        {
            names[p.Id] = CheckName(name, p.Id);
            SaveNames();
        }

        // Yalnızca ClaudeProfiles altındaki, bu profile ait klasörleri Geri Dönüşüm Kutusu'na taşır.
        public void Delete(Profile p, Action<string> recycle)
        {
            if (p.BuiltIn) throw new InvalidOperationException(Lang.T("The installed Claude app can't be deleted here.", "Kurulu Claude uygulaması buradan silinemez."));
            if (IsRunning(p)) throw new InvalidOperationException(Lang.T("This profile is open. Quit that Claude first (Claude icon next to the clock > Quit).", "Bu profil şu anda açık. Önce o Claude'dan tamamen çık (saatin yanındaki Claude simgesi > Çık)."));
            var expected = Make(p.Id, p.Name);
            if (p.Id != Path.GetFileName(p.Id) || p.Id.Trim('.', ' ').Length == 0 || IsSideDir(p.Id))
                throw new InvalidOperationException(Lang.T("Invalid profile folder.", "Geçersiz profil klasörü."));
            foreach (var dir in new[] { expected.DataDir, expected.CodeDir, expected.OldQuotaDir })
            {
                if (!Directory.Exists(dir)) continue;
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException(Lang.T("This folder links to another place and was not deleted: ", "Bu klasör başka bir yere bağlantı, silinmedi: ") + dir);
                recycle(dir);
            }
            names.Remove(p.Id);
            names.Remove(WeeklyKey(p.Id));
            names.Remove(ExpandedKey(p.Id));
            names.Remove(p.Id + PlanKey);
            names.Remove(p.Id + SeatKey);
            names.Remove(p.Id + PinKey);
            names.Remove(p.Id + PinEndsKey);
            foreach (var list in new[] { "|sira", "|birlikte" })
                if (names.ContainsKey(list)) names[list] = string.Join("|", names[list].Split('|').Where(x => x != p.Id));
            SaveNames();
        }

        // Chromium, açık olduğu sürece veri klasöründeki "lockfile" dosyasını kilitli tutar.
        public static bool IsRunning(Profile p)
        {
            string f = Path.Combine(p.DataDir, "lockfile");
            try
            {
                using (File.Open(f, FileMode.Open, FileAccess.Read, FileShare.None)) return false;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }

        public Process Open(Profile p)
        {
            var apps = findApps();
            if (p.BuiltIn)
                return Process.Start("explorer.exe", "shell:AppsFolder\\" + p.Id + "!Claude");
            var app = apps.FirstOrDefault(a => a.PackageName == "Claude") ?? apps.FirstOrDefault();
            if (app == null) throw new InvalidOperationException(Lang.T("Claude for Windows is not installed on this computer.", "Bu bilgisayarda kurulu Claude masaüstü uygulaması bulunamadı."));
            Directory.CreateDirectory(p.DataDir);
            // Açık pencerede ayar değişmez; klasörü yalnızca gerçekten yeni başlatırken oluştur.
            if (!IsRunning(p)) Directory.CreateDirectory(p.CodeDir);
            var psi = new ProcessStartInfo(app.Exe, "--user-data-dir=\"" + p.DataDir + "\"") { UseShellExecute = false };
            Env.Isolate(psi, p.CodeDir);
            return Process.Start(psi);
        }
    }

    public static class Env
    {
        // Bu uygulama bir Claude terminalinden açılmış olabilir; oradan gelen oturum ayarları profile sızmasın.
        public static void Isolate(ProcessStartInfo psi, string configDir)
        {
            foreach (var key in psi.EnvironmentVariables.Keys.Cast<string>().ToList())
                if (key.StartsWith("claude", StringComparison.OrdinalIgnoreCase) ||
                    key.StartsWith("anthropic", StringComparison.OrdinalIgnoreCase) ||
                    key.StartsWith("electron", StringComparison.OrdinalIgnoreCase))
                    psi.EnvironmentVariables.Remove(key);
            psi.EnvironmentVariables["CLAUDE_CONFIG_DIR"] = configDir;
        }
    }

    public static class Installed
    {
        const string Key = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

        public static List<InstalledApp> Find()
        {
            var found = new List<InstalledApp>();
            using (var k = Registry.CurrentUser.OpenSubKey(Key))
            {
                if (k == null) return found;
                foreach (var full in k.GetSubKeyNames())
                {
                    var m = Regex.Match(full, @"^(AnthropicPBC\.Claude|Claude)_([\d.]+)_[^_]*_[^_]*_(\w+)$");
                    if (!m.Success) continue;
                    using (var sub = k.OpenSubKey(full))
                    {
                        var folder = sub.GetValue("PackageRootFolder") as string;
                        if (folder == null) continue;
                        string exe = Path.Combine(folder, "app", "claude.exe");
                        if (!File.Exists(exe)) continue;
                        found.Add(new InstalledApp { PackageName = m.Groups[1].Value, FamilyName = m.Groups[1].Value + "_" + m.Groups[3].Value, Version = new Version(m.Groups[2].Value), Exe = exe });
                    }
                }
            }
            return found.GroupBy(a => a.FamilyName).Select(g => g.OrderByDescending(a => a.Version).First()).OrderBy(a => a.PackageName).ToList();
        }
    }

    // Her Claude uygulaması kendi hesabının kullanımını veri klasöründeki plan-usage-history.json
    // dosyasına yazar. Yalnızca bu dosya okunur; giriş bilgilerine ve tarayıcıya dokunulmaz.
    public static class Quota
    {
        // Bunlar ekranda görünmez, Row kullanıcının diline çevirir. Modele özel kotalar "week · Fable" biçimindedir.
        public const string SessionLabel = "session", WeekLabel = "week";
        public static Note NoteFor(string label, double percent) { return label == SessionLabel && percent == 0 ? Note.Unused : Note.Unknown; }

        // Dosyadaki yüzdeler ile menüden okunanları birleştirir: yeni olan yüzde, kesin olan tarih kazanır.
        public static QuotaResult Merge(QuotaResult file, QuotaResult menu, DateTime now)
        {
            if (file == null && menu == null) return null;
            var r = new QuotaResult { At = file == null || menu != null && menu.At > file.At ? menu.At : file.At };
            if (file != null)
                r.Lines.AddRange(file.Lines.Select(l => new QuotaLine { Label = l.Label, Percent = l.Percent, Reset = l.Reset, Note = l.Note, At = file.At }));
            foreach (var m in menu == null ? new List<QuotaLine>() : menu.Lines)
            {
                bool session = m.Label == SessionLabel;
                // Okunduktan sonra sıfırlanan kotanın yüzdesi artık geçersiz.
                if (m.Reset != null ? m.Reset <= now : now - menu.At > (session ? TimeSpan.FromHours(5) : TimeSpan.FromDays(7))) continue;
                var same = r.Lines.FirstOrDefault(l => l.Label == m.Label);
                if (same == null) { r.Lines.Add(new QuotaLine { Label = m.Label, Percent = m.Percent, Reset = m.Reset, Note = m.Note, At = menu.At, Exact = true }); continue; }
                bool newer = menu.At >= same.At;
                if (newer) { same.Percent = m.Percent; same.At = menu.At; }
                if (m.Reset != null) { same.Reset = m.Reset; same.Exact = true; }
                else if (newer && session) { same.Reset = null; same.Note = m.Note; }
            }
            r.Lines = r.Lines.OrderBy(l => l.Label == SessionLabel ? 0 : l.Label == WeekLabel ? 1 : 2).ToList();
            return r;
        }

        static readonly string[][] Windows =
        {
            new[] { "fh", SessionLabel }, new[] { "sd", WeekLabel }, new[] { "so", WeekLabel + " · Opus" },
            new[] { "sn", WeekLabel + " · Sonnet" }, new[] { "cw", WeekLabel + " · Cowork" }
        };

        // Kullanım bilgisi yoksa ya da okunamıyorsa null döner.
        public static QuotaResult Read(Profile p, DateTime nowUtc)
        {
            string text;
            try
            {
                using (var f = new FileStream(Path.Combine(p.DataDir, "plan-usage-history.json"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(f, Encoding.UTF8)) text = r.ReadToEnd();
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            try { return Parse(text, nowUtc, p.Weekly); }
            catch (Exception e)
            {
                if (e is ArgumentException || e is InvalidOperationException || e is InvalidCastException || e is FormatException || e is OverflowException) return null;
                throw;
            }
        }

        static DateTime Time(Dictionary<string, object> s)
        {
            return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Convert.ToDouble(s["t"], CultureInfo.InvariantCulture));
        }

        static double Session(Dictionary<string, object> s)
        {
            var u = s["u"] as Dictionary<string, object>;
            object v;
            return u != null && u.TryGetValue("fh", out v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : 0;
        }

        // Dosyada sıfırlanma zamanı yok. Yüzdenin düştüğü ya da sıfırdan çıktığı an yeni pencerenin başıdır,
        // pencere 5 saat sürer. İki kayıt arası uzunsa tahmin güvenilmez olur, null döner.
        static DateTime? SessionReset(List<Dictionary<string, object>> s)
        {
            for (int i = s.Count - 1; i > 0; i--)
            {
                double before = Session(s[i - 1]), after = Session(s[i]);
                if (after == 0) return null;
                if (after >= before && before > 0) continue;
                DateTime from = Time(s[i - 1]), to = Time(s[i]);
                if (to - from > TimeSpan.FromMinutes(20)) return null;
                // Sıfırlanmalar 10 dakikanın katlarına denk geliyor.
                var start = new DateTime(to.Ticks - to.Ticks % TimeSpan.FromMinutes(10).Ticks, DateTimeKind.Utc);
                return (start > from ? start : to).AddHours(5);
            }
            return null;
        }

        static QuotaResult Parse(string text, DateTime nowUtc, WeeklyReset weekly)
        {
            var doc = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(text) as Dictionary<string, object>;
            object raw;
            if (doc == null || !doc.TryGetValue("samples", out raw) || !(raw is object[])) return null;
            var samples = ((object[])raw).OfType<Dictionary<string, object>>().Where(s => s.ContainsKey("t") && s.ContainsKey("u"))
                .OrderBy(s => Convert.ToDouble(s["t"], CultureInfo.InvariantCulture)).ToList();
            var last = samples.LastOrDefault();
            var u = last == null ? null : last["u"] as Dictionary<string, object>;
            if (u == null) return null;

            var at = Time(last);
            var session = SessionReset(samples);
            DateTime? week = weekly == null ? (DateTime?)null : weekly.Next(nowUtc.ToLocalTime());
            var result = new QuotaResult { At = at.ToLocalTime() };
            foreach (var w in Windows)
            {
                object v;
                if (!u.TryGetValue(w[0], out v) || v == null) continue;
                double pct = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                var line = new QuotaLine { Label = w[1], Percent = pct };
                // Penceresi dolmuş eski yüzde yanıltır, gösterme.
                if (w[0] == "fh")
                {
                    if (nowUtc - at > TimeSpan.FromHours(5) || (session != null && session <= nowUtc)) continue;
                    if (pct == 0) line.Note = Note.Unused;
                    else if (session != null) line.Reset = session.Value.ToLocalTime();
                    else line.Note = Note.Unknown;
                }
                else
                {
                    if (nowUtc - at > TimeSpan.FromDays(7) || (week != null && at.ToLocalTime() < week.Value.AddDays(-7))) continue;
                    if (week != null) line.Reset = week; else line.Note = Note.NoDay;
                }
                result.Lines.Add(line);
            }
            return result;
        }
    }
}
