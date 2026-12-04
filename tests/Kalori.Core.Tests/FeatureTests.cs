using System.Text.Json;
using Kalori.Core.Logic;
using Kalori.Core.Models;
using Kalori.Core.Services;

namespace Kalori.Core.Tests;

public class GoalFormulaTests
{
    // Uydurma bir kişi: 80 kg, yağsız kütle 62 kg, 175 cm, 30 yaş.
    static readonly Profile P = new() { HeightCm = 175, Age = 30, SexOffset = 5 };

    [Fact]
    public void Matches_the_spreadsheet_formula()
    {
        // BMR = 370 + 21,6 × 62 = 1709,2; bakım = × 1,525 = 2606,53; hedef = × 0,85 = 2215,6 -> 2220
        // P = 80 × 1,8 = 144 -> 140; Y = 80 × 0,85 = 68; K = (2220 - 560 - 612) / 4 = 262
        var calc = GoalFormula.Compute(P, 80, 62, "2026-11-29");

        Assert.Equal(1709.2, calc.Bmr, 2);
        Assert.Equal(2606.53, calc.Maintenance, 2);
        Assert.Equal((2220d, 140d, 262d, 68d), (calc.Goal.Kcal, calc.Goal.P, calc.Goal.C, calc.Goal.F));
        Assert.StartsWith("Katch", calc.BmrMethod);
    }

    [Fact]
    public void Without_lean_mass_uses_mifflin_st_jeor()
    {
        // 10*80 + 6.25*175 - 5*30 + 5 = 1748.75
        var calc = GoalFormula.Compute(P, 80, null, "2026-12-05");
        Assert.Equal(1748.75, calc.Bmr, 2);
        Assert.Equal("Mifflin-St Jeor", calc.BmrMethod);
    }

    [Fact]
    public void Lower_weight_and_lean_mass_lower_the_targets()
    {
        var calc = GoalFormula.Compute(P, 78.0, 61.0, "2026-12-05");
        // BMR 1687,6 × 1,525 × 0,85 = 2187,6 -> 2190; P 140,4 -> 140; Y 66,3 -> 66; K (2190-560-594)/4 = 259
        Assert.Equal((2190d, 140d, 259d, 66d), (calc.Goal.Kcal, calc.Goal.P, calc.Goal.C, calc.Goal.F));
    }
}

public class FoodMathTests
{
    static readonly List<Food> Foods =
    [
        .. Defaults.Foods(),
        new() { Id = "yulaf", Name = "Yulaf ezmesi", Aliases = ["yulaf"], Kcal = 372, P = 13, C = 60, F = 7 },
        new() { Id = "yumurta", Name = "Yumurta", Kcal = 143, P = 12.6, C = 0.7, F = 9.5, Units = [new("adet", 50)] },
        new() { Id = "pirinc", Name = "Pirinç (çiğ)", Aliases = ["pirinç", "pilavlık pirinç"], Kcal = 357, P = 7, C = 79, F = 0.6 },
    ];

    [Fact]
    public void Grams_and_named_units_are_converted()
    {
        var parts = FoodMath.Parse("45 g yulaf, 1 ölçek protein tozu, 200 ml proteinli süt", Foods);

        Assert.Equal(3, parts.Count);
        Assert.Equal(("yulaf", 45d), (parts[0].Food!.Id, parts[0].Amount!.Value));
        Assert.Equal(("varsayilan-protein-tozu", 32d), (parts[1].Food!.Id, parts[1].Amount!.Value));
        Assert.Equal(("varsayilan-proteinli-sut", 200d), (parts[2].Food!.Id, parts[2].Amount!.Value));
    }

    [Fact]
    public void Count_without_unit_uses_the_foods_own_unit()
    {
        var parts = FoodMath.Parse("2 yumurta ve 80 gr pirinç", Foods);
        Assert.Equal(("yumurta", 100d), (parts[0].Food!.Id, parts[0].Amount!.Value));
        Assert.Equal(("pirinc", 80d), (parts[1].Food!.Id, parts[1].Amount!.Value));
    }

    [Fact]
    public void Quantity_can_come_after_the_name()
    {
        var part = Assert.Single(FoodMath.Parse("yulaf 50g", Foods));
        Assert.Equal(("yulaf", 50d), (part.Food!.Id, part.Amount!.Value));
    }

