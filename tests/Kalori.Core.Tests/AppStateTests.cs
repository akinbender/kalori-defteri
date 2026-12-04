using System.Text.Json;
using Kalori.Core.Logic;
using Kalori.Core.Models;
using Kalori.Core.Services;

namespace Kalori.Core.Tests;

public class AppStateTests
{
    static async Task<(AppState State, FakePlatform Platform)> StartedAsync()
    {
        var platform = new FakePlatform();
        var state = new AppState(platform);
        await state.LoadAsync();
        await state.FinishSetupAsync();
        return (state, platform);
    }

    [Fact]
    public async Task First_run_with_no_data_asks_for_setup_and_seeds_nothing_personal()
    {
        var platform = new FakePlatform();
        var state = new AppState(platform);
        await state.LoadAsync();

        Assert.True(state.NeedsSetup);
        Assert.Empty(state.Entries);

        await state.FinishSetupAsync();

        Assert.False(state.NeedsSetup);
        Assert.Empty(state.Entries);
        Assert.Empty(state.Weights);
        Assert.Equal(2, state.Goals.Count);
        Assert.Equal(10, state.Quick.Count);

        var again = new AppState(platform);
        await again.LoadAsync();
        Assert.False(again.NeedsSetup);
        Assert.Equal(10, again.Quick.Count);
    }

    [Fact]
    public void Quick_add_defaults_match_the_brief()
    {
        var quick = Defaults.Quick();
        (string, double, double, double, double)[] expected =
        [
            ("Kahvaltı karışımı", 505, 37, 50, 17),
            ("Shake 2 ölçek + 400 ml süt", 408, 60, 21, 9),
            ("Shake 1 ölçek + 200 ml süt", 203, 30, 10, 5),
            ("Pirinç 80 g + tavuk 150 g + salata", 560, 54, 68, 6),
            ("Pirinç 80 g + beyaz balık + sebze + salata", 550, 48, 88, 4),
            ("Enginar + 4 sarma + 2 ton balığı", 535, 33, 27, 31),
            ("Meyve suyu 1 bardak", 65, 1, 15, 0),
            ("Fıstık 35 g", 205, 9, 6, 18),
            ("Efervesan tablet", 8, 0, 1, 0),
            ("Espresso", 3, 0, 0, 0),
        ];
        Assert.Equal(expected, quick.Select(q => (q.Name, q.Kcal, q.P, q.C, q.F)));
    }

    [Fact]
    public async Task Quick_add_goes_to_the_selected_day_and_can_be_undone()
    {
        var (state, platform) = await StartedAsync();
        state.SelectDate("2026-11-30");

        await state.QuickAddAsync(state.Quick[0]);

        var entry = Assert.Single(state.EntriesOn("2026-11-30"));
        Assert.Equal((Meals.Breakfast, 505d), (entry.Meal, entry.Kcal));
        Assert.Single(platform.Data[Stores.Entries]);

        await state.RunToastActionAsync();
        Assert.Empty(state.Entries);
        Assert.Empty(platform.Data[Stores.Entries]);
    }

    [Fact]
    public async Task Quick_item_without_a_meal_takes_the_meal_from_the_clock()
    {
        var (state, platform) = await StartedAsync();
        platform.HourValue = 19;

        await state.QuickAddAsync(state.Quick[3]);

        Assert.Equal(Meals.Dinner, state.Entries[0].Meal);
    }

    [Fact]
    public async Task Delete_can_be_undone()
    {
        var (state, platform) = await StartedAsync();
        var entry = state.NewEntry();
        entry.Desc = "Çorba"; entry.Kcal = 200;
        await state.SaveEntryAsync(entry);

        await state.DeleteEntryAsync(entry);
        Assert.Empty(state.Entries);
        Assert.Equal("Geri al", state.Toast!.ActionLabel);

        await state.RunToastActionAsync();
        Assert.Equal("Çorba", Assert.Single(state.Entries).Desc);
        Assert.Single(platform.Data[Stores.Entries]);
    }

    [Fact]
    public async Task Repeat_copies_an_old_entry_to_today()
    {
        var (state, _) = await StartedAsync();
        var old = new Entry { Date = "2026-11-25", Meal = Meals.Lunch, Desc = "Tavuk pilav", Kcal = 560, P = 54 };
        await state.SaveEntryAsync(old);

        await state.RepeatTodayAsync(old);

        var copy = Assert.Single(state.EntriesOn("2026-12-02"));
        Assert.NotEqual(old.Id, copy.Id);
        Assert.Equal(("Tavuk pilav", Meals.Lunch, 560d), (copy.Desc, copy.Meal, copy.Kcal));
        Assert.Single(state.EntriesOn("2026-11-25"));
    }

