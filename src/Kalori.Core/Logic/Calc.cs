using Kalori.Core.Models;

namespace Kalori.Core.Logic;

/// <summary>Bir değerin hedefe göre durumu: oran ve kırmızıya dönüp dönmeyeceği.</summary>
public readonly record struct BarState(double Value, double Goal, double Ratio, bool Over)
{
    public int Percent => (int)Math.Round(Ratio * 100, MidpointRounding.AwayFromZero);
}

public enum DayNote { Counted, Today, Incomplete }

public sealed record DayStat(DateOnly Date, Macros Total, Goal Goal, DayNote Note);

public sealed record HistoryResult(IReadOnlyList<DayStat> Days, Macros? Average, int CountedDays);

public static class Calc
{
    /// <summary>Hedefin %5'inden fazla aşım kırmızıdır.</summary>
    public const double OverTolerance = 1.05;

    /// <summary>Hedefin yarısının altında kalan gün eksik kaydedilmiş sayılır.</summary>
    public const double IncompleteBelow = 0.5;

    public static readonly Goal FallbackGoal = new() { From = "2026-11-19", Kcal = 2480, P = 160, C = 289, F = 76 };

    /// <summary>
    /// O gün geçerli hedef: başlangıcı o günden sonra olmayan en yeni hedef.
    /// Gün ilk hedeften de eskiyse ilk hedef kullanılır.
    /// </summary>
    public static Goal GoalFor(IEnumerable<Goal> goals, string date)
    {
        Goal? best = null, earliest = null;
        foreach (var g in goals)
        {
            if (earliest is null || string.CompareOrdinal(g.From, earliest.From) < 0) earliest = g;
            if (string.CompareOrdinal(g.From, date) <= 0 &&
                (best is null || string.CompareOrdinal(g.From, best.From) > 0)) best = g;
        }
        return best ?? earliest ?? FallbackGoal;
    }

    public static Macros Total(IEnumerable<Entry> entries)
    {
        double k = 0, p = 0, c = 0, f = 0;
        foreach (var e in entries) { k += e.Kcal; p += e.P; c += e.C; f += e.F; }
        return new Macros(k, p, c, f);
    }

    /// <param name="neverOver">Protein için true: aşım kırmızı olmaz.</param>
    public static BarState Bar(double value, double goal, bool neverOver = false)
    {
        var ratio = goal > 0 ? value / goal : 0;
        var over = !neverOver && goal > 0 && value > goal * OverTolerance;
        return new BarState(value, goal, ratio, over);
    }

    /// <summary>
    /// Bugünle biten son <paramref name="days"/> gün, en yeni gün başta.
    /// Ortalamaya bugün ve hedefin yarısının altında kalan günler katılmaz.
    /// </summary>
    public static HistoryResult History(IEnumerable<Entry> entries, IReadOnlyCollection<Goal> goals, DateOnly today, int days = 14)
    {
        var byDate = entries.GroupBy(e => e.Date).ToDictionary(g => g.Key, g => Total(g));
        var list = new List<DayStat>(days);
        Macros sum = default;
        var counted = 0;
        for (var i = 0; i < days; i++)
        {
            var d = today.AddDays(-i);
            var key = Dates.Iso(d);
            var total = byDate.GetValueOrDefault(key);
            var goal = GoalFor(goals, key);
            var note = i == 0 ? DayNote.Today
                : total.Kcal < goal.Kcal * IncompleteBelow ? DayNote.Incomplete
                : DayNote.Counted;
            if (note == DayNote.Counted) { sum += total; counted++; }
            list.Add(new DayStat(d, total, goal, note));
        }
        Macros? avg = counted == 0 ? null
            : new Macros(sum.Kcal / counted, sum.P / counted, sum.C / counted, sum.F / counted);
        return new HistoryResult(list, avg, counted);
    }

    /// <summary>İki kayıt aynı içerikte mi (içe aktarmada çift kaydı önlemek için).</summary>
    public static string Signature(Entry e) =>
        $"{e.Date}|{e.Meal}|{e.Desc.Trim()}|{Fmt.Num(e.Kcal)}|{Fmt.Num(e.P)}|{Fmt.Num(e.C)}|{Fmt.Num(e.F)}";
}
