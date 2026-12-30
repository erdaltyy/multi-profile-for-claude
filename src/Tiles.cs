using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace ClaudeProfilleri
{
    // Açık Claude pencerelerini ekrana paylaştırır. Yalnızca pencerelerin yeri ve boyutu değişir.
    public static class Tiles
    {
        [StructLayout(LayoutKind.Sequential)] struct Box { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MinMax { public Point Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack; }
        [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out Box r);
        [DllImport("user32")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
        [DllImport("user32")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, ref MinMax l, uint flags, uint ms, out IntPtr result);
        [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int attribute, out Box value, int size);

        // Üçe kadar yan yana, sonrası satırlara bölünür; son satır boşluk bırakmaz.
        public static List<Rectangle> Layout(Rectangle area, int count, int minWidth)
        {
            var r = new List<Rectangle>();
            if (count == 0) return r;
            int cols = count <= 3 ? count : (int)Math.Ceiling(Math.Sqrt(count));
            while (cols > 1 && area.Width / cols < minWidth) cols--;
            int rows = (count + cols - 1) / cols;
            for (int i = 0; i < count; i++)
            {
                int row = i / cols, col = i % cols, inRow = row == rows - 1 ? count - row * cols : cols;
                int x = area.Width * col / inRow, right = area.Width * (col + 1) / inRow, y = area.Height * row / rows, bottom = area.Height * (row + 1) / rows;
                r.Add(new Rectangle(area.X + x, area.Y + y, right - x, bottom - y));
            }
            return r;
        }

        // Pencerenin izin verdiği en küçük genişlik
        public static int MinWidth(IntPtr h)
        {
            var m = new MinMax(); IntPtr done;
            return SendMessageTimeout(h, 0x24, IntPtr.Zero, ref m, 2, 500, out done) == IntPtr.Zero ? 0 : m.MinTrack.X;
        }

        // Arka plan iş parçacığında çağrılır.
        public static void Arrange(IList<IntPtr> windows, Rectangle area)
        {
            bool restored = false;
            foreach (var h in windows)
                if (IsIconic(h) || IsZoomed(h)) { ShowWindowAsync(h, 9); restored = true; }
            if (restored) Thread.Sleep(350);
            var cells = Layout(area, windows.Count, windows.Select(MinWidth).DefaultIfEmpty(0).Max());
            for (int i = 0; i < windows.Count; i++)
            {
                // Windows pencerenin çevresinde görünmeyen bir kenar bırakır; onu hesaba katmazsak aralar açık kalır.
                Box outer, seen; var c = cells[i];
                if (GetWindowRect(windows[i], out outer) && DwmGetWindowAttribute(windows[i], 9, out seen, 16) == 0)
                    c = Rectangle.FromLTRB(c.Left - (seen.L - outer.L), c.Top - (seen.T - outer.T), c.Right + (outer.R - seen.R), c.Bottom + (outer.B - seen.B));
                SetWindowPos(windows[i], IntPtr.Zero, c.X, c.Y, c.Width, c.Height, 0x4010); // öne al, odağı değiştirme
            }
            if (windows.Count > 0) SetForegroundWindow(windows[0]);
        }
    }
}
