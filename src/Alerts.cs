using System;
using System.Collections.Generic;
using System.Linq;

namespace ClaudeProfilleri
{
    public class News
    {
        public string Text;
        public bool Low; // kota azaldı ya da bitti: müsait bir profil önerilebilir
        public override string ToString() { return Text; }
    }

    // Kota azalınca, bitince ve biten kota yenilenince birer kez haber verir. İlk görülen durum haber sayılmaz.
    public class Alerts
    {
        public const double LowLeft = 10;
        class State { public bool Low, Out; public DateTime? Reset; }
        readonly Dictionary<string, State> seen = new Dictionary<string, State>();

        static double Left(QuotaLine l) { return 100 - Math.Round(l.Percent); }

        public List<News> Check(string id, string name, List<QuotaLine> lines, DateTime now, bool low, bool refilled)
        {
            var news = new List<News>();
            foreach (var label in new[] { Quota.SessionLabel, Quota.WeekLabel })
            {
                string key = id + "|" + label, title = label == Quota.SessionLabel ? Lang.T("5-hour quota", "5 saatlik kotası") : Lang.T("weekly quota", "haftalık kotası");
                var line = lines.FirstOrDefault(l => l.Label == label);
                State s;
                bool known = seen.TryGetValue(key, out s);
                bool passed = known && s.Reset != null && s.Reset <= now;
                if (line == null || Left(line) > LowLeft)
                {
                    if (line == null && !passed) continue; // bilgi geçici olarak yok
                    // Haftalığı bitmiş hesabın 5 saatliği yenilense de kullanılamaz.
                    var other = lines.FirstOrDefault(l => l.Label != label && (l.Label == Quota.SessionLabel || l.Label == Quota.WeekLabel));
                    if (known && s.Low && passed && refilled && (other == null || Left(other) > 100 - Row.Tight))
                        news.Add(new News { Text = name + ": " + title + Lang.T(" has refilled.", " yenilendi.") });
                    seen[key] = new State { Low = false, Reset = line == null ? null : line.Reset };
                    continue;
                }
                bool used = Left(line) <= 0;
                if (known && low && (!s.Low || used && !s.Out))
                    news.Add(new News { Low = true, Text = name + ": " + title + (used ? Lang.T(" is used up", " bitti") : Lang.T(" is " + Lang.Percent(line.Percent) + " used", " " + Lang.Percent(line.Percent) + " doldu"))
                        + (line.Reset == null ? "." : Lang.T(". Resets ", ". Yenilenme: ") + Lang.Day(line.Reset.Value) + " " + Lang.Time(line.Reset.Value)) });
                seen[key] = new State { Low = true, Out = used || known && s.Out && !passed, Reset = line.Reset };
            }
            return news;
        }
    }
}
