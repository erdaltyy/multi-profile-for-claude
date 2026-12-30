using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;

namespace ClaudeProfilleri
{
    // Modele özel kotalar (Fable gibi) ve kesin sıfırlanma tarihleri yalnızca Claude'un
    // saatin yanındaki simge menüsünde yazıyor. Menü ekranın köşesinde açılır, yazısı okunur, Esc ile kapanır.
    public static class MenuUsage
    {
        static readonly CultureInfo Tr = new CultureInfo("tr-TR"), En = new CultureInfo("en-US");

        // "Haftalık · Fable: %17 · sıfırlanma tarihi: 4 Oca 22:00" / "Weekly · Fable: 17% · resets Jan 4, 10:00 PM"
        public static QuotaResult Parse(IEnumerable<string> items, DateTime now)
        {
            var r = new QuotaResult { At = now };
            foreach (var raw in items)
            {
                var m = Regex.Match(raw.Replace('\u202f', ' ').Replace('\u00a0', ' '), @"^(?<l>[^:%]+): (?:% ?(?<p>\d+)|(?<p>\d+) ?%)(?<d>.*)$");
                if (!m.Success) continue;
                string label = m.Groups["l"].Value.Trim();
                var week = Regex.Match(label, @"^(?:Haftalık|Weekly)(?: · (?<x>.+))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (week.Success)
                {
                    string x = week.Groups["x"].Value;
                    label = x == "" || Regex.IsMatch(x, "^(tüm modeller|all models)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? Quota.WeekLabel : Quota.WeekLabel + " · " + x;
                }
                else if (Regex.IsMatch(label, @"^5\D")) label = Quota.SessionLabel;
                else continue; // kullanım kredisi gibi satırlar
                double percent = double.Parse(m.Groups["p"].Value, CultureInfo.InvariantCulture);
                var reset = Date(m.Groups["d"].Value, now);
                r.Lines.Add(new QuotaLine
                {
                    Label = label, Percent = percent, Reset = reset, Exact = true, At = now,
                    Note = Quota.NoteFor(label, percent)
                });
            }
            return r.Lines.Count == 0 ? null : r;
        }

        static DateTime? Date(string text, DateTime now)
        {
            var tr = Regex.Match(text, @"\d{1,2} \p{L}+ \d{1,2}:\d{2}\s*$");
            var en = Regex.Match(text, @"\p{L}{3} \d{1,2}, \d{1,2}:\d{2} [AP]M\s*$");
            DateTime d;
            if (!(tr.Success && DateTime.TryParseExact(now.Year + " " + tr.Value.Trim(), "yyyy d MMM H:mm", Tr, DateTimeStyles.None, out d))
                && !(en.Success && DateTime.TryParseExact(now.Year + " " + en.Value.Trim(), "yyyy MMM d, h:mm tt", En, DateTimeStyles.None, out d))) return null;
            return d < now.AddMonths(-6) ? d.AddYears(1) : d; // menüde yıl yazmaz
        }

        // Arka plan iş parçacığında çağrılır. Okunamazsa null döner.
        public static List<string> Read(IntPtr host)
        {
            int pid = Native.ProcessOf(host), id = Native.MainIcon(host);
            if (id < 0 || GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0) return null;
            var before = new HashSet<IntPtr>(Native.VisibleWindows(pid));
            IntPtr front = Native.GetForegroundWindow(), menu = IntPtr.Zero;
            Pt old, corner = new Pt { X = 4, Y = 4 };
            GetCursorPos(out old);
            bool moved = false;
            var clock = Stopwatch.StartNew();
            try
            {
                // Menü farenin olduğu yerde açılır; kullanıcı yanlışlıkla bir satırına basmasın diye köşede açılsın.
                moved = SetCursorPos(corner.X, corner.Y);
                Native.AllowSetForegroundWindow(pid);
                PostMessage(host, 0x8001, (IntPtr)id, (IntPtr)0x204);
                while (menu == IntPtr.Zero && clock.ElapsedMilliseconds < 3000)
                {
                    Thread.Sleep(15);
                    menu = Native.VisibleWindows(pid).FirstOrDefault(h => !before.Contains(h) && Native.Title(h) == "" && Native.ClassOf(h).StartsWith("Chrome_WidgetWin"));
                    if (moved && (menu != IntPtr.Zero || clock.ElapsedMilliseconds > 400)) { PutBack(old, corner); moved = false; }
                }
                if (menu == IntPtr.Zero) return null;
                for (int i = 0; i < 20; i++)
                {
                    var names = AutomationElement.FromHandle(menu)
                        .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem))
                        .Cast<AutomationElement>().Select(e => e.Current.Name).ToList();
                    if (names.Count > 0) return names;
                    Thread.Sleep(25);
                }
                return null;
            }
            catch (ElementNotAvailableException) { return null; }
            catch (COMException) { return null; }
            catch (TimeoutException) { return null; }
            finally
            {
                if (moved) PutBack(old, corner);
                for (int i = 0; menu != IntPtr.Zero && i < 5 && Native.IsWindow(menu) && Native.IsWindowVisible(menu); i++)
                {
                    PostMessage(menu, 0x100, (IntPtr)0x1B, (IntPtr)0x00010001); // Esc
                    Thread.Sleep(60);
                }
                if (front != IntPtr.Zero) SetForegroundWindow(front);
            }
        }

        // Kullanıcı o sırada fareyi oynattıysa yerinde bırak.
        static void PutBack(Pt old, Pt corner)
        {
            Pt now;
            if (GetCursorPos(out now) && Math.Abs(now.X - corner.X) < 3 && Math.Abs(now.Y - corner.Y) < 3) SetCursorPos(old.X, old.Y);
        }

        [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }
        [DllImport("user32")] static extern bool GetCursorPos(out Pt p);
        [DllImport("user32")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
    }
}
