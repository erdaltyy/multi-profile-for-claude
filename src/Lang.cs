using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ClaudeProfilleri
{
    // Uygulama İngilizcedir; Windows'un görüntü dili Türkçeyse Türkçe açılır, Ayarlar'dan değiştirilebilir. Her metin iki dilde yan yana yazılır.
    public static class Lang
    {
        public static bool Turkish = OfWindows;
        static bool OfWindows { get { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr"; } }
        // "tr", "en" ya da boş: Windows'un dili
        public static void Use(string choice) { Turkish = choice == null ? OfWindows : choice == "tr"; }
        static readonly CultureInfo Tr = new CultureInfo("tr-TR"), En = new CultureInfo("en-US");

        public static CultureInfo Culture { get { return Turkish ? Tr : En; } }
        public static string T(string english, string turkish) { return Turkish ? turkish : english; }
        public static string Percent(double value) { return T(Math.Round(value) + "%", "%" + Math.Round(value)); }
        public static string Count(int n, string one, string many, string turkish) { return n + " " + T(n == 1 ? one : many, turkish); }
        public static string After(string span) { return T("in " + span, span + " sonra"); }

        // İngilizcede 12/24 saat seçimi Windows'un bölge ayarından gelir.
        public static string Time(DateTime d) { return d.ToString(Turkish ? "HH:mm" : CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern, Culture); }
        public static string Day(DateTime d) { return d.ToString("ddd", Culture); }
        public static string Weekday(DateTime d) { return d.ToString("dddd", Culture); }
        public static string Date(DateTime d) { return d.ToString(T("ddd, MMM d", "d MMM ddd"), Culture); }

        // XAML içindeki [[English|Türkçe]] metinleri
        public static string Fill(string xaml) { return Regex.Replace(xaml, @"\[\[([^|\]]*)\|([^\]]*)\]\]", m => m.Groups[Turkish ? 2 : 1].Value); }
    }
}
