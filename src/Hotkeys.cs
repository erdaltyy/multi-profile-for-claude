using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace ClaudeProfilleri
{
    // Ctrl+Alt+F1, F2…: paneldeki sıraya göre profili açar.
    // Rakamlar bilerek kullanılmadı: AltGr de Ctrl+Alt sayılır, Türkçe klavyede # $ { [ ] } yazılamaz olurdu.
    public class Hotkeys : IDisposable
    {
        [DllImport("user32", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
        [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr h, int id);
        public const int Most = 9;
        readonly HwndSource window = new HwndSource(new HwndSourceParameters("Kisayollar") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        readonly HashSet<int> active = new HashSet<int>();
        int asked;

        readonly uint modifiers;

        // Testler, açık uygulamanın tuşlarıyla çakışmamak için başka tuşlar kullanır.
        public Hotkeys(Action<int> pressed, uint modifiers = 0x4003)
        {
            this.modifiers = modifiers;
            window.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == 0x312) { handled = true; pressed((int)w - 1); }
                return IntPtr.Zero;
            });
        }

        // İlk count profil için tuşları ayırır. Başka bir programın kullandığı tuş atlanır.
        public void Set(int count)
        {
            count = Math.Min(count, Most);
            if (count == asked) return;
            asked = count;
            foreach (int i in active) UnregisterHotKey(window.Handle, i + 1);
            active.Clear();
            for (int i = 0; i < count; i++)
                if (RegisterHotKey(window.Handle, i + 1, modifiers, (uint)(0x70 + i))) active.Add(i);
        }

        public static string Name(int index) { return "Ctrl+Alt+F" + (index + 1); }
        public bool Has(int index) { return active.Contains(index); }
        public void Dispose() { Set(0); window.Dispose(); }
    }
}
