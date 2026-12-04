using Kalori.Core.Logic;
using Kalori.Core.Models;
using Kalori.Core.Services;

namespace Kalori.Core.Tests;

public class CalcTests
{
    static readonly List<Goal> Goals = Defaults.Goals();

    [Theory]
    [InlineData("2026-11-01", 2480)]   // ilk hedeften önce: ilk hedef
    [InlineData("2026-11-19", 2480)]
    [InlineData("2026-11-27", 2480)]
    [InlineData("2026-11-28", 2360)]   // başlangıç günü dahil
    [InlineData("2027-01-15", 2360)]
    public void Goal_is_the_latest_one_starting_on_or_before_the_day(string date, double kcal) =>
        Assert.Equal(kcal, Calc.GoalFor(Goals, date).Kcal);

    [Fact]
    public void A_new_goal_does_not_change_earlier_days()
    {
        var goals = Defaults.Goals();
        goals.Add(new Goal { From = "2026-12-05", Kcal = 2200, P = 165, C = 230, F = 70 });

        Assert.Equal(2480, Calc.GoalFor(goals, "2026-11-20").Kcal);
        Assert.Equal(2360, Calc.GoalFor(goals, "2026-12-04").Kcal);
        Assert.Equal(2200, Calc.GoalFor(goals, "2026-12-05").Kcal);
        Assert.Equal(165, Calc.GoalFor(goals, "2026-12-20").P);
    }

    [Fact]
    public void Starting_goals_match_the_brief()
    {
        var first = Calc.GoalFor(Goals, "2026-11-19");
        Assert.Equal((2480, 160, 289, 76), (first.Kcal, first.P, first.C, first.F));
        var second = Calc.GoalFor(Goals, "2026-11-28");
        Assert.Equal((2360, 160, 259, 76), (second.Kcal, second.P, second.C, second.F));
    }

    [Theory]
    [InlineData(2360, 2360, false)]
    [InlineData(2478, 2360, false)]   // tam %105: kırmızı değil
    [InlineData(2479, 2360, true)]    // %105'in üstü
    [InlineData(1000, 2360, false)]
    public void Bar_turns_red_only_above_five_percent_over(double value, double goal, bool over) =>
        Assert.Equal(over, Calc.Bar(value, goal).Over);

    [Fact]
    public void Protein_never_turns_red()
    {
        Assert.False(Calc.Bar(260, 160, neverOver: true).Over);
        Assert.Equal(163, Calc.Bar(260, 160, neverOver: true).Percent);
    }

    [Fact]
    public void Bar_with_no_goal_is_empty_and_not_over()
    {
        var bar = Calc.Bar(500, 0);
        Assert.Equal(0, bar.Ratio);
        Assert.False(bar.Over);
    }

    [Fact]
    public void Totals_add_up()
    {
        Entry[] entries =
        [
            new() { Kcal = 505, P = 37, C = 50, F = 17 },
            new() { Kcal = 408, P = 60, C = 21, F = 9 },
        ];
        Assert.Equal(new Macros(913, 97, 71, 26), Calc.Total(entries));
    }

    [Fact]
    public void History_covers_fourteen_days_newest_first_with_each_days_own_goal()
    {
        var today = new DateOnly(2026, 12, 2);
        var history = Calc.History([], Goals, today);

        Assert.Equal(14, history.Days.Count);
        Assert.Equal(today, history.Days[0].Date);
        Assert.Equal(new DateOnly(2026, 11, 19), history.Days[13].Date);
        Assert.Equal(2360, history.Days[0].Goal.Kcal);
        Assert.Equal(2360, history.Days[4].Goal.Kcal);    // 28 Kasım
        Assert.Equal(2480, history.Days[5].Goal.Kcal);    // 27 Kasım
    }

