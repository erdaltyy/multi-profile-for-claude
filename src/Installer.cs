using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Microsoft.Win32;

namespace ClaudeProfilleri
{
    // Kurulum programı. Uygulamanın kendisini içinde taşır, kullanıcı klasörüne koyar ve Windows'a kaydeder. Yönetici izni istemez.
    public static class Installer
    {
        const string FileName = Setup.AppName + ".exe";

        // Zaten kuruluysa aynı yerde güncellenir.
        public static string Folder(RegistryKey user, string fallback)
        {
            using (var k = user.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Setup.Key))
            {
                var dir = k == null ? null : k.GetValue("InstallLocation") as string;
                return !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, FileName)) ? dir : fallback;
            }
        }

        // Açık uygulamaya "çık" der ve kapanmasını bekler. Claude pencerelerine dokunmaz.
        public static bool Quit(string quitName, string mutexName, int milliseconds)
        {
            EventWaitHandle quit;
            if (!EventWaitHandle.TryOpenExisting(quitName, out quit)) return true;
            using (quit) quit.Set();
            for (int waited = 0; ; waited += 100)
            {
                Mutex m;
                if (!Mutex.TryOpenExisting(mutexName, out m)) return true;
                m.Dispose();
                if (waited >= milliseconds) return false;
                Thread.Sleep(100);
            }
        }

        // Yeni dosya tam yazılmadan eskisine dokunulmaz. Eskisi hâlâ açıksa kenara alınır, uygulama ilk açılışta onu siler.
        public static string Place(Stream app, string folder)
        {
            Directory.CreateDirectory(folder);
            string exe = Path.Combine(folder, FileName), fresh = exe + ".yeni", old = exe + ".eski";
            using (var f = File.Create(fresh)) app.CopyTo(f);
            if (File.Exists(exe))
            {
                try { File.Delete(old); } catch (Exception) { old = exe + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + ".eski"; }
                File.Move(exe, old);
                try { File.Move(fresh, exe); } catch (Exception) { File.Move(old, exe); throw; }
                try { File.Delete(old); } catch (Exception) { }
            }
            else File.Move(fresh, exe);
            return exe;
        }

        public static Stream App() { return Assembly.GetExecutingAssembly().GetManifestResourceStream("app.exe"); }

        public static Window Dialog(string folder, bool update, bool startup)
        {
            var w = (Window)XamlReader.Parse(Lang.Fill(@"<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
 Title='Multi Profile for Claude' Width='420' SizeToContent='Height' ResizeMode='NoResize' WindowStartupLocation='CenterScreen' FontFamily='Segoe UI' FontSize='14'>
 <StackPanel Margin='24'>
  <TextBlock x:Name='Head' FontSize='19' FontWeight='SemiBold'/>
  <TextBlock Margin='0,8,0,0' TextWrapping='Wrap' Text='[[Your Claude apps, profiles and sign-ins are not changed. This is an unofficial app, not made or endorsed by Anthropic.|Claude uygulamalarına, profillere ve oturumlara dokunulmaz. Bu uygulama resmi değildir, Anthropic tarafından yapılmadı ve onaylanmadı.]]'/>
  <TextBlock Margin='0,14,0,0' Foreground='#666' Text='[[Folder|Klasör]]'/>
  <TextBlock x:Name='Where' TextWrapping='Wrap'/>
  <CheckBox x:Name='Startup' Margin='0,16,0,0' Content='[[Start with Windows|Windows açılınca başlat]]'/>
  <StackPanel Orientation='Horizontal' HorizontalAlignment='Right' Margin='0,22,0,0'>
   <Button Content='[[Cancel|Vazgeç]]' IsCancel='True' MinWidth='92' Padding='12,5'/>
   <Button x:Name='Go' IsDefault='True' MinWidth='92' Padding='12,5' Margin='10,0,0,0'/>
  </StackPanel>
 </StackPanel>
</Window>"));
            ((TextBlock)w.FindName("Head")).Text = update ? Lang.T("Update Multi Profile for Claude", "Multi Profile for Claude'u güncelle") : Lang.T("Install Multi Profile for Claude", "Multi Profile for Claude'u kur");
            ((TextBlock)w.FindName("Where")).Text = folder;
            ((CheckBox)w.FindName("Startup")).IsChecked = startup;
            var go = (Button)w.FindName("Go");
            go.Content = update ? Lang.T("Update", "Güncelle") : Lang.T("Install", "Kur");
            go.Click += delegate { w.DialogResult = true; };
            return w;
        }

        [STAThread]
        public static void Main()
        {
            try
            {
                string folder = Folder(Registry.CurrentUser, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Setup.AppName));
                string exe = Path.Combine(folder, FileName);
                bool update = File.Exists(exe);
                var dialog = Dialog(folder, update, update && For(exe).AtStartup(null) == Startup.On);
                if (dialog.ShowDialog() != true) return;
                bool startup = ((CheckBox)dialog.FindName("Startup")).IsChecked == true;
                Quit("ClaudeProfilleri.Cik", "ClaudeProfilleri.TekPencere", 8000);
                using (var app = App()) Place(app, folder);
                var setup = For(exe);
                setup.Install();
                setup.AtStartup(startup);
                using (Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = folder })) { }
            }
            catch (Exception e) { MessageBox.Show(e.Message, Setup.AppName, MessageBoxButton.OK, MessageBoxImage.Error); Environment.ExitCode = 1; }
        }

        static Setup For(string exe)
        {
            return new Setup(Registry.CurrentUser, exe, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Setup.AppName + ".lnk"));
        }
    }
}