    [Fact]
    public void Longest_name_wins_so_protein_milk_is_not_plain_milk()
    {
        Assert.Equal("varsayilan-proteinli-sut", FoodMath.Find("proteinli süt", Foods)!.Id);
        Assert.Equal("varsayilan-yarim-yagli-sut", FoodMath.Find("süt", Foods)!.Id);
    }

    [Fact]
    public void Unknown_food_is_returned_without_a_match()
    {
        var parts = FoodMath.Parse("45 g yulaf, 1 dilim karpuz", Foods);
        Assert.NotNull(parts[0].Food);
        Assert.Null(parts[1].Food);
        Assert.Equal("1 dilim karpuz", parts[1].Text);
    }

    [Fact]
    public void Lines_scale_label_values_by_amount()
    {
        var powder = Foods[0];
        var line = FoodMath.Line(powder, 1, "ölçek", 32);
        Assert.Equal((117.4, 24d, 1.9, 1d), (line.Kcal, line.P, line.C, line.F));

        var total = FoodMath.Sum([line, FoodMath.Line(Foods[1], 100, "g", 100)]);
        Assert.Equal(159, total.Kcal);   // 117,4 + 41,9
        Assert.Equal(27, total.P);
    }
}

public class WeeklyTests
{
    [Fact]
    public void Week_starts_on_monday()
    {
        Assert.Equal(new DateOnly(2026, 11, 30), Weekly.WeekStart(new DateOnly(2026, 12, 3)));   // Perşembe
        Assert.Equal(new DateOnly(2026, 11, 30), Weekly.WeekStart(new DateOnly(2026, 11, 30)));
        Assert.Equal(new DateOnly(2026, 11, 23), Weekly.WeekStart(new DateOnly(2026, 11, 29)));  // Pazar
    }

    [Fact]
    public void Summary_counts_full_days_training_steps_and_weight_change()
    {
        var goals = Defaults.Goals();
        Entry[] entries =
        [
            new() { Date = "2026-11-23", Kcal = 2400, P = 180 },
            new() { Date = "2026-11-24", Kcal = 2200, P = 160 },
            new() { Date = "2026-11-25", Kcal = 900, P = 50 },   // eksik gün
        ];
        Weight[] weights = [new() { Date = "2026-11-21", Kg = 80.0 }, new() { Date = "2026-11-29", Kg = 79.3 }];
        Workout[] workouts = [new() { Date = "2026-11-24", Minutes = 40, BandKcal = 210 }, new() { Date = "2026-11-24", Minutes = 25, BandKcal = 250 }];
        StepDay[] steps = [new() { Date = "2026-11-24", Steps = 12000 }, new() { Date = "2026-11-25", Steps = 9000 }];

        var w = Weekly.Summarize(new DateOnly(2026, 11, 26), new DateOnly(2026, 12, 3), entries, goals, weights, [], workouts, steps);

        Assert.Equal((new DateOnly(2026, 11, 23), new DateOnly(2026, 11, 29)), (w.Start, w.End));
        Assert.Equal((3, 2), (w.LoggedDays, w.CountedDays));
        Assert.Equal(2300, w.Average!.Value.Kcal);
        Assert.Equal((2, 65d, 460d), (w.Workouts, w.WorkoutMinutes, w.WorkoutBandKcal));
        Assert.Equal(10500, w.AverageSteps);
        Assert.Equal(-0.7, w.WeightChange!.Value, 2);
        // 23-27 Kasım 2480, 28-29 Kasım 2360
        Assert.Equal((2480 * 5 + 2360 * 2) / 7.0, w.AverageGoalKcal, 3);
    }
}

public class BodyAndGoalTests
{
    static async Task<(AppState State, FakePlatform Platform)> StartedAsync(string today = "2026-12-05")
    {
        var platform = new FakePlatform { TodayValue = today };
        var state = new AppState(platform);
        await state.LoadAsync();
        await state.FinishSetupAsync();
        return (state, platform);
    }

