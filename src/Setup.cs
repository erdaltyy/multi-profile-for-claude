using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

namespace ClaudeProfilleri
{
    // Windows'un Başlangıç listesi, Ayarlar > Yüklü uygulamalar ve Başlat menüsü kaydı
    public class Setup
    {
        public const string AppName = "Multi Profile for Claude", Publisher = "Kodpen", Key = "MultiProfileForClaude";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Key;

        readonly RegistryKey user;
        readonly string exe;
        readonly string[] shortcuts; // ilki Başlat menüsü, diğerleri yalnızca kaldırırken

        public Setup(RegistryKey user, string exe, params string[] shortcuts) { this.user = user; this.exe = exe; this.shortcuts = shortcuts; }

        public static Setup Default()
        {
            return new Setup(Registry.CurrentUser, Assembly.GetExecutingAssembly().Location,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk"));
        }

        public void Install()
        {
            // Yalnızca ilk kurulumda: kullanıcı sonradan kapattıysa güncelleme yeniden açmasın.
            bool first;
            using (var k = user.OpenSubKey(UninstallKey)) first = k == null;
            if (first || AtStartup(null) != Startup.Off) RunAtStartup();
            using (var k = user.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", AppName);
                k.SetValue("Publisher", Publisher);
                k.SetValue("DisplayVersion", AssemblyName.GetAssemblyName(exe).Version.ToString(3));
                k.SetValue("DisplayIcon", exe + ",0");
                k.SetValue("InstallLocation", Path.GetDirectoryName(exe));
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("UninstallString", "\"" + exe + "\" --kaldir");
                k.SetValue("EstimatedSize", (int)Math.Max(1, new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            Shortcut(shortcuts[0], exe);
        }

        void RunAtStartup() { using (var k = user.CreateSubKey(RunKey)) k.SetValue(Key, "\"" + exe + "\" --gizli"); }

        // Windows açılınca başlatma. wanted boşsa yalnızca durumu söyler.
        public Startup AtStartup(bool? wanted)
        {
            if (wanted == true) RunAtStartup();
            if (wanted == false) using (var k = user.OpenSubKey(RunKey, true)) if (k != null) k.DeleteValue(Key, false);
            using (var k = user.OpenSubKey(RunKey)) if (k == null || k.GetValue(Key) == null) return Startup.Off;
            using (var k = user.OpenSubKey(ApprovedKey))
            {
                var v = k == null ? null : k.GetValue(Key) as byte[];
                return v != null && v.Length > 0 && (v[0] & 1) == 1 ? Startup.Blocked : Startup.On; // tek sayı: Görev Yöneticisi'nde kapalı
            }
        }

        // Profillere, oturumlara ve profiller.json'a dokunmaz.
        public void Uninstall()
        {
            using (var k = user.OpenSubKey(RunKey, true)) if (k != null) k.DeleteValue(Key, false);
            user.DeleteSubKeyTree(UninstallKey, false);
            foreach (var s in shortcuts)
                if (File.Exists(s) && string.Equals(Target(s), exe, StringComparison.OrdinalIgnoreCase)) File.Delete(s);
        }

        // Çalışan dosya kendini silemez; kapandıktan sonra Windows silsin.
        public void DeleteProgramAfterExit()
        {
            Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul & del \"" + exe + "\" & rd \"" + Path.GetDirectoryName(exe) + "\"") // rd yalnızca boş klasörü siler
            { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
        }

        static object Call(object o, string name, BindingFlags kind, params object[] args) { return o.GetType().InvokeMember(name, kind, null, o, args); }

        static object Link(string path)
        {
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            return Call(shell, "CreateShortcut", BindingFlags.InvokeMethod, path);
        }

        public static string Target(string path) { return (string)Call(Link(path), "TargetPath", BindingFlags.GetProperty); }

        public static void Shortcut(string path, string target)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            object l = Link(path);
            Call(l, "TargetPath", BindingFlags.SetProperty, target);
            Call(l, "WorkingDirectory", BindingFlags.SetProperty, Path.GetDirectoryName(target));
            Call(l, "IconLocation", BindingFlags.SetProperty, target + ",0");
            Call(l, "Description", BindingFlags.SetProperty, Lang.T("Shows your Claude profiles and their quotas", "Claude profillerini ve kotalarını gösterir"));
            Call(l, "Save", BindingFlags.InvokeMethod);
        }
    }
}
