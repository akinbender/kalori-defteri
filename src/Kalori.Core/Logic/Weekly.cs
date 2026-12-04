using Kalori.Core.Models;

namespace Kalori.Core.Logic;

public sealed record WeekSummary(
    DateOnly Start,
    DateOnly End,
    int LoggedDays,
    int CountedDays,
    Macros? Average,
    double AverageGoalKcal,
    double AverageGoalP,
    int Workouts,
    double WorkoutMinutes,
    double WorkoutBandKcal,
    double? AverageSteps,
    Weight? WeightEnd,
    double? WeightChange,
    BodyMeasurement? Body,
    BodyMeasurement? BodyBefore);

/// <summary>Pazartesi başlayan haftalık özet (Excel'deki Antrenman haftalık özeti gibi).</summary>
public static class Weekly
{
    public static DateOnly WeekStart(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    public static WeekSummary Summarize(DateOnly anyDay, DateOnly today,
        IReadOnlyList<Entry> entries, IReadOnlyList<Goal> goals, IReadOnlyList<Weight> weights,
        IReadOnlyList<BodyMeasurement> body, IReadOnlyList<Workout> workouts, IReadOnlyList<StepDay> steps)
    {
        var start = WeekStart(anyDay);
        var end = start.AddDays(6);
        string s = Dates.Iso(start), e = Dates.Iso(end);
        bool In(string date) => string.CompareOrdinal(date, s) >= 0 && string.CompareOrdinal(date, e) <= 0;

        var byDay = entries.Where(x => In(x.Date)).GroupBy(x => x.Date).ToDictionary(g => g.Key, g => Calc.Total(g));
        Macros sum = default;
        int counted = 0;
        double goalKcal = 0, goalP = 0; int goalDays = 0;
        for (var d = start; d <= end && d <= today; d = d.AddDays(1))
        {
            var key = Dates.Iso(d);
            var goal = Calc.GoalFor(goals, key);
            goalKcal += goal.Kcal; goalP += goal.P; goalDays++;
            var total = byDay.GetValueOrDefault(key);
            if (d == today || total.Kcal < goal.Kcal * Calc.IncompleteBelow) continue;
            sum += total; counted++;
        }
        Macros? avg = counted == 0 ? null : new Macros(sum.Kcal / counted, sum.P / counted, sum.C / counted, sum.F / counted);

        var wk = workouts.Where(w => In(w.Date)).ToList();
        var st = steps.Where(x => In(x.Date) && x.Steps > 0).ToList();

        var sortedW = weights.OrderBy(w => w.Date, StringComparer.Ordinal).ToList();
        var weightEnd = sortedW.LastOrDefault(w => In(w.Date));
        var weightBefore = sortedW.LastOrDefault(w => string.CompareOrdinal(w.Date, s) < 0);
        double? change = weightEnd is not null && weightBefore is not null ? Math.Round(weightEnd.Kg - weightBefore.Kg, 2) : null;

        var sortedB = body.OrderBy(b => b.Date, StringComparer.Ordinal).ThenBy(b => b.Time, StringComparer.Ordinal).ToList();
        var bodyEnd = sortedB.LastOrDefault(b => In(b.Date));
        var bodyBefore = bodyEnd is null ? null : sortedB.LastOrDefault(b => string.CompareOrdinal(b.Date, bodyEnd.Date) < 0 && b.Fasted);

        return new WeekSummary(start, end, byDay.Count, counted, avg,
            goalDays == 0 ? 0 : goalKcal / goalDays, goalDays == 0 ? 0 : goalP / goalDays,
            wk.Count, wk.Sum(w => w.Minutes), wk.Sum(w => w.BandKcal ?? 0),
            st.Count == 0 ? null : st.Average(x => x.Steps),
            weightEnd, change, bodyEnd, bodyBefore);
    }
}