    [Fact]
    public void Average_leaves_out_today_and_days_under_half_the_goal()
    {
        var today = new DateOnly(2026, 12, 2);
        Entry[] entries =
        [
            new() { Date = "2026-12-02", Kcal = 2000, P = 100 },   // bugün: sayılmaz
            new() { Date = "2026-12-01", Kcal = 2400, P = 180 },
            new() { Date = "2026-11-30", Kcal = 1179, P = 90 },    // 2360'ın yarısının altı: eksik
            new() { Date = "2026-11-29", Kcal = 1180, P = 60 },    // tam yarısı: sayılır
            new() { Date = "2026-11-10", Kcal = 9999, P = 999 },   // pencerenin dışında
        ];

        var history = Calc.History(entries, Goals, today);

        Assert.Equal(DayNote.Today, history.Days[0].Note);
        Assert.Equal(DayNote.Counted, history.Days[1].Note);
        Assert.Equal(DayNote.Incomplete, history.Days[2].Note);
        Assert.Equal(DayNote.Counted, history.Days[3].Note);
        Assert.Equal(DayNote.Incomplete, history.Days[4].Note);   // kayıtsız gün
        Assert.Equal(2, history.CountedDays);
        Assert.Equal(1790, history.Average!.Value.Kcal);
        Assert.Equal(120, history.Average!.Value.P);
    }

    [Fact]
    public void Average_is_missing_when_no_day_counts()
    {
        var history = Calc.History([new Entry { Date = "2026-12-02", Kcal = 2000 }], Goals, new DateOnly(2026, 12, 2));
        Assert.Null(history.Average);
        Assert.Equal(0, history.CountedDays);
    }

    [Theory]
    [InlineData(7, Meals.Breakfast)]
    [InlineData(10, Meals.Breakfast)]
    [InlineData(11, Meals.Lunch)]
    [InlineData(13, Meals.Lunch)]
    [InlineData(16, Meals.Snack)]
    [InlineData(19, Meals.Dinner)]
    [InlineData(23, Meals.Snack)]
    [InlineData(2, Meals.Snack)]
    public void Meal_follows_the_clock(int hour, string meal) => Assert.Equal(meal, Meals.ForHour(hour));

    [Theory]
    [InlineData("akşam yemeği", Meals.Dinner)]
    [InlineData(" İçecek ", Meals.Drink)]
    [InlineData("OGLE YEMEGI", Meals.Lunch)]
    [InlineData("", Meals.Snack)]
    [InlineData("Brunch", "Brunch")]
    public void Meal_names_are_normalised(string raw, string meal) => Assert.Equal(meal, Meals.Normalize(raw));

    [Fact]
    public void Excel_serial_becomes_a_date()
    {
        Assert.Equal(new DateOnly(2026, 11, 19), Dates.FromExcelSerial(46345));
        Assert.Equal(new DateOnly(2026, 11, 28), Dates.FromExcelSerial(46354));
    }

    [Theory]
    [InlineData("79,4", true, 79.4)]
    [InlineData("79.4", true, 79.4)]
    [InlineData("", true, 0)]
    [InlineData(" 505 ", true, 505)]
    [InlineData("abc", false, 0)]
    [InlineData("-5", false, 0)]
    public void Numbers_accept_comma_or_dot(string text, bool ok, double value)
    {
        Assert.Equal(ok, Fmt.TryParse(text, out var parsed));
        if (ok) Assert.Equal(value, parsed, 3);
    }

    [Fact]
    public void Turkish_formatting()
    {
        var d = new DateOnly(2026, 12, 2);
        Assert.Equal("Çarşamba", Dates.Weekday(d));
        Assert.Equal("2 Aralık 2026", Dates.Long(d));
        Assert.Equal("02.12.2026", Dates.Dotted(d));
        Assert.Equal("Bugün", Dates.Title(d, d));
        Assert.Equal("Dün", Dates.Title(d.AddDays(-1), d));
        Assert.Equal("28 Kasım", Dates.Title(new DateOnly(2026, 11, 28), d));
        Assert.Equal("79,4", Fmt.One(79.39999999999999));
        Assert.Equal("−0,5", Fmt.Signed(-0.5));
        Assert.Equal("+0,3", Fmt.Signed(0.3));
        Assert.Equal("2360", Fmt.Int(2360.4));
    }
}
