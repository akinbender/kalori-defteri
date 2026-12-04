using System.Globalization;
using System.Text.RegularExpressions;
using Kalori.Core.Models;

namespace Kalori.Core.Logic;

/// <summary>Bir metin parçasının kütüphanedeki karşılığı.</summary>
public sealed record ParsedPart(string Text, double Qty, string Unit, Food? Food, double? Amount);

public static partial class FoodMath
{
    /// <summary>Miktarı g/ml'ye çevirir: birim yiyeceğin ölçüsü (ölçek, adet) ya da g/ml/kg/l olabilir.</summary>
    public static double? ToAmount(Food food, double qty, string unit)
    {
        var u = Text.Fold(unit);
        if (u is "" or "g" or "gr" or "gram" or "ml" or "cc") return qty;
        if (u is "kg" or "l" or "lt" or "litre") return qty * 1000;
        if (u is "cl") return qty * 10;
        foreach (var fu in food.Units)
            if (Text.Fold(fu.Name) == u || Text.Fold(fu.Name).TrimEnd('i', 'ı') == u.TrimEnd('i', 'ı')) return qty * fu.Amount;
        return null;
    }

    public static FoodLine Line(Food food, double qty, string unit, double amount)
    {
        var k = amount / 100;
        return new FoodLine(food.Id, food.Name, qty, unit, amount,
            Math.Round(food.Kcal * k, 1), Math.Round(food.P * k, 1), Math.Round(food.C * k, 1), Math.Round(food.F * k, 1));
    }

    public static Macros Sum(IEnumerable<FoodLine> lines)
    {
        double k = 0, p = 0, c = 0, f = 0;
        foreach (var l in lines) { k += l.Kcal; p += l.P; c += l.C; f += l.F; }
        return new Macros(Math.Round(k), Math.Round(p, 1), Math.Round(c, 1), Math.Round(f, 1));
    }

    // "45 g yulaf", "1 ölçek protein tozu", "yulaf 45g", "2 yumurta", "200 ml süt"
    [GeneratedRegex(@"^(?<q>\d+(?:[.,]\d+)?)\s*(?<u>[a-zçğıöşü]+\b)?\s*(?<n>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex Leading();

    [GeneratedRegex(@"^(?<n>.*?)\s*(?<q>\d+(?:[.,]\d+)?)\s*(?<u>[a-zçğıöşü]+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Trailing();

    [GeneratedRegex(@"\s*(?:,|\+|;|\n|\s+ve\s+|\s+ile\s+)\s*", RegexOptions.IgnoreCase)]
    private static partial Regex Separators();

    static readonly HashSet<string> KnownUnits =
        ["g", "gr", "gram", "ml", "cc", "kg", "l", "lt", "litre", "cl"];

    /// <summary>
    /// "45 g yulaf, 1 ölçek protein tozu, 200 ml süt" gibi bir metni parçalara ayırıp kütüphanede arar.
    /// Bulunamayan parçalar Food = null döner (ya elle ya da Claude ile tamamlanır).
    /// </summary>
    public static List<ParsedPart> Parse(string text, IReadOnlyList<Food> foods)
    {
        var parts = new List<ParsedPart>();
        foreach (var raw in Separators().Split(text ?? ""))
        {
            var piece = raw.Trim().Trim('.', '(', ')');
            if (piece.Length == 0) continue;

            double qty = 1; var unit = ""; var name = piece;
            var m = Leading().Match(piece);
            if (m.Success && m.Groups["q"].Success)
            {
                qty = Num(m.Groups["q"].Value);
                unit = m.Groups["u"].Success ? m.Groups["u"].Value : "";
                name = m.Groups["n"].Value.Trim();
                // "2 yumurta": birim sanılan kelime aslında adın parçası
                if (unit.Length > 0 && !IsUnit(unit, foods))
                {
                    name = (unit + " " + name).Trim();
                    unit = "";
                }
            }
            else if (Trailing().Match(piece) is { Success: true } t && t.Groups["q"].Success)
            {
                qty = Num(t.Groups["q"].Value);
                unit = t.Groups["u"].Success ? t.Groups["u"].Value : "";
                name = t.Groups["n"].Value.Trim();
            }

            var food = Find(name, foods);
            double? amount = null;
            if (food is not null)
            {
                amount = ToAmount(food, qty, unit);
                // Birimsiz sayı: yiyeceğin ilk ölçüsü varsa onu kullan ("2 yumurta" = 2 adet), yoksa gram.
                if (unit.Length == 0 && food.Units.Count > 0 && qty < 20) amount = qty * food.Units[0].Amount;
            }
            parts.Add(new ParsedPart(piece, qty, unit, food, amount));
        }
        return parts;
    }

    static bool IsUnit(string word, IReadOnlyList<Food> foods)
    {
        var w = Text.Fold(word);
        if (KnownUnits.Contains(w)) return true;
        return foods.Any(f => f.Units.Any(u => Text.Fold(u.Name) == w));
    }

    /// <summary>
    /// Adı ya da başka adlarından biri metinle eşleşen yiyecek; birden çok eşleşmede en uzun ad kazanır.
    /// "protein tozu" metni "Protein tozu"nu, "süt" metni "Yarım yağlı süt"ün "süt" adını bulur.
    /// </summary>
    public static Food? Find(string name, IReadOnlyList<Food> foods)
    {
        var n = Text.Fold(name);
        if (n.Length < 2) return null;
        Food? best = null; var bestLen = 0;
        foreach (var food in foods)
            foreach (var label in food.Aliases.Prepend(food.Name))
            {
                var l = Text.Fold(label);
                if (l.Length < 2) continue;
                var hit = n == l || Words(n, l) || (n.Length >= 3 && Words(l, n));
                if (hit && l.Length > bestLen) { best = food; bestLen = l.Length; }
            }
        return best;
    }

    // a, b'yi tam kelimeler halinde içeriyor mu
    static bool Words(string a, string b) => (" " + a + " ").Contains(" " + b + " ");

    static double Num(string s) => double.Parse(s.Replace(',', '.'), CultureInfo.InvariantCulture);
}

public static class Text
{
    /// <summary>Türkçe harfleri sadeleştirip küçültür: karşılaştırma anahtarı.</summary>
    public static string Fold(string? s) => string.Join(' ', (s ?? "").Trim()
        .Replace('İ', 'i').Replace('I', 'i').Replace('ı', 'i')
        .Replace('Ö', 'o').Replace('ö', 'o').Replace('Ü', 'u').Replace('ü', 'u')
        .Replace('Ğ', 'g').Replace('ğ', 'g').Replace('Ş', 's').Replace('ş', 's')
        .Replace('Ç', 'c').Replace('ç', 'c')
        .ToLowerInvariant()
        .Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
