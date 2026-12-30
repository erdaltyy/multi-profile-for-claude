using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ClaudeProfilleri
{
    // Hesabın lisansı. Plan adı Claude'un simge menüsünde yazar ("Team planı"). Team Standard / Premium ve Max 5x / 20x ayrımı
    // yalnızca Claude Code'un ayar dosyasında vardır; o dosya başka hesaba aitse kullanılmaz. Tahmin yapılmaz.
    public static class Plans
    {
        public const string None = "-";

        public static string FromMenu(IEnumerable<string> items)
        {
            return items.Select(i => Regex.Match(i.Replace('\u00a0', ' ').Trim(), @"^(?<p>[\p{L}\d][^:%·]{0,30}?) (?:planı|plan)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase))
                .Where(m => m.Success).Select(m => m.Groups["p"].Value).FirstOrDefault();
        }

        // Giriş yapılmış, Claude kullanım bilgisini sormuş ama hesabın hiçbir kotası yok.
        // Dosyada kayıt yoksa henüz giriş yapılmamıştır; o zaman bir şey söylenmez.
        static bool EmptyUsage(Profile p)
        {
            var samples = Get(Json(Path.Combine(p.DataDir, "plan-usage-history.json")), "samples") as object[];
            if (samples == null) return false;
            var last = samples.OfType<Dictionary<string, object>>().LastOrDefault();
            var u = Get(last, "u") as Dictionary<string, object>;
            return u != null && u.Count == 0 && !string.IsNullOrEmpty(Get(last, "org") as string);
        }

        public static string CodeConfig(Profile p)
        {
            return Path.Combine(p.CodeDir ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude.json");
        }

        // Claude her hesap için ayrı klasör tutar; en son yazılan, şu an girilmiş olandır.
        public static string Account(Profile p)
        {
            try
            {
                var dir = new DirectoryInfo(Path.Combine(p.DataDir, "claude-code-sessions"));
                if (!dir.Exists) return null;
                var last = dir.GetDirectories().Where(d => Regex.IsMatch(d.Name, "^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$"))
                    .OrderByDescending(d => d.EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Select(f => f.LastWriteTimeUtc).Concat(new[] { d.LastWriteTimeUtc }).Max()).FirstOrDefault();
                return last == null ? null : last.Name;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        static string SeatFrom(Dictionary<string, object> account)
        {
            string seat = Get(account, "seatTier") as string ?? "";
            if (seat == "team_standard") return "Standard";
            if (seat == "team_tier_1") return "Premium";
            var max = Regex.Match(Get(account, "organizationRateLimitTier") as string ?? "", @"^default_claude_max_(\d+x)$");
            return max.Success ? max.Groups[1].Value : null;
        }

        static bool Fits(string plan, string seat) { return plan == "Team" ? seat == "Standard" || seat == "Premium" : plan == "Max" && seat != null && seat.EndsWith("x"); }

        // Arka plan iş parçacığında çağrılır; profilin kendisini değiştirmez, yeni değerleri döndürür.
        public static Profile Read(Profile p, List<string> menu, bool hasQuota)
        {
            var r = new Profile { Id = p.Id, Plan = p.Plan, Seat = p.Seat, SeatAccount = p.SeatAccount };
            string plan = FromMenu(menu);
            if (plan != null) r.Plan = plan;
            else if (!hasQuota && EmptyUsage(p)) r.Plan = None;

            string account = Account(p), shortId = account == null ? null : account.Substring(0, 8);
            if (shortId == null || r.SeatAccount != shortId || !Fits(r.Plan, r.Seat)) { r.Seat = null; r.SeatAccount = null; }
            var signed = account == null ? null : Get(Json(CodeConfig(p)), "oauthAccount") as Dictionary<string, object>;
            if (signed != null && string.Equals(Get(signed, "accountUuid") as string, account, StringComparison.OrdinalIgnoreCase))
            {
                string seat = SeatFrom(signed);
                if (Fits(r.Plan, seat)) { r.Seat = seat; r.SeatAccount = shortId; }
            }
            return r;
        }

        public static string Text(Profile p)
        {
            if (p.Plan == null) return "";
            if (p.Plan == None) return Lang.T("No license", "Lisans yok");
            return Fits(p.Plan, p.Seat) ? p.Plan + " " + p.Seat : p.Plan;
        }

        static object Get(Dictionary<string, object> d, string key) { object v; return d != null && d.TryGetValue(key, out v) ? v : null; }

        static Dictionary<string, object> Json(string file)
        {
            try
            {
                using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(f, Encoding.UTF8))
                    return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(r.ReadToEnd()) as Dictionary<string, object>;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return null;
        }
    }
}
