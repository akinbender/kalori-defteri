using System.Text.Json.Serialization;

namespace Kalori.Core.Models;

/// <summary>
/// Kütüphanedeki yiyecek: etiket değerleri 100 g (ya da 100 ml) başına.
/// Bir kez girilir; sonra yalnızca miktar yazılır, değerler buradan hesaplanır.
/// </summary>
public sealed class Food
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    /// <summary>Metinde bu yiyeceği bulmak için başka adlar ("whey", "protein").</summary>
    [JsonPropertyName("aliases")] public List<string> Aliases { get; set; } = [];
    /// <summary>"g" ya da "ml": değerler 100 g mı 100 ml mi başına.</summary>
    [JsonPropertyName("basis")] public string Basis { get; set; } = "g";
    [JsonPropertyName("kcal")] public double Kcal { get; set; }
    [JsonPropertyName("p")] public double P { get; set; }
    [JsonPropertyName("c")] public double C { get; set; }
    [JsonPropertyName("f")] public double F { get; set; }
    /// <summary>Ölçü birimleri: "ölçek" = 32 g, "adet" = 50 g, "bardak" = 250 ml...</summary>
    [JsonPropertyName("units")] public List<FoodUnit> Units { get; set; } = [];
    [JsonPropertyName("note")] public string Note { get; set; } = "";
    /// <summary>"etiket" (fotoğraftan), "elle" ya da "varsayılan".</summary>
    [JsonPropertyName("source")] public string Source { get; set; } = "elle";
    [JsonPropertyName("updated")] public string Updated { get; set; } = "";

    public Food Clone()
    {
        var f = (Food)MemberwiseClone();
        f.Aliases = [.. Aliases];
        f.Units = Units.Select(u => u with { }).ToList();
        return f;
    }
}

public sealed record FoodUnit(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("amount")] double Amount);

/// <summary>Bir kaydın kalemi: hangi yiyecekten ne kadar.</summary>
public sealed record FoodLine(
    [property: JsonPropertyName("foodId")] string? FoodId,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("qty")] double Qty,
    [property: JsonPropertyName("unit")] string Unit,
    [property: JsonPropertyName("amount")] double Amount,
    [property: JsonPropertyName("kcal")] double Kcal,
    [property: JsonPropertyName("p")] double P,
    [property: JsonPropertyName("c")] double C,
    [property: JsonPropertyName("f")] double F,
    [property: JsonPropertyName("estimated")] bool Estimated = false);

/// <summary>
/// Xiaomi S400 ölçümü. Cihazın uygulamasında görünen değerlerin hepsi; boş olanlar null.
/// </summary>
public sealed class BodyMeasurement
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [JsonPropertyName("date")] public string Date { get; set; } = "";
    [JsonPropertyName("time")] public string Time { get; set; } = "";
    /// <summary>Aç karnına, sabah ölçüm: hedef hesabı yalnızca bunlardan yapılır.</summary>
    [JsonPropertyName("fasted")] public bool Fasted { get; set; } = true;
    [JsonPropertyName("weight")] public double? Weight { get; set; }
    [JsonPropertyName("bmi")] public double? Bmi { get; set; }
    [JsonPropertyName("fatPct")] public double? FatPct { get; set; }
    [JsonPropertyName("fatMass")] public double? FatMass { get; set; }
    [JsonPropertyName("leanMass")] public double? LeanMass { get; set; }
    [JsonPropertyName("muscleMass")] public double? MuscleMass { get; set; }
    [JsonPropertyName("musclePct")] public double? MusclePct { get; set; }
    [JsonPropertyName("waterPct")] public double? WaterPct { get; set; }
    [JsonPropertyName("proteinPct")] public double? ProteinPct { get; set; }
    [JsonPropertyName("boneMass")] public double? BoneMass { get; set; }
    [JsonPropertyName("visceralFat")] public double? VisceralFat { get; set; }
    [JsonPropertyName("bmr")] public double? Bmr { get; set; }
    [JsonPropertyName("metabolicAge")] public double? MetabolicAge { get; set; }
    [JsonPropertyName("bodyScore")] public double? BodyScore { get; set; }
    [JsonPropertyName("heartRate")] public double? HeartRate { get; set; }
    [JsonPropertyName("note")] public string Note { get; set; } = "";

    public BodyMeasurement Clone() => (BodyMeasurement)MemberwiseClone();

    /// <summary>Eksik değerleri birbirinden türetir (yağ oranı = yağ / kilo, yağsız = kilo - yağ).</summary>
    public void FillDerived()
    {
        if (FatMass is null && FatPct is { } pct && Weight is { } w1) FatMass = Math.Round(w1 * pct / 100, 1);
        if (LeanMass is null && FatMass is { } fm && Weight is { } w2) LeanMass = Math.Round(w2 - fm, 1);
        if (Weight is null && FatMass is { } fm2 && LeanMass is { } lm) Weight = Math.Round(fm2 + lm, 1);
        if (FatPct is null && FatMass is { } fm3 && Weight is { } w3 && w3 > 0) FatPct = Math.Round(fm3 / w3 * 100, 1);
    }
}

public sealed class Workout
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [JsonPropertyName("date")] public string Date { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("minutes")] public double Minutes { get; set; }
    [JsonPropertyName("avgHr")] public double? AvgHr { get; set; }
    /// <summary>Bileklik kalorisi: bilgi içindir, kalori hedefine eklenmez.</summary>
    [JsonPropertyName("bandKcal")] public double? BandKcal { get; set; }
    [JsonPropertyName("note")] public string Note { get; set; } = "";

    public Workout Clone() => (Workout)MemberwiseClone();
}

public sealed class StepDay
{
    [JsonPropertyName("date")] public string Date { get; set; } = "";
    [JsonPropertyName("steps")] public double Steps { get; set; }
    [JsonPropertyName("km")] public double? Km { get; set; }
    [JsonPropertyName("bandKcal")] public double? BandKcal { get; set; }
}

/// <summary>Hedef hesabının girdileri (Excel'deki Profil sayfası).</summary>
public sealed class Profile
{
    [JsonPropertyName("heightCm")] public double HeightCm { get; set; } = 175;
    [JsonPropertyName("age")] public double Age { get; set; } = 30;
    /// <summary>Mifflin-St Jeor düzeltmesi: erkek +5, kadın -161.</summary>
    [JsonPropertyName("sexOffset")] public double SexOffset { get; set; } = 5;
    [JsonPropertyName("activity")] public double Activity { get; set; } = 1.525;
    [JsonPropertyName("deficit")] public double Deficit { get; set; } = 0.15;
    [JsonPropertyName("proteinPerKg")] public double ProteinPerKg { get; set; } = 1.8;
    [JsonPropertyName("fatPerKg")] public double FatPerKg { get; set; } = 0.85;
    /// <summary>Haftalık aç tartı günü (0 = pazar ... 6 = cumartesi).</summary>
    [JsonPropertyName("weighDay")] public int WeighDay { get; set; } = 6;
    /// <summary>Aç tartıdan sonra hedef kendiliğinden güncellensin mi.</summary>
    [JsonPropertyName("autoGoals")] public bool AutoGoals { get; set; } = true;

    public Profile Clone() => (Profile)MemberwiseClone();
}
