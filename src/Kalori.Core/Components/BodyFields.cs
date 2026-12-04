using Kalori.Core.Models;

namespace Kalori.Core.Components;

/// <summary>S400 ölçümünün alanları: etiket, birim, okuma/yazma. Form ve özet kartı aynı listeyi kullanır.</summary>
public sealed record BodyField(string Key, string Label, string Unit, Func<BodyMeasurement, double?> Get,
    Action<BodyMeasurement, double?> Set, bool LowerIsBetter = false, int Digits = 1)
{
    public static readonly BodyField[] All =
    [
        new("weight", "Kilo", "kg", m => m.Weight, (m, v) => m.Weight = v, LowerIsBetter: true),
        new("fatPct", "Yağ oranı", "%", m => m.FatPct, (m, v) => m.FatPct = v, LowerIsBetter: true),
        new("fatMass", "Yağ kütlesi", "kg", m => m.FatMass, (m, v) => m.FatMass = v, LowerIsBetter: true),
        new("leanMass", "Yağsız kütle", "kg", m => m.LeanMass, (m, v) => m.LeanMass = v),
        new("muscleMass", "Kas kütlesi", "kg", m => m.MuscleMass, (m, v) => m.MuscleMass = v),
        new("musclePct", "Kas oranı", "%", m => m.MusclePct, (m, v) => m.MusclePct = v),
        new("visceralFat", "İç organ yağı", "", m => m.VisceralFat, (m, v) => m.VisceralFat = v, LowerIsBetter: true, Digits: 0),
        new("waterPct", "Su", "%", m => m.WaterPct, (m, v) => m.WaterPct = v),
        new("proteinPct", "Protein", "%", m => m.ProteinPct, (m, v) => m.ProteinPct = v),
        new("boneMass", "Kemik", "kg", m => m.BoneMass, (m, v) => m.BoneMass = v),
        new("bmr", "BMR (cihaz)", "kcal", m => m.Bmr, (m, v) => m.Bmr = v, Digits: 0),
        new("bmi", "BMI", "", m => m.Bmi, (m, v) => m.Bmi = v, LowerIsBetter: true),
        new("metabolicAge", "Metabolik yaş", "", m => m.MetabolicAge, (m, v) => m.MetabolicAge = v, LowerIsBetter: true, Digits: 0),
        new("bodyScore", "Vücut puanı", "", m => m.BodyScore, (m, v) => m.BodyScore = v, Digits: 0),
        new("heartRate", "Nabız", "bpm", m => m.HeartRate, (m, v) => m.HeartRate = v, Digits: 0),
    ];

    public string Format(double v) => Digits == 0 ? Logic.Fmt.Int(v) : Logic.Fmt.One(v);
}