    [Fact]
    public async Task Fasted_weigh_in_on_saturday_sets_a_new_goal_from_that_day()
    {
        var (state, _) = await StartedAsync();
        var m = new BodyMeasurement { Date = "2026-12-05", Fasted = true, Weight = 78.0, FatMass = 17.0 };   // Cumartesi

        var calc = await state.SaveBodyAsync(m);

        Assert.NotNull(calc);
        Assert.Equal(61.0, m.LeanMass);
        Assert.Equal(2360, state.GoalFor("2026-12-04").Kcal);     // eski günler değişmez
        Assert.Equal((2190d, 66d), (state.GoalFor("2026-12-05").Kcal, state.GoalFor("2026-12-05").F));
        Assert.Equal(78.0, state.Weights.Single(w => w.Date == "2026-12-05").Kg);
        Assert.StartsWith("Yeni hedef", state.Toast!.Text);

        await state.RunToastActionAsync();                       // geri al
        Assert.Equal(2360, state.GoalFor("2026-12-05").Kcal);
    }

    [Fact]
    public async Task Non_fasted_measurement_never_changes_goals()
    {
        var (state, _) = await StartedAsync();
        await state.SaveBodyAsync(new BodyMeasurement { Date = "2026-12-05", Fasted = false, Weight = 77.0, FatMass = 17 });
        Assert.Equal(2, state.Goals.Count);
        Assert.DoesNotContain(state.Weights, w => w.Date == "2026-12-05");
    }

    [Fact]
    public async Task Make_up_weigh_in_counts_once_per_week()
    {
        var (state, _) = await StartedAsync("2026-12-06");
        // Cumartesi kaçtı, Pazar aç ölçüm: hedef konur.
        Assert.NotNull(await state.SaveBodyAsync(new BodyMeasurement { Date = "2026-12-06", Fasted = true, Weight = 78.0, FatMass = 17 }));
        // Salı yine aç ölçüm: aynı hafta içinde ikinci hedef konmaz.
        Assert.False(state.ShouldSetGoal(new BodyMeasurement { Date = "2026-12-08", Fasted = true, Weight = 77.5, FatMass = 16.8 }));
    }

    [Fact]
    public async Task Auto_goals_can_be_turned_off()
    {
        var (state, _) = await StartedAsync();
        var p = state.Profile.Clone(); p.AutoGoals = false;
        await state.SaveProfileAsync(p);
        Assert.Null(await state.SaveBodyAsync(new BodyMeasurement { Date = "2026-12-05", Fasted = true, Weight = 78, FatMass = 17 }));
        Assert.Equal(2, state.Goals.Count);
    }

    [Fact]
    public async Task Foods_are_seeded_once_and_survive_a_reload()
    {
        var (state, platform) = await StartedAsync();
        Assert.Equal(4, state.Foods.Count);
        await state.DeleteFoodAsync(state.Foods[0]);

        var again = new AppState(platform);
        await again.LoadAsync();
        Assert.Equal(3, again.Foods.Count);   // silinen geri gelmez
    }

    [Fact]
    public async Task Backup_v2_round_trips_new_collections()
    {
        var (state, _) = await StartedAsync();
        await state.SaveBodyAsync(new BodyMeasurement { Date = "2026-11-29", Weight = 79.1, FatMass = 16.8, MuscleMass = 58.2, VisceralFat = 7 });
        await state.SaveWorkoutAsync(new Workout { Date = "2026-11-30", Type = "Ağırlık", Minutes = 40 });
        await state.SaveStepsAsync(new StepDay { Date = "2026-11-30", Steps = 11500 });
        await state.SaveFoodAsync(new Food { Name = "Yulaf", Kcal = 372 });

        var (other, _) = await StartedAsync();
        await other.RestoreAsync(AppState.ParseBackup(state.BackupJsonText())!);

        Assert.Equal(58.2, Assert.Single(other.Body).MuscleMass);
        Assert.Single(other.Workouts);
        Assert.Equal(11500, Assert.Single(other.Steps).Steps);
        Assert.Contains(other.Foods, f => f.Name == "Yulaf");
    }
}

