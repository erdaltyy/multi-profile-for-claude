using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ClaudeProfilleri
{
    public class Badge
    {
        public Profile Profile;
        public string Tip;
        public string Letter;
        public string Color;

        static readonly string[] Palette = { "#1F6FD1", "#237A41", "#8A3FC7", "#C2410C", "#0F7F8C", "#B8276B", "#7A5C00", "#4B5563" };

        public static string ColorFor(int index) { return Palette[index % Palette.Length]; }

        public static string LetterFor(string name)
        {
            foreach (char c in name) if (char.IsLetterOrDigit(c)) return char.ToUpper(c, Lang.Culture).ToString();
            return "C";
        }

        public Bitmap Picture(int size)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            using (var back = new SolidBrush(ColorTranslator.FromHtml(Color)))
            using (var family = new FontFamily("Segoe UI"))
            using (var path = new GraphicsPath())
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillEllipse(back, 0, 0, size - 1, size - 1);
                // Harfi ölçüp tam ortaya koy.
                path.AddString(Letter, family, (int)FontStyle.Bold, size * 0.78f, new PointF(0, 0), StringFormat.GenericTypographic);
                var b = path.GetBounds();
                float mid = (size - 1) / 2f;
                using (var m = new Matrix()) { m.Translate(mid - b.X - b.Width / 2, mid - b.Y - b.Height / 2); path.Transform(m); }
                g.FillPath(Brushes.White, path);
            }
            return bmp;
        }

        // Dönen tanıtıcıyı çağıran Native.DestroyIcon ile bırakır.
        public IntPtr Handle(int size) { using (var b = Picture(size)) return b.GetHicon(); }

        public byte[] Ico()
        {
            int[] sizes = { 16, 24, 32, 48, 256 };
            var pngs = sizes.Select(s => { using (var b = Picture(s)) using (var m = new MemoryStream()) { b.Save(m, System.Drawing.Imaging.ImageFormat.Png); return m.ToArray(); } }).ToList();
            using (var m = new MemoryStream())
            using (var w = new BinaryWriter(m))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int at = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)sizes[i]); w.Write((byte)sizes[i]); w.Write((short)0); w.Write((short)1); w.Write((short)32);
                    w.Write(pngs[i].Length); w.Write(at);
                    at += pngs[i].Length;
                }
                foreach (var p in pngs) w.Write(p);
                w.Flush();
                return m.ToArray();
            }
        }
    }

    // Çalışan Claude'ların saatin yanındaki simgelerine profilin adını ve harfini koyar.
    // Yalnızca simgenin görünümü değişir; tıklama ve sağ tık menüsü Claude'un kendisinde kalır.
    public class TrayLabels
    {
        class Proc { public string Path, Command; }
        class Seen { public int Pid; public string Applied; public DateTime At; }
        class Win { public int Pid; public string Applied, Prefix; public DateTime At; public bool HasOld; public IntPtr OldBig, OldSmall; }

        readonly Dictionary<int, Proc> procs = new Dictionary<int, Proc>();
        readonly Dictionary<IntPtr, Seen> seen = new Dictionary<IntPtr, Seen>();
        readonly Dictionary<IntPtr, Win> windows = new Dictionary<IntPtr, Win>();
        // Pencere simgeleri bu işlem yaşadıkça geçerli kalmalı, bu yüzden saklanır.
        readonly Dictionary<string, IntPtr> icons = new Dictionary<string, IntPtr>();
        readonly object gate = new object();
        readonly string iconDir, exe;
        volatile List<Badge> badges = new List<Badge>();
        bool stopped;

        public TrayLabels(string iconDir, string exe) { this.iconDir = iconDir; this.exe = exe; }

        public void Set(List<Badge> list) { badges = list; }

        // Arka plan iş parçacığında çağrılır.
        public void Apply()
        {
            if (!Monitor.TryEnter(gate)) return;
            try
            {
                if (stopped) return;
                var hosts = Native.TrayHosts();
                var pids = new HashSet<int>(hosts.Select(Native.ProcessOf));
                foreach (var gone in procs.Keys.Except(pids).ToList()) procs.Remove(gone);
                foreach (var gone in seen.Keys.Except(hosts).ToList()) seen.Remove(gone);
                foreach (var h in hosts) LabelIcon(h);

                var tops = Native.AppWindows(pids);
                foreach (var gone in windows.Keys.Where(h => !Native.IsWindow(h)).ToList()) windows.Remove(gone);
                foreach (var h in tops) LabelWindow(h);
            }
            finally { Monitor.Exit(gate); }
        }

        // Çalışan Claude'ların simge pencereleri, profil kimliğiyle
        public List<KeyValuePair<string, IntPtr>> Hosts()
        {
            lock (gate)
                return Native.TrayHosts().Select(h => new { h, badge = Who(Native.ProcessOf(h)) }).Where(x => x.badge != null)
                    .Select(x => new KeyValuePair<string, IntPtr>(x.badge.Profile.Id, x.h)).ToList();
        }

        // Her açık profilin en öndeki penceresi
        public Dictionary<string, IntPtr> MainWindows()
        {
            var r = new Dictionary<string, IntPtr>();
            lock (gate)
                foreach (var h in Native.AppWindows(new HashSet<int>(Native.TrayHosts().Select(Native.ProcessOf))))
                {
                    var b = Who(Native.ProcessOf(h));
                    if (b != null && !r.ContainsKey(b.Profile.Id)) r[b.Profile.Id] = h;
                }
            return r;
        }

        Badge Who(int pid)
        {
            Proc p;
            if (!procs.TryGetValue(pid, out p)) procs[pid] = p = new Proc { Path = Native.PathOf(pid) };
            if (p.Path == null || !IsClaude(p.Path)) return null;
            if (p.Command == null) p.Command = CommandLine(pid);
            return p.Command == null ? null : Identify(p.Path, p.Command, badges);
        }

        void LabelIcon(IntPtr h)
        {
            int pid = Native.ProcessOf(h);
            var badge = Who(pid);
            if (badge == null) return;
            Seen s;
            if (!seen.TryGetValue(h, out s) || s.Pid != pid) seen[h] = s = new Seen { Pid = pid };
            string want = badge.Tip + "|" + badge.Letter + badge.Color;
            // Claude yazıyı kendisi değiştirebilir, bu yüzden arada bir yeniden uygula.
            if (s.Applied == want && DateTime.UtcNow - s.At < TimeSpan.FromSeconds(30)) return;
            if (Native.Label(h, badge.Tip, IconFor(badge, 32))) { s.Applied = want; s.At = DateTime.UtcNow; }
        }

        IntPtr IconFor(Badge b, int size)
        {
            string key = b.Letter + b.Color + size;
            IntPtr h;
            if (!icons.TryGetValue(key, out h)) icons[key] = h = b.Handle(size);
            return h;
        }

        // Alt bardaki düğme: ayrı grup, harfli simge ve başlığın önünde profil adı.
        void LabelWindow(IntPtr h)
        {
            int pid = Native.ProcessOf(h);
            var badge = Who(pid);
            if (badge == null) return;
            Win w;
            if (!windows.TryGetValue(h, out w) || w.Pid != pid) windows[h] = w = new Win { Pid = pid };

            string title = Native.Title(h), wanted = TitleFor(title, w.Prefix, badge.Profile.Name);
            if (title != wanted) Native.SetTitle(h, wanted);
            w.Prefix = badge.Profile.Name + Separator;

            string want = badge.Profile.Name + "|" + badge.Letter + badge.Color;
            if (w.Applied == want && DateTime.UtcNow - w.At < TimeSpan.FromSeconds(30)) return;
            if (w.Applied != want)
                Native.SetTaskbarIdentity(h, "ClaudeProfilleri." + badge.Profile.Id.Replace(' ', '_'), badge.Profile.Name + " - Claude",
                    "\"" + exe + "\" --ac \"" + badge.Profile.Id + "\"", IconFile(badge));
            IntPtr big = Native.SetIcon(h, 1, IconFor(badge, 48)), small = Native.SetIcon(h, 0, IconFor(badge, 32));
            if (!w.HasOld) { w.OldBig = big; w.OldSmall = small; w.HasOld = true; }
            w.Applied = want; w.At = DateTime.UtcNow;
        }

        string IconFile(Badge b)
        {
            // Renk ve harf dosya adında: değişince Windows eski simgeyi önbellekten göstermesin.
            string f = Path.Combine(iconDir, b.Profile.Id + "-" + ((int)b.Letter[0]).ToString("x") + b.Color.Substring(1) + ".ico");
            if (!File.Exists(f)) { Directory.CreateDirectory(iconDir); File.WriteAllBytes(f, b.Ico()); }
            return f + ",0";
        }

        public const string Separator = " · ";

        public static string TitleFor(string title, string oldPrefix, string name)
        {
            string prefix = name + Separator;
            if (oldPrefix != null && oldPrefix != prefix && title.StartsWith(oldPrefix, StringComparison.Ordinal)) title = title.Substring(oldPrefix.Length);
            return title.StartsWith(prefix, StringComparison.Ordinal) ? title : prefix + title;
        }

        // Ayarlardan açılıp kapanır.
        public void Turn(bool on)
        {
            lock (gate)
            {
                if (on != stopped) return;
                if (on) { seen.Clear(); windows.Clear(); stopped = false; }
                else Restore();
            }
        }

        // Çıkışta ve kapatınca her şeyi Claude'un kendi görünümüne döndür.
        public void Restore()
        {
            lock (gate)
            {
                if (stopped) return;
                stopped = true;
                foreach (var kv in seen)
                {
                    Proc p;
                    if (kv.Value.Applied == null || Native.ProcessOf(kv.Key) != kv.Value.Pid || !procs.TryGetValue(kv.Value.Pid, out p)) continue;
                    try { using (var own = Icon.ExtractAssociatedIcon(p.Path)) Native.Label(kv.Key, "Claude", own.Handle); }
                    catch (IOException) { } // Claude simgesini bir sonraki yenilemesinde kendisi düzeltir
                    catch (ArgumentException) { }
                }
                foreach (var kv in windows)
                {
                    if (!Native.IsWindow(kv.Key) || Native.ProcessOf(kv.Key) != kv.Value.Pid || !kv.Value.HasOld) continue;
                    Native.SetIcon(kv.Key, 1, kv.Value.OldBig);
                    Native.SetIcon(kv.Key, 0, kv.Value.OldSmall);
                    string title = Native.Title(kv.Key);
                    if (title.StartsWith(kv.Value.Prefix, StringComparison.Ordinal)) Native.SetTitle(kv.Key, title.Substring(kv.Value.Prefix.Length));
                    Native.SetTaskbarIdentity(kv.Key, null, null, null, null);
                }
            }
        }

        const string PackagePattern = @"\\WindowsApps\\(AnthropicPBC\.Claude|Claude)_[^\\]*__(\w+)\\";

        static bool IsClaude(string path) { return Regex.IsMatch(path, PackagePattern, RegexOptions.IgnoreCase); }

        public static Badge Identify(string path, string command, List<Badge> list)
        {
            var dir = Regex.Match(command, "\"--user-data-dir=([^\"]+)\"|--user-data-dir=\"([^\"]+)\"|--user-data-dir=(\\S+)");
            if (dir.Success)
            {
                string want = dir.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value.TrimEnd('\\');
                return list.FirstOrDefault(b => string.Equals(b.Profile.DataDir.TrimEnd('\\'), want, StringComparison.OrdinalIgnoreCase));
            }
            var m = Regex.Match(path, PackagePattern, RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            string family = m.Groups[1].Value + "_" + m.Groups[2].Value;
            return list.FirstOrDefault(b => b.Profile.BuiltIn && string.Equals(b.Profile.Id, family, StringComparison.OrdinalIgnoreCase));
        }

        static string CommandLine(int pid)
        {
            try
            {
                using (var q = new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE ProcessId=" + pid))
                using (var r = q.Get())
                    foreach (ManagementObject o in r) using (o) return o["CommandLine"] as string;
            }
            catch (ManagementException) { }
            catch (COMException) { }
            return null;
        }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NotifyData
        {
            public int cbSize; public IntPtr hWnd; public uint uID, uFlags, uCallbackMessage; public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
            public uint dwState, dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
            public uint uVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
            public uint dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
        }

        [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(uint message, ref NotifyData data);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("kernel32", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);

        [DllImport("user32")] public static extern bool AllowSetForegroundWindow(int pid);
        [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }
        [DllImport("user32")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32")] static extern bool GetCursorPos(out Pt p);
        [DllImport("user32")] static extern IntPtr WindowFromPoint(Pt p);

        // Son çağrıdan beri fareye basıldı mı
        public static bool Clicked() { return GetAsyncKeyState(1) != 0 | GetAsyncKeyState(2) != 0; }
        public static bool CursorOverProcess(int pid) { Pt p; return GetCursorPos(out p) && ProcessOf(WindowFromPoint(p)) == pid; }
        [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);

        // Windows 11'in kendi yuvarlak köşesi ve gölgesi; eski sürümlerde sessizce yok sayılır.
        public static void RoundCorners(IntPtr h)
        {
            int round = 2, border = 0x00484342;
            DwmSetWindowAttribute(h, 33, ref round, 4);
            DwmSetWindowAttribute(h, 34, ref border, 4);
        }

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32")] static extern bool EnumWindows(EnumProc e, IntPtr l);
        [DllImport("user32")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr result);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint ms, out IntPtr result);
        [DllImport("shell32")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);

        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PropertyKey { public Guid Format; public int Id; }
        [StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort Type; public ushort R1, R2, R3; public IntPtr Value; public IntPtr Extra; }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            void GetCount(out uint count);
            void GetAt(uint index, out PropertyKey key);
            void GetValue(ref PropertyKey key, out PropVariant value);
            void SetValue(ref PropertyKey key, ref PropVariant value);
            void Commit();
        }

        // Alt barda düğmesi olan (görünür, sahipsiz) Claude pencereleri
        public static List<IntPtr> AppWindows(HashSet<int> pids)
        {
            var r = new List<IntPtr>();
            EnumWindows((h, l) =>
            {
                if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero || (GetWindowLong(h, -20) & 0x80) != 0 || !pids.Contains(ProcessOf(h))) return true;
                var c = new StringBuilder(64);
                GetClassName(h, c, 64);
                if (c.ToString() == "Chrome_WidgetWin_1" && Title(h).Length > 0) r.Add(h);
                return true;
            }, IntPtr.Zero);
            return r;
        }

        public static List<IntPtr> VisibleWindows(int pid)
        {
            var r = new List<IntPtr>();
            EnumWindows((h, l) => { if (IsWindowVisible(h) && ProcessOf(h) == pid) r.Add(h); return true; }, IntPtr.Zero);
            return r;
        }

        public static string ClassOf(IntPtr h) { var s = new StringBuilder(64); GetClassName(h, s, 64); return s.ToString(); }
        public static string Title(IntPtr h) { var s = new StringBuilder(1024); GetWindowText(h, s, s.Capacity); return s.ToString(); }
        public static void SetTitle(IntPtr h, string title) { IntPtr r; SendMessageTimeout(h, 0xC, IntPtr.Zero, title, 2, 500, out r); }
        public static IntPtr SetIcon(IntPtr h, int kind, IntPtr icon) { IntPtr r; SendMessageTimeout(h, 0x80, (IntPtr)kind, icon, 2, 500, out r); return r; }

        public static void SetTaskbarIdentity(IntPtr h, string id, string name, string command, string icon)
        {
            var iid = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
            IPropertyStore store;
            if (SHGetPropertyStoreForWindow(h, ref iid, out store) != 0) return;
            try
            {
                Put(store, 2, command); Put(store, 3, icon); Put(store, 4, name);
                Put(store, 5, id); // kimlik en son: alt bar düğmeyi bununla yeniler
                store.Commit();
            }
            catch (COMException) { }
            finally { Marshal.ReleaseComObject(store); }
        }

        static void Put(IPropertyStore store, int id, string value)
        {
            var key = new PropertyKey { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = id };
            var v = new PropVariant();
            if (value != null) { v.Type = 31; v.Value = Marshal.StringToCoTaskMemUni(value); }
            try { store.SetValue(ref key, ref v); }
            finally { Marshal.FreeCoTaskMem(v.Value); }
        }

        public static List<IntPtr> TrayHosts()
        {
            var r = new List<IntPtr>();
            IntPtr h = IntPtr.Zero;
            while ((h = FindWindowEx(IntPtr.Zero, h, "Electron_NotifyIconHostWindow", null)) != IntPtr.Zero && !r.Contains(h)) r.Add(h);
            return r;
        }

        public static int ProcessOf(IntPtr h) { int p; GetWindowThreadProcessId(h, out p); return p; }

        public static string PathOf(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try { var sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; }
            finally { CloseHandle(h); }
        }

        static NotifyData New(IntPtr h, uint id) { return new NotifyData { cbSize = Marshal.SizeOf(typeof(NotifyData)), hWnd = h, uID = id }; }

        // Electron simgeleri sırayla numaralar; Claude'un ana simgesi en küçük numaralı olandır. Yoksa -1.
        public static int MainIcon(IntPtr host)
        {
            for (int id = 0; id < 64; id++) { var probe = New(host, (uint)id); if (Shell_NotifyIcon(1, ref probe)) return id; }
            return -1;
        }

        public static bool Label(IntPtr host, string tip, IntPtr icon)
        {
            int id = MainIcon(host);
            if (id < 0) return false;
            var d = New(host, (uint)id);
            d.uFlags = 0x2 | 0x4 | 0x80; // simge, yazı, yazıyı göster
            d.hIcon = icon;
            d.szTip = tip.Length > 127 ? tip.Substring(0, 127) : tip;
            return Shell_NotifyIcon(1, ref d);
        }
    }
}