    [Fact]
    public async Task Any_entry_can_be_saved_as_a_quick_button()
    {
        var (state, _) = await StartedAsync();
        var entry = new Entry { Date = "2026-12-01", Meal = Meals.Snack, Desc = "Muz", Kcal = 105, C = 27 };
        await state.SaveEntryAsync(entry);

        await state.SaveAsQuickAsync(entry);

        var item = state.Quick[^1];
        Assert.Equal(("Muz", Meals.Snack, 105d, 27d), (item.Name, item.Meal, item.Kcal, item.C));
        Assert.Equal(11, state.Quick.Count);
    }

    [Fact]
    public async Task New_goal_only_applies_from_its_own_date()
    {
        var (state, _) = await StartedAsync();

        await state.SaveGoalAsync(new Goal { From = "2026-12-05", Kcal = 2250, P = 160, C = 240, F = 72 });

        Assert.Equal(2480, state.GoalFor("2026-11-22").Kcal);
        Assert.Equal(2360, state.GoalFor("2026-12-04").Kcal);
        Assert.Equal(2250, state.GoalFor("2026-12-05").Kcal);
        Assert.Equal(3, state.Goals.Count);
    }

    [Fact]
    public async Task The_last_goal_cannot_be_deleted()
    {
        var (state, _) = await StartedAsync();
        await state.DeleteGoalAsync(state.Goals[0]);
        await state.DeleteGoalAsync(state.Goals[0]);
        Assert.Single(state.Goals);
    }

    [Fact]
    public async Task Weight_for_the_same_day_replaces_the_old_one()
    {
        var (state, _) = await StartedAsync();
        await state.SaveWeightAsync("2026-11-28", 79.3);
        await state.SaveWeightAsync("2026-11-21", 79.8);
        await state.SaveWeightAsync("2026-11-28", 79.2);

        Assert.Equal([("2026-11-21", 79.8), ("2026-11-28", 79.2)], state.Weights.Select(w => (w.Date, w.Kg)));
    }

    [Fact]
    public async Task Importing_the_same_file_twice_adds_nothing_the_second_time()
    {
        var (state, _) = await StartedAsync();
        ImportResult Make()
        {
            var r = new ImportResult();
            r.Entries.Add(new Entry { Date = "2026-11-19", Meal = Meals.Dinner, Desc = "Balık", Kcal = 650, P = 38, C = 55, F = 31, Ts = 1 });
            r.Entries.Add(new Entry { Date = "2026-11-20", Meal = Meals.Breakfast, Desc = "Yulaf", Kcal = 480, P = 30, C = 55, F = 14, Ts = 2 });
            r.Weights.Add(new Weight { Date = "2026-11-21", Kg = 79.8 });
            r.Goals.Add(new Goal { From = "2026-11-21", Kcal = 2480, P = 160, C = 289, F = 76 });
            return r;
        }

        var first = await state.ImportAsync(Make());
        var second = await state.ImportAsync(Make());

        Assert.Equal(new ImportSummary(2, 0, 1, 1), first);
        Assert.Equal(new ImportSummary(0, 2, 1, 1), second);
        Assert.Equal(2, state.Entries.Count);
        Assert.Single(state.Weights);
        Assert.Equal(3, state.Goals.Count);
    }

    [Fact]
    public async Task Two_identical_entries_in_one_file_are_both_kept()
    {
        var (state, _) = await StartedAsync();
        ImportResult Make()
        {
            var r = new ImportResult();
            for (var i = 1; i <= 2; i++)
                r.Entries.Add(new Entry { Date = "2026-11-20", Meal = Meals.Drink, Desc = "Espresso", Kcal = 3, Ts = i });
            return r;
        }

        var first = await state.ImportAsync(Make());
        var second = await state.ImportAsync(Make());

        Assert.Equal(2, first.Entries);
        Assert.Equal((0, 2), (second.Entries, second.SkippedEntries));
        Assert.Equal(2, state.Entries.Count);
    }

