using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Windows.ApplicationModel;

namespace ClaudeProfilleri
{
    // Microsoft Store'dan kurulan sürüm bir paket içinde çalışır: kurulumu, kaldırmayı ve başlangıcı Windows yönetir.
    // Paket dışında çalışırken Windows.ApplicationModel hiç yüklenmez, bu yüzden o çağrılar ayrı yöntemlerdedir.
    public static class Package
    {
        public const string Alias = "MultiProfileForClaude.exe", TaskId = "MultiProfileForClaudeStartup";
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetCurrentPackageFullName(ref int length, StringBuilder name);

        public static readonly bool Active = Detect();
        static bool Detect() { int n = 0; return GetCurrentPackageFullName(ref n, null) != 15700; }

        // Alt bara sabitlenen düğmenin çağıracağı yol. Paketin klasörü her güncellemede değişir, takma ad değişmez.
        public static string LaunchPath
        {
            get
            {
                return Active ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", Alias)
                    : Assembly.GetExecutingAssembly().Location;
            }
        }

        public static bool StartedWithWindows { get { return Active && ByStartupTask(); } }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool ByStartupTask()
        {
            try { var e = AppInstance.GetActivatedEventArgs(); return e != null && e.Kind == Windows.ApplicationModel.Activation.ActivationKind.StartupTask; }
            catch (Exception) { return false; } // bilinmiyorsa panel açılır, zararı yok
        }

        static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            while (op.Status == Windows.Foundation.AsyncStatus.Started) System.Threading.Thread.Sleep(5);
            return op.GetResults();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Startup Task(bool? wanted)
        {
            // İşlemler anında biter; arayüz iş parçacığında kilitlenmesin diye ayrı iş parçacığında beklenir.
            var state = System.Threading.Tasks.Task.Run(() =>
            {
                var t = Wait(StartupTask.GetAsync(TaskId));
                if (wanted == true && t.State == StartupTaskState.Disabled) return Wait(t.RequestEnableAsync());
                if (wanted == false && t.State == StartupTaskState.Enabled) t.Disable();
                return t.State;
            }).Result;
            return state == StartupTaskState.Enabled || state == StartupTaskState.EnabledByPolicy ? Startup.On
                : state == StartupTaskState.Disabled ? Startup.Off : Startup.Blocked;
        }
    }

    // Blocked: kullanıcı Görev Yöneticisi'nden kapatmış; Windows yalnızca oradan açılmasına izin verir.
    public enum Startup { Off, On, Blocked }
}
