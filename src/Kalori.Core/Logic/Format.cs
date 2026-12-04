using System.Globalization;

namespace Kalori.Core.Logic;

/// <summary>Tarih yardımcıları. Uygulama kültür verisi olmadan çalışır; Türkçe adlar burada.</summary>
public static class Dates
{
    static readonly string[] Months =
        ["Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran", "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"];
    static readonly string[] MonthsShort =
        ["Oca", "Şub", "Mar", "Nis", "May", "Haz", "Tem", "Ağu", "Eyl", "Eki", "Kas", "Ara"];
    static readonly string[] Days =
        ["Pazar", "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi"];
    static readonly string[] DaysShort = ["Paz", "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt"];

    public static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateOnly Parse(string iso) =>
        DateOnly.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static bool TryParse(string? iso, out DateOnly d) =>
        DateOnly.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);

    /// <summary>"19.11.2026"</summary>
    public static string Dotted(DateOnly d) => d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
    public static string Dotted(string iso) => TryParse(iso, out var d) ? Dotted(d) : iso;

    /// <summary>"2 Aralık"</summary>
    public static string DayMonth(DateOnly d) => $"{d.Day} {Months[d.Month - 1]}";

    /// <summary>"2 Aralık 2026"</summary>
    public static string Long(DateOnly d) => $"{d.Day} {Months[d.Month - 1]} {d.Year}";

    /// <summary>"2 Ara"</summary>
    public static string Short(DateOnly d) => $"{d.Day} {MonthsShort[d.Month - 1]}";

    public static string Weekday(DateOnly d) => Days[(int)d.DayOfWeek];
    public static string WeekdayShort(DateOnly d) => DaysShort[(int)d.DayOfWeek];

    /// <summary>Gün başlığı: Bugün, Dün, Yarın ya da "28 Kasım".</summary>
    public static string Title(DateOnly d, DateOnly today)
    {
        var diff = d.DayNumber - today.DayNumber;
        return diff switch { 0 => "Bugün", -1 => "Dün", 1 => "Yarın", _ => DayMonth(d) };
    }

    /// <summary>Excel seri numarasını tarihe çevirir (1900 tarih sistemi).</summary>
    public static DateOnly FromExcelSerial(double serial) =>
        new DateOnly(1899, 12, 30).AddDays((int)Math.Floor(serial));
}

public static class Fmt
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Tam sayıya yuvarlanmış gösterim: "2360".</summary>
    public static string Int(double v) => Math.Round(v, MidpointRounding.AwayFromZero).ToString("0", Inv);

    /// <summary>Bir ondalık, Türkçe virgülle: "79,4".</summary>
    public static string One(double v) => Math.Round(v, 1, MidpointRounding.AwayFromZero).ToString("0.0", Inv).Replace('.', ',');

    /// <summary>İşaretli fark: "+0,4" / "−0,5" / "0,0".</summary>
    public static string Signed(double v)
    {
        var r = Math.Round(v, 1, MidpointRounding.AwayFromZero);
        var abs = Math.Abs(r).ToString("0.0", Inv).Replace('.', ',');
        return r > 0 ? "+" + abs : r < 0 ? "−" + abs : abs;
    }

    /// <summary>Form alanı için sade gösterim: gereksiz ondalık yok, virgüllü. 0 boş döner.</summary>
    public static string Field(double v) => v == 0 ? "" : Dec(v);

    /// <summary>Ekranda gösterilecek ondalık sayı, Türkçe virgülle, en fazla 3 basamak ("41,9", "1,525").</summary>
    public static string Dec(double v) => Math.Round(v, 3).ToString("0.###", Inv).Replace('.', ',');

    /// <summary>Kültürden bağımsız kısa sayı ("41.9", "505").</summary>
    public static string Num(double v) => Math.Round(v, 2).ToString("0.##", Inv);

    /// <summary>Kullanıcının yazdığını sayıya çevirir; virgül ve nokta ondalık ayırıcıdır. Boş metin 0'dır.</summary>
    public static bool TryParse(string? text, out double value)
    {
        value = 0;
        var s = (text ?? "").Trim().Replace(',', '.');
        if (s.Length == 0) return true;
        return double.TryParse(s, NumberStyles.AllowDecimalPoint, Inv, out value) && value >= 0 && value < 100000;
    }
}