    [Fact]
    public async Task Backup_round_trips_and_restore_replaces_everything()
    {
        var (state, _) = await StartedAsync();
        await state.SaveEntryAsync(new Entry { Date = "2026-12-01", Meal = Meals.Shake, Desc = "Shake", Kcal = 203, P = 30, C = 10, F = 5 });
        await state.SaveWeightAsync("2026-11-29", 79.1);
        var json = state.BackupJsonText();

        var (other, platform) = await StartedAsync();
        await other.SaveEntryAsync(new Entry { Date = "2026-12-02", Desc = "Silinecek", Kcal = 1 });
        var backup = AppState.ParseBackup(json);
        Assert.NotNull(backup);
        await other.RestoreAsync(backup);

        var entry = Assert.Single(other.Entries);
        Assert.Equal(("Shake", 203d, 30d), (entry.Desc, entry.Kcal, entry.P));
        Assert.Equal(79.1, Assert.Single(other.Weights).Kg);
        Assert.Equal(2, other.Goals.Count);
        Assert.Equal(10, other.Quick.Count);
        Assert.Single(platform.Data[Stores.Entries]);

        var reloaded = new AppState(platform);
        await reloaded.LoadAsync();
        Assert.Equal("Shake", Assert.Single(reloaded.Entries).Desc);
    }

    [Theory]
    [InlineData("bozuk")]
    [InlineData("{}")]
    [InlineData("""{ "app": "baska-uygulama", "entries": [] }""")]
    [InlineData("[1,2,3]")]
    public void A_file_that_is_not_a_backup_is_rejected(string json) => Assert.Null(AppState.ParseBackup(json));

    [Fact]
    public async Task Excel_export_has_the_seven_columns_in_order()
    {
        var (state, platform) = await StartedAsync();
        await state.SaveEntryAsync(new Entry { Date = "2026-12-01", Meal = Meals.Dinner, Desc = "Balık", Kcal = 650, P = 38, C = 55, F = 31 });
        await state.SaveEntryAsync(new Entry { Date = "2026-11-30", Meal = Meals.Breakfast, Desc = "Yulaf", Kcal = 480, P = 30, C = 55, F = 14 });

        await state.ExportXlsxAsync();

        var (name, rows) = Assert.Single(platform.SavedSheets);
        Assert.Equal("kalori-defteri-2026-12-02.xlsx", name);
        Assert.Equal(["Tarih", "Öğün", "İçerik", "Kalori", "Protein", "Karbonhidrat", "Yağ"], rows[0]);
        Assert.Equal(["30.11.2026", "Kahvaltı", "Yulaf", 480d, 30d, 55d, 14d], rows[1]);
        Assert.Equal("01.12.2026", rows[2][0]);
    }

    [Fact]
    public async Task When_the_day_rolls_over_the_view_follows_today()
    {
        var (state, platform) = await StartedAsync();
        platform.TodayValue = "2026-12-03";
        platform.Resume!();

        Assert.Equal("2026-12-03", state.Today);
        Assert.Equal("2026-12-03", state.Selected);
    }

    [Fact]
    public void Label_values_for_later_estimation_are_in_the_config_file()
    {
        var config = NutritionConfig.Load();

        var powder = config.Raw.GetProperty("products")[0];
        Assert.Equal(367, powder.GetProperty("kcal").GetDouble());
        Assert.Equal(75, powder.GetProperty("protein").GetDouble());
        Assert.Equal(41.9, config.Raw.GetProperty("products")[1].GetProperty("kcal").GetDouble());
        Assert.Equal(3, config.Raw.GetProperty("rules").GetArrayLength());
    }

    [Fact]
    public async Task Estimate_returns_nothing_when_the_service_is_unreachable()
    {
        // Hiçbir şeyin dinlemediği bir adres: hesaplama null döner, form elle doldurulur.
        var estimator = new Estimator(NutritionConfig.Load(), new HttpClient { BaseAddress = new Uri("http://127.0.0.1:9/") });

        Assert.False(await estimator.CheckAsync());
        Assert.Null(await estimator.EstimateAsync("80 g pirinç, 150 g tavuk", null, []));
    }

    [Fact]
    public void Library_items_use_library_values_and_others_keep_the_estimate()
    {
        var foods = Defaults.Foods();
        var meal = new MealResult("Shake", "", [
            new("Protein tozu", "varsayilan-protein-tozu", 32, "g", 0, 0, 0, 0),
            new("Muz", "", 120, "g", 107, 1.3, 27, 0.4),
        ]);

        var lines = EstimateMapping.Lines(meal, foods);

        Assert.Equal((117.4, false), (lines[0].Kcal, lines[0].Estimated));
        Assert.Equal((107d, true), (lines[1].Kcal, lines[1].Estimated));
    }
}