public class ImportMoreTests
{
    [Fact]
    public void Body_composition_training_steps_and_profile_are_read_by_their_headers()
    {
        var weights = new List<object?[]>
        {
            new object?[] { "Haftalık Kilo Takibi" }, new object?[] { }, new object?[] { "1) Haftalık tartı" },
            new object?[] { "Tarih", "Kilo (kg)" }, new object?[] { 46347, 79.8 },
            new object?[] { }, new object?[] { "2) Vücut kompozisyonu (Xiaomi S400)" },
            new object?[] { "Ölçüm tarihi", "Yağ kütlesi (kg)", "Yağ oranı (%)", "Yağsız kütle (kg)", "Kas kütlesi (kg)", "Cihaz BMR (kcal)", "İç organ yağı", "Not" },
            new object?[] { 46354, 18.0, 23.0, 60.30000000000001, 57.0, 1680, 8, "öğleden sonra, aç karnına değil" },
            new object?[] { 46355, 17.6, 22.6, 60.1, 56.8, 1675, 8, "Pazar, aç karnına" },
        };
        var training = new List<object?[]>
        {
            new object?[] { "Antrenman Kaydı" }, new object?[] { }, new object?[] { "1) Antrenman günlüğü" },
            new object?[] { "Tarih", "Antrenman türü", "Süre (dk)", "Ort. nabız (bpm)", "Bileklik kalorisi (kcal)", "Not" },
            new object?[] { 46356, "Ağırlık antrenmanı", 40, 100, 210, "maks. nabız 130" },
            new object?[] { 46356, "Koşu bandı kardiyo", 25, 120, 250, "3.000 adım" },
            new object?[] { }, new object?[] { "2) Haftalık özet" },
            new object?[] { "Hafta başı (pazartesi)", "Antrenman sayısı" }, new object?[] { 46356, 4 },
            new object?[] { }, new object?[] { "3) Günlük adım ve bileklik toplamı" },
            new object?[] { "Tarih", "Adım", "Mesafe (km)", "Bileklik günlük toplam kcal" },
            new object?[] { 46356, 12000, 9.5, 2100 },
            new object?[] { 46357, 9000, 7.2, 1900 },
        };
        var profile = new List<object?[]>
        {
            new object?[] { "Profil ve Hedef Hesabı" }, new object?[] { }, new object?[] { "Girdiler" },
            new object?[] { "Kilo (kg)", 77.7 }, new object?[] { "Boy (cm)", 175 }, new object?[] { "Yaş", 30 },
            new object?[] { "Cinsiyet düzeltmesi (erkek +5, kadın -161)", 5 }, new object?[] { "Aktivite çarpanı", 1.525 },
            new object?[] { "Kalori açığı", 0.15 }, new object?[] { "Protein (g/kg)", 1.8 }, new object?[] { "Yağ (g/kg)", 0.85 },
        };
        var json = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["Günlük Kayıt"] = new List<object?[]>(), ["Kilo Takibi"] = weights, ["Profil"] = profile, ["Antrenman"] = training,
        });

        var r = XlsxImport.Parse(JsonDocument.Parse(json).RootElement);

        Assert.Single(r.Weights);
        Assert.Equal(2, r.Body.Count);
        var first = r.Body[0];
        Assert.Equal(("2026-11-28", false), (first.Date, first.Fasted));
        Assert.Equal(78.3, first.Weight!.Value, 2);   // yağ + yağsız kütle
        var second = r.Body[1];
        Assert.Equal(("2026-11-29", true, 60.1, 56.8, 1675d, 8d), (second.Date, second.Fasted, second.LeanMass!.Value, second.MuscleMass!.Value, second.Bmr!.Value, second.VisceralFat!.Value));
        Assert.Equal(77.7, second.Weight!.Value, 2);

        Assert.Equal(2, r.Workouts.Count);
        Assert.Equal(("2026-11-30", "Ağırlık antrenmanı", 40d, 100d, 210d), (r.Workouts[0].Date, r.Workouts[0].Type, r.Workouts[0].Minutes, r.Workouts[0].AvgHr!.Value, r.Workouts[0].BandKcal!.Value));

        Assert.Equal(2, r.Steps.Count);
        Assert.Equal((12000d, 9.5), (r.Steps[0].Steps, r.Steps[0].Km!.Value));

        Assert.NotNull(r.Profile);
        Assert.Equal((175d, 30d, 1.525, 0.15, 1.8, 0.85), (r.Profile!.HeightCm, r.Profile.Age, r.Profile.Activity, r.Profile.Deficit, r.Profile.ProteinPerKg, r.Profile.FatPerKg));
    }
}

public class FormatMoreTests
{
    [Fact]
    public void Form_fields_keep_three_decimals_so_activity_survives_a_save()
    {
        Assert.Equal("1,525", Fmt.Field(1.525));
        Assert.True(Fmt.TryParse(Fmt.Field(1.525), out var v));
        Assert.Equal(1.525, v);
        Assert.Equal("41,9", Fmt.Dec(41.9));
    }
}
