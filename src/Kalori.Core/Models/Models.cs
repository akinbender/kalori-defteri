using System.Text.Json.Serialization;

namespace Kalori.Core.Models;

/// <summary>Bir öğün kaydı. Tarih "yyyy-MM-dd" biçiminde saklanır.</summary>
public sealed class Entry
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [JsonPropertyName("date")] public string Date { get; set; } = "";
    [JsonPropertyName("meal")] public string Meal { get; set; } = Meals.Snack;
    [JsonPropertyName("desc")] public string Desc { get; set; } = "";
    [JsonPropertyName("kcal")] public double Kcal { get; set; }
    [JsonPropertyName("p")] public double P { get; set; }
    [JsonPropertyName("c")] public double C { get; set; }
    [JsonPropertyName("f")] public double F { get; set; }

    /// <summary>Gün içindeki sıra (eklenme zamanı, ms).</summary>
    [JsonPropertyName("ts")] public long Ts { get; set; }

    /// <summary>Kayıt yiyecek kütüphanesinden hesaplandıysa kalemleri (gram ve kaynak yiyecek).</summary>
    [JsonPropertyName("items")] public List<FoodLine>? Items { get; set; }

    public Entry Clone()
    {
        var e = (Entry)MemberwiseClone();
        e.Items = Items?.Select(i => i with { }).ToList();
        return e;
    }
}

/// <summary>Tarihli hedef: <see cref="From"/> gününden itibaren geçerlidir.</summary>
public sealed class Goal
{
    [JsonPropertyName("from")] public string From { get; set; } = "";
    [JsonPropertyName("kcal")] public double Kcal { get; set; }
    [JsonPropertyName("p")] public double P { get; set; }
    [JsonPropertyName("c")] public double C { get; set; }
    [JsonPropertyName("f")] public double F { get; set; }
}

public sealed class Weight
{
    [JsonPropertyName("date")] public string Date { get; set; } = "";
    [JsonPropertyName("kg")] public double Kg { get; set; }
}

/// <summary>Hızlı ekle butonu. <see cref="Meal"/> boşsa öğün saate göre seçilir.</summary>
public sealed class QuickItem
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("meal")] public string Meal { get; set; } = "";
    [JsonPropertyName("kcal")] public double Kcal { get; set; }
    [JsonPropertyName("p")] public double P { get; set; }
    [JsonPropertyName("c")] public double C { get; set; }
    [JsonPropertyName("f")] public double F { get; set; }
    [JsonPropertyName("order")] public int Order { get; set; }

    public QuickItem Clone() => (QuickItem)MemberwiseClone();
}

/// <summary>JSON yedeğinin tamamı.</summary>
public sealed class Backup
{
    [JsonPropertyName("app")] public string App { get; set; } = "";
    [JsonPropertyName("version")] public int Version { get; set; } = 2;
    [JsonPropertyName("exported")] public string Exported { get; set; } = "";
    [JsonPropertyName("entries")] public List<Entry> Entries { get; set; } = [];
    [JsonPropertyName("weights")] public List<Weight> Weights { get; set; } = [];
    [JsonPropertyName("goals")] public List<Goal> Goals { get; set; } = [];
    [JsonPropertyName("quick")] public List<QuickItem> Quick { get; set; } = [];
    [JsonPropertyName("foods")] public List<Food> Foods { get; set; } = [];
    [JsonPropertyName("body")] public List<BodyMeasurement> Body { get; set; } = [];
    [JsonPropertyName("workouts")] public List<Workout> Workouts { get; set; } = [];
    [JsonPropertyName("steps")] public List<StepDay> Steps { get; set; } = [];
    [JsonPropertyName("profile")] public Profile? Profile { get; set; }
}

public readonly record struct Macros(double Kcal, double P, double C, double F)
{
    public static Macros operator +(Macros a, Macros b) => new(a.Kcal + b.Kcal, a.P + b.P, a.C + b.C, a.F + b.F);
}

public static class Meals
{
    public const string Breakfast = "Kahvaltı";
    public const string Lunch = "Öğle yemeği";
    public const string Dinner = "Akşam yemeği";
    public const string Snack = "Ara öğün";
    public const string Shake = "Shake";
    public const string Drink = "İçecek";
    public const string Supplement = "Takviye";

    public static readonly string[] All = [Breakfast, Lunch, Dinner, Snack, Shake, Drink, Supplement];

    /// <summary>Saate göre öğün: sabah kahvaltı, öğlen öğle yemeği, akşam akşam yemeği, kalanı ara öğün.</summary>
    public static string ForHour(int hour) => hour switch
    {
        >= 5 and < 11 => Breakfast,
        >= 11 and < 16 => Lunch,
        >= 18 and < 23 => Dinner,
        _ => Snack,
    };

    /// <summary>İçe aktarılan öğün adını bilinen listeye oturtur; tanınmayan ad olduğu gibi kalır.</summary>
    public static string Normalize(string? raw)
    {
        var s = (raw ?? "").Trim();
        if (s.Length == 0) return Snack;
        foreach (var m in All)
            if (string.Equals(Fold(m), Fold(s), StringComparison.Ordinal)) return m;
        return s;
    }

    public static int OrderOf(string meal)
    {
        var i = Array.IndexOf(All, meal);
        return i < 0 ? All.Length : i;
    }

    // Kültürden bağımsız, Türkçe harfleri sadeleştiren karşılaştırma anahtarı.
    static string Fold(string s) => s.Trim()
        .Replace('İ', 'i').Replace('I', 'i').Replace('ı', 'i')
        .Replace('Ö', 'o').Replace('ö', 'o').Replace('Ü', 'u').Replace('ü', 'u')
        .Replace('Ğ', 'g').Replace('ğ', 'g').Replace('Ş', 's').Replace('ş', 's')
        .Replace('Ç', 'c').Replace('ç', 'c')
        .ToLowerInvariant();
}
