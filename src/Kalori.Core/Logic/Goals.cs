using Kalori.Core.Models;

namespace Kalori.Core.Logic;

/// <summary>Hesabın ara değerleri; ekranda "nasıl hesaplandı" diye gösterilir.</summary>
public sealed record GoalCalc(Goal Goal, double Bmr, string BmrMethod, double Maintenance, double WeightKg, double? LeanKg);

/// <summary>
/// Excel'deki Profil sayfasının formülü:
/// BMR = 370 + 21,6 × yağsız kütle (Katch-McArdle; yağsız kütle yoksa Mifflin-St Jeor),
/// bakım = BMR × aktivite, hedef = bakım × (1 - açık) onlara yuvarlanır,
/// protein = kilo × g/kg onlara yuvarlanır, yağ = kilo × g/kg, karbonhidrat = kalan kalori / 4.
/// </summary>
public static class GoalFormula
{
    public static GoalCalc Compute(Profile profile, double weightKg, double? leanKg, string from)
    {
        double bmr;
        string method;
        if (leanKg is { } lean and > 0)
        {
            bmr = 370 + 21.6 * lean;
            method = "Katch-McArdle (yağsız kütle)";
        }
        else
        {
            bmr = 10 * weightKg + 6.25 * profile.HeightCm - 5 * profile.Age + profile.SexOffset;
            method = "Mifflin-St Jeor";
        }
        var maintenance = bmr * profile.Activity;
        var kcal = RoundTo(maintenance * (1 - profile.Deficit), 10);
        var protein = RoundTo(weightKg * profile.ProteinPerKg, 10);
        var fat = Math.Round(weightKg * profile.FatPerKg, MidpointRounding.AwayFromZero);
        var carbs = Math.Max(0, Math.Round((kcal - protein * 4 - fat * 9) / 4, MidpointRounding.AwayFromZero));
        var goal = new Goal { From = from, Kcal = kcal, P = protein, C = carbs, F = fat };
        return new GoalCalc(goal, bmr, method, maintenance, weightKg, leanKg);
    }

    static double RoundTo(double v, double step) => Math.Round(v / step, MidpointRounding.AwayFromZero) * step;

    public static bool SameTargets(Goal a, Goal b) => a.Kcal == b.Kcal && a.P == b.P && a.C == b.C && a.F == b.F;
}
