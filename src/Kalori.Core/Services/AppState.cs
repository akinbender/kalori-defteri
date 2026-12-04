using System.Text.Json;
using Kalori.Core.Logic;
using Kalori.Core.Models;

namespace Kalori.Core.Services;

public enum Tab { Day, History, Weight, Settings }

public sealed record Toast(string Text, string? ActionLabel = null, Func<Task>? Action = null);

public sealed record ImportSummary(int Entries, int SkippedEntries, int Weights, int Goals,
    int Body = 0, int Workouts = 0, int Steps = 0, bool Profile = false);

/// <summary>
/// Uygulamanın bellekteki durumu. Açılışta her şey IndexedDB'den okunur (tek kullanıcı, küçük veri);
/// her değişiklik hem belleğe hem depoya yazılır.
/// </summary>
public sealed class AppState(IPlatform platform)
{
    const string MetaStarted = "started";
    const string MetaTheme = "theme";
    const string MetaProfile = "profile";
    const string MetaFoodsSeeded = "foodsSeeded";
    const string BackupApp = "kalori-defteri";

    static readonly JsonSerializerOptions BackupJson = new() { WriteIndented = true };

    public List<Entry> Entries { get; private set; } = [];
    public List<Weight> Weights { get; private set; } = [];
    public List<Goal> Goals { get; private set; } = [];
    public List<QuickItem> Quick { get; private set; } = [];
    public List<Food> Foods { get; private set; } = [];
    public List<BodyMeasurement> Body { get; private set; } = [];
    public List<Workout> Workouts { get; private set; } = [];
    public List<StepDay> Steps { get; private set; } = [];
    public Profile Profile { get; private set; } = new();

    public bool Loaded { get; private set; }

    /// <summary>İlk açılış: veri yok, içe aktarma ekranı gösterilir.</summary>
    public bool NeedsSetup { get; private set; }
    public bool Persisted { get; private set; }
    public string Theme { get; private set; } = "system";

    public string Today { get; private set; } = "";
    public string Selected { get; private set; } = "";
    public Tab Tab { get; private set; } = Tab.Day;
    public Toast? Toast { get; private set; }

    public event Action? Changed;

    CancellationTokenSource? _toastTimer;

    public DateOnly TodayDate => Dates.Parse(Today);
    public DateOnly SelectedDate => Dates.Parse(Selected);

    // ---- Açılış ----

    public async Task LoadAsync()
    {
        Today = Selected = platform.Today();
        Entries = await platform.GetAllAsync<Entry>(Stores.Entries);
        Weights = await platform.GetAllAsync<Weight>(Stores.Weights);
        Goals = await platform.GetAllAsync<Goal>(Stores.Goals);
        Quick = await platform.GetAllAsync<QuickItem>(Stores.Quick);
        Foods = await platform.GetAllAsync<Food>(Stores.Foods);
        Body = await platform.GetAllAsync<BodyMeasurement>(Stores.Body);
        Workouts = await platform.GetAllAsync<Workout>(Stores.Workouts);
        Steps = await platform.GetAllAsync<StepDay>(Stores.Steps);
        Theme = await platform.GetMetaAsync(MetaTheme) ?? "system";
        if (await platform.GetMetaAsync(MetaProfile) is { Length: > 0 } pj)
        {
            try { Profile = JsonSerializer.Deserialize<Profile>(pj) ?? new(); } catch (JsonException) { Profile = new(); }
        }

        var started = await platform.GetMetaAsync(MetaStarted) == "1";
        NeedsSetup = !started && Entries.Count == 0 && Weights.Count == 0;
        if (!NeedsSetup) await EnsureDefaultsAsync();

        Sort();
        Loaded = true;
        platform.OnResume(RefreshToday);
        Notify();

        // Tarayıcı izin verirse veriler depolama baskısında silinmez.
        Persisted = await platform.RequestPersistAsync();
        Notify();
    }

    /// <summary>İçe aktarma ekranından çıkış ("Boş başla" ya da başarılı içe aktarma).</summary>
    public async Task FinishSetupAsync()
    {
        await EnsureDefaultsAsync();
        await platform.SetMetaAsync(MetaStarted, "1");
        NeedsSetup = false;
        Sort();
        Notify();
    }

    async Task EnsureDefaultsAsync()
    {
        if (Goals.Count == 0)
        {
            Goals = Defaults.Goals();
            await platform.PutManyAsync(Stores.Goals, Goals);
        }
        if (Quick.Count == 0 && await platform.GetMetaAsync(MetaStarted) != "1")
        {
            Quick = Defaults.Quick();
            await platform.PutManyAsync(Stores.Quick, Quick);
        }
        // Etiket değerleri (nutrition.json) bir kez kütüphaneye eklenir; sonra kullanıcı düzenler.
        if (await platform.GetMetaAsync(MetaFoodsSeeded) != "1")
        {
            var seed = Defaults.Foods().Where(f => !Foods.Any(x => x.Id == f.Id)).ToList();
            Foods.AddRange(seed);
            await platform.PutManyAsync(Stores.Foods, seed);
            await platform.SetMetaAsync(MetaFoodsSeeded, "1");
        }
    }

    void RefreshToday()
    {
        var now = platform.Today();
        if (now == Today) return;
        if (Selected == Today) Selected = now;
        Today = now;
        Notify();
    }

    // ---- Gezinme ----

    public void SetTab(Tab tab)
    {
        if (Tab == tab) return;
        Tab = tab;
        Notify();
    }

    public void SelectDate(string iso)
    {
        Selected = iso;
        Notify();
    }

    public void ShiftDay(int days) => SelectDate(Dates.Iso(SelectedDate.AddDays(days)));

    public void OpenDay(string iso)
    {
        Selected = iso;
        Tab = Tab.Day;
        Notify();
    }

    // ---- Sorgular ----

    public Goal GoalFor(string date) => Calc.GoalFor(Goals, date);

    public List<Entry> EntriesOn(string date) =>
        [.. Entries.Where(e => e.Date == date).OrderBy(e => Meals.OrderOf(e.Meal)).ThenBy(e => e.Ts)];

    public string MealNow() => Meals.ForHour(platform.Hour());

    public HistoryResult History(int days = 14) => Calc.History(Entries, Goals, TodayDate, days);

    // ---- Kayıtlar ----

    public Entry NewEntry() => new() { Date = Selected, Meal = MealNow() };

    public async Task SaveEntryAsync(Entry entry)
    {
        var i = Entries.FindIndex(e => e.Id == entry.Id);
        if (i >= 0) Entries[i] = entry;
        else
        {
            if (entry.Ts == 0) entry.Ts = platform.NowMs();
            Entries.Add(entry);
        }
        await platform.PutAsync(Stores.Entries, entry);
        Notify();
    }

    public async Task DeleteEntryAsync(Entry entry)
    {
        Entries.RemoveAll(e => e.Id == entry.Id);
        await platform.DeleteAsync(Stores.Entries, entry.Id);
        ShowToast(new Toast("Kayıt silindi", "Geri al", () => SaveEntryAsync(entry)));
    }

    public async Task QuickAddAsync(QuickItem item)
    {
        var entry = new Entry
        {
            Date = Selected,
            Meal = item.Meal.Length > 0 ? item.Meal : MealNow(),
            Desc = item.Name,
            Kcal = item.Kcal, P = item.P, C = item.C, F = item.F,
        };
        await SaveEntryAsync(entry);
        var where = Selected == Today ? "Bugüne eklendi" : $"{Dates.DayMonth(SelectedDate)} gününe eklendi";
        ShowToast(new Toast(where, "Geri al", () => RemoveEntryAsync(entry)));
    }

    public async Task RepeatTodayAsync(Entry source)
    {
        var entry = source.Clone();
        entry.Id = Guid.NewGuid().ToString("N");
        entry.Date = Today;
        entry.Ts = 0;
        await SaveEntryAsync(entry);
        ShowToast(new Toast("Bugüne eklendi", "Geri al", () => RemoveEntryAsync(entry)));
    }

    async Task RemoveEntryAsync(Entry entry)
    {
        Entries.RemoveAll(e => e.Id == entry.Id);
        await platform.DeleteAsync(Stores.Entries, entry.Id);
        Notify();
    }

    // ---- Hızlı ekle ----

    public async Task SaveQuickAsync(QuickItem item)
    {
        var i = Quick.FindIndex(q => q.Id == item.Id);
        if (i >= 0) Quick[i] = item;
        else
        {
            item.Order = Quick.Count == 0 ? 0 : Quick.Max(q => q.Order) + 1;
            Quick.Add(item);
        }
        await platform.PutAsync(Stores.Quick, item);
        Sort();
        Notify();
    }

    public async Task SaveAsQuickAsync(Entry entry)
    {
        var item = new QuickItem
        {
            Name = entry.Desc, Meal = entry.Meal,
            Kcal = entry.Kcal, P = entry.P, C = entry.C, F = entry.F,
        };
        await SaveQuickAsync(item);
        ShowToast(new Toast("Hızlı ekleye kaydedildi", "Geri al", () => RemoveQuickAsync(item)));
    }

    public async Task DeleteQuickAsync(QuickItem item)
    {
        await RemoveQuickAsync(item);
        ShowToast(new Toast("Buton silindi", "Geri al", async () =>
        {
            Quick.Add(item);
            await platform.PutAsync(Stores.Quick, item);
            Sort();
            Notify();
        }));
    }

    async Task RemoveQuickAsync(QuickItem item)
    {
        Quick.RemoveAll(q => q.Id == item.Id);
        await platform.DeleteAsync(Stores.Quick, item.Id);
        Notify();
    }

    public async Task MoveQuickAsync(QuickItem item, int delta)
    {
        var from = Quick.FindIndex(q => q.Id == item.Id);
        var to = from + delta;
        if (from < 0 || to < 0 || to >= Quick.Count) return;
        (Quick[from], Quick[to]) = (Quick[to], Quick[from]);
        for (var i = 0; i < Quick.Count; i++) Quick[i].Order = i;
        await platform.PutManyAsync(Stores.Quick, Quick);
        Notify();
    }

    // ---- Kilo ----

    public async Task SaveWeightAsync(string date, double kg)
    {
        var weight = new Weight { Date = date, Kg = kg };
        Weights.RemoveAll(w => w.Date == date);
        Weights.Add(weight);
        await platform.PutAsync(Stores.Weights, weight);
        Sort();
        Notify();
    }

    public async Task DeleteWeightAsync(Weight weight)
    {
        Weights.RemoveAll(w => w.Date == weight.Date);
        await platform.DeleteAsync(Stores.Weights, weight.Date);
        ShowToast(new Toast("Tartı silindi", "Geri al", () => SaveWeightAsync(weight.Date, weight.Kg)));
    }

    // ---- Hedefler ----

    /// <summary>
    /// Hedefler tarihlidir: yeni hedef yalnızca kendi tarihinden sonraki günleri etkiler,
    /// eski günler o gün geçerli olan hedefle kalır.
    /// </summary>
    public async Task SaveGoalAsync(Goal goal)
    {
        Goals.RemoveAll(g => g.From == goal.From);
        Goals.Add(goal);
        await platform.PutAsync(Stores.Goals, goal);
        Sort();
        Notify();
    }

    /// <summary>Hedefin tarihi değiştiğinde eskisini kaldırıp yenisini yazar.</summary>
    public async Task ReplaceGoalAsync(Goal old, Goal next)
    {
        if (old.From != next.From)
        {
            Goals.RemoveAll(g => g.From == old.From);
            await platform.DeleteAsync(Stores.Goals, old.From);
        }
        await SaveGoalAsync(next);
    }

    public async Task DeleteGoalAsync(Goal goal)
    {
        if (Goals.Count <= 1) return;
        Goals.RemoveAll(g => g.From == goal.From);
        await platform.DeleteAsync(Stores.Goals, goal.From);
        ShowToast(new Toast("Hedef silindi", "Geri al", () => SaveGoalAsync(goal)));
    }

    // ---- İçe ve dışa aktarma ----

    /// <summary>Excel'den gelenleri mevcut veriye katar. Birebir aynı kayıt ikinci kez eklenmez.</summary>
    public async Task<ImportSummary> ImportAsync(ImportResult import)
    {
        // Yalnızca önceden var olan kayıtlarla karşılaştırılır. Aynı gün iki özdeş kayıt (iki espresso)
        // geçerlidir; dosyada kaç tane varsa o kadar eklenir, ikinci içe aktarmada hepsi atlanır.
        var known = Entries.GroupBy(Calc.Signature).ToDictionary(g => g.Key, g => g.Count());
        var baseTs = platform.NowMs();
        var fresh = new List<Entry>();
        foreach (var e in import.Entries)
        {
            var sig = Calc.Signature(e);
            if (known.TryGetValue(sig, out var left) && left > 0)
            {
                known[sig] = left - 1;
                continue;
            }
            e.Ts = baseTs + e.Ts;   // dosyadaki sıra korunur
            fresh.Add(e);
        }
        Entries.AddRange(fresh);
        await platform.PutManyAsync(Stores.Entries, fresh);

        foreach (var w in import.Weights) Weights.RemoveAll(x => x.Date == w.Date);
        Weights.AddRange(import.Weights);
        await platform.PutManyAsync(Stores.Weights, import.Weights);

        foreach (var g in import.Goals) Goals.RemoveAll(x => x.From == g.From);
        Goals.AddRange(import.Goals);
        await platform.PutManyAsync(Stores.Goals, import.Goals);

        // S400 ölçümleri ve adımlar tarihe göre; antrenmanlar dosyadaki kimliğe göre güncellenir (tekrar eklenmez).
        foreach (var b in import.Body) Body.RemoveAll(x => x.Id == b.Id || (x.Date == b.Date && x.Id.StartsWith("xlsx-")));
        Body.AddRange(import.Body);
        await platform.PutManyAsync(Stores.Body, import.Body);

        foreach (var w in import.Workouts) Workouts.RemoveAll(x => x.Id == w.Id);
        Workouts.AddRange(import.Workouts);
        await platform.PutManyAsync(Stores.Workouts, import.Workouts);

        foreach (var st in import.Steps) Steps.RemoveAll(x => x.Date == st.Date);
        Steps.AddRange(import.Steps);
        await platform.PutManyAsync(Stores.Steps, import.Steps);

        if (import.Profile is { } profile) await SaveProfileAsync(profile);

        Sort();
        Notify();
        return new ImportSummary(fresh.Count, import.Entries.Count - fresh.Count, import.Weights.Count, import.Goals.Count,
            import.Body.Count, import.Workouts.Count, import.Steps.Count, import.Profile is not null);
    }

    public string BackupJsonText()
    {
        var backup = new Backup
        {
            App = BackupApp,
            Exported = DateTimeOffset.UtcNow.ToString("o"),
            Entries = [.. Entries.OrderBy(e => e.Date).ThenBy(e => e.Ts)],
            Weights = Weights,
            Goals = Goals,
            Quick = Quick,
            Foods = Foods,
            Body = Body,
            Workouts = Workouts,
            Steps = Steps,
            Profile = Profile,
        };
        return JsonSerializer.Serialize(backup, BackupJson);
    }

    /// <summary>Yedeği okur; geçerli değilse null.</summary>
    public static Backup? ParseBackup(string json)
    {
        try
        {
            var backup = JsonSerializer.Deserialize<Backup>(json);
            if (backup is null || backup.App != BackupApp) return null;
            backup.Entries.RemoveAll(e => !Dates.TryParse(e.Date, out _));
            backup.Weights.RemoveAll(w => !Dates.TryParse(w.Date, out _));
            backup.Goals.RemoveAll(g => !Dates.TryParse(g.From, out _));
            return backup;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Yedekten geri yükleme mevcut verinin yerine geçer.</summary>
    public async Task RestoreAsync(Backup backup)
    {
        Entries = backup.Entries;
        Weights = backup.Weights;
        Goals = backup.Goals.Count > 0 ? backup.Goals : Defaults.Goals();
        Quick = backup.Quick;
        Body = backup.Body;
        Workouts = backup.Workouts;
        Steps = backup.Steps;
        // Sürüm 1 yedeklerinde yiyecek yok: mevcut kütüphane korunur.
        if (backup.Version >= 2) Foods = backup.Foods;

        await ReplaceAsync(Stores.Entries, Entries);
        await ReplaceAsync(Stores.Weights, Weights);
        await ReplaceAsync(Stores.Goals, Goals);
        await ReplaceAsync(Stores.Quick, Quick);
        await ReplaceAsync(Stores.Foods, Foods);
        await ReplaceAsync(Stores.Body, Body);
        await ReplaceAsync(Stores.Workouts, Workouts);
        await ReplaceAsync(Stores.Steps, Steps);
        if (backup.Profile is { } profile) await SaveProfileAsync(profile);
        Sort();
        Notify();
    }

    async Task ReplaceAsync<T>(string store, List<T> items)
    {
        await platform.ClearAsync(store);
        await platform.PutManyAsync(store, items);
    }

    /// <summary>Excel dışa aktarımı: Tarih, Öğün, İçerik, Kalori, Protein, Karbonhidrat, Yağ.</summary>
    public object?[][] ExportRows()
    {
        var rows = new List<object?[]> { new object?[] { "Tarih", "Öğün", "İçerik", "Kalori", "Protein", "Karbonhidrat", "Yağ" } };
        foreach (var e in Entries.OrderBy(e => e.Date).ThenBy(e => Meals.OrderOf(e.Meal)).ThenBy(e => e.Ts))
            rows.Add([Dates.Dotted(e.Date), e.Meal, e.Desc, e.Kcal, e.P, e.C, e.F]);
        return [.. rows];
    }

    public Task ExportXlsxAsync() =>
        platform.SaveXlsxAsync($"kalori-defteri-{Today}.xlsx", "Kayıtlar", ExportRows());

    public Task ExportBackupAsync() =>
        platform.SaveTextAsync($"kalori-yedek-{Today}.json", BackupJsonText(), "application/json");

    public async Task ClearAllAsync()
    {
        Entries = []; Weights = []; Body = []; Workouts = []; Steps = [];
        foreach (var store in new[] { Stores.Entries, Stores.Weights, Stores.Body, Stores.Workouts, Stores.Steps })
            await platform.ClearAsync(store);
        Notify();
    }

    // ---- Yiyecek kütüphanesi ----

    public async Task SaveFoodAsync(Food food)
    {
        food.Updated = Today;
        Foods.RemoveAll(f => f.Id == food.Id);
        Foods.Add(food);
        await platform.PutAsync(Stores.Foods, food);
        Sort();
        Notify();
    }

    public async Task DeleteFoodAsync(Food food)
    {
        Foods.RemoveAll(f => f.Id == food.Id);
        await platform.DeleteAsync(Stores.Foods, food.Id);
        ShowToast(new Toast($"{food.Name} silindi", "Geri al", () => SaveFoodAsync(food)));
    }

    /// <summary>Metni kütüphaneye göre çözer: "45 g yulaf, 1 ölçek protein tozu".</summary>
    public List<ParsedPart> ParseFoods(string text) => FoodMath.Parse(text, Foods);

    // ---- Vücut (S400) ----

    public BodyMeasurement? LatestBody => Body.LastOrDefault(b => b.Fasted) ?? Body.LastOrDefault();

    /// <summary>
    /// S400 ölçümünü kaydeder. Aç ölçümse kilo listesine de yazılır ve tartı günündeyse
    /// (ya da bu hafta henüz hedef belirlenmediyse) Profil formülüyle yeni hedef konur.
    /// </summary>
    public async Task<GoalCalc?> SaveBodyAsync(BodyMeasurement m)
    {
        m.FillDerived();
        Body.RemoveAll(b => b.Id == m.Id);
        Body.Add(m);
        await platform.PutAsync(Stores.Body, m);

        if (m.Fasted && m.Weight is { } kg)
        {
            var weight = new Weight { Date = m.Date, Kg = Math.Round(kg, 2) };
            Weights.RemoveAll(w => w.Date == m.Date);
            Weights.Add(weight);
            await platform.PutAsync(Stores.Weights, weight);
        }
        Sort();

        GoalCalc? applied = null;
        if (Profile.AutoGoals && ShouldSetGoal(m))
            applied = await ApplyGoalFromAsync(m, announce: true);
        if (applied is null) Notify();
        return applied;
    }

    /// <summary>Tartı günü kuralı: aç ölçüm ve (haftanın tartı günü ya da son 5 günde başka hedef yok).</summary>
    public bool ShouldSetGoal(BodyMeasurement m)
    {
        if (!m.Fasted || m.Weight is null || !Dates.TryParse(m.Date, out var d)) return false;
        if (Body.Any(b => b.Fasted && string.CompareOrdinal(b.Date, m.Date) > 0)) return false;   // daha yeni ölçüm var
        if ((int)d.DayOfWeek == Profile.WeighDay) return true;
        var from = Dates.Iso(d.AddDays(-5));
        return !Goals.Any(g => string.CompareOrdinal(g.From, from) >= 0 && string.CompareOrdinal(g.From, m.Date) < 0);
    }

    public GoalCalc? GoalFromBody(BodyMeasurement m) =>
        m.Weight is { } kg ? GoalFormula.Compute(Profile, kg, m.LeanMass, m.Date) : null;

    /// <summary>Ölçümden hesaplanan hedefi o günden itibaren geçerli yapar. Hedef aynıysa bir şey yapmaz.</summary>
    public async Task<GoalCalc?> ApplyGoalFromAsync(BodyMeasurement m, bool announce)
    {
        if (GoalFromBody(m) is not { } calc) return null;
        var current = GoalFor(m.Date);
        if (GoalFormula.SameTargets(current, calc.Goal))
        {
            if (announce) Notify();
            return null;
        }
        var replaced = Goals.FirstOrDefault(g => g.From == m.Date);
        await SaveGoalAsync(calc.Goal);
        var g = calc.Goal;
        ShowToast(new Toast($"Yeni hedef {Fmt.Int(g.Kcal)} kcal · P {Fmt.Int(g.P)} · K {Fmt.Int(g.C)} · Y {Fmt.Int(g.F)}", "Geri al", async () =>
        {
            Goals.RemoveAll(x => x.From == g.From);
            await platform.DeleteAsync(Stores.Goals, g.From);
            if (replaced is not null) await SaveGoalAsync(replaced);
            Notify();
        }));
        return calc;
    }

    public async Task DeleteBodyAsync(BodyMeasurement m)
    {
        Body.RemoveAll(b => b.Id == m.Id);
        await platform.DeleteAsync(Stores.Body, m.Id);
        ShowToast(new Toast("Ölçüm silindi", "Geri al", async () =>
        {
            Body.Add(m);
            await platform.PutAsync(Stores.Body, m);
            Sort();
            Notify();
        }));
    }

    public async Task SaveProfileAsync(Profile profile)
    {
        Profile = profile;
        await platform.SetMetaAsync(MetaProfile, JsonSerializer.Serialize(profile));
        Notify();
    }

    /// <summary>Bugün haftalık aç tartı günü mü ve bugün için aç ölçüm girilmedi mi.</summary>
    public bool WeighInDue =>
        (int)TodayDate.DayOfWeek == Profile.WeighDay && !Body.Any(b => b.Date == Today && b.Fasted);

    // ---- Hareket ----

    public async Task SaveWorkoutAsync(Workout w)
    {
        Workouts.RemoveAll(x => x.Id == w.Id);
        Workouts.Add(w);
        await platform.PutAsync(Stores.Workouts, w);
        Sort();
        Notify();
    }

    public async Task DeleteWorkoutAsync(Workout w)
    {
        Workouts.RemoveAll(x => x.Id == w.Id);
        await platform.DeleteAsync(Stores.Workouts, w.Id);
        ShowToast(new Toast("Antrenman silindi", "Geri al", () => SaveWorkoutAsync(w)));
    }

    public async Task SaveStepsAsync(StepDay day)
    {
        Steps.RemoveAll(x => x.Date == day.Date);
        if (day.Steps > 0)
        {
            Steps.Add(day);
            await platform.PutAsync(Stores.Steps, day);
        }
        else await platform.DeleteAsync(Stores.Steps, day.Date);
        Sort();
        Notify();
    }

    public WeekSummary Week(DateOnly anyDay) =>
        Weekly.Summarize(anyDay, TodayDate, Entries, Goals, Weights, Body, Workouts, Steps);

    // ---- Tema ----

    public async Task SetThemeAsync(string theme)
    {
        Theme = theme;
        await platform.SetMetaAsync(MetaTheme, theme);
        await platform.SetThemeAsync(theme);
        Notify();
    }

    // ---- Bildirim şeridi ----

    public void ShowToast(Toast toast)
    {
        _toastTimer?.Cancel();
        _toastTimer = new CancellationTokenSource();
        Toast = toast;
        Notify();
        _ = HideLaterAsync(_toastTimer.Token);
    }

    public void Say(string text) => ShowToast(new Toast(text));

    public async Task RunToastActionAsync()
    {
        var action = Toast?.Action;
        DismissToast();
        if (action is not null) await action();
    }

    public void DismissToast()
    {
        _toastTimer?.Cancel();
        if (Toast is null) return;
        Toast = null;
        Notify();
    }

    async Task HideLaterAsync(CancellationToken cancel)
    {
        try { await Task.Delay(6000, cancel); }
        catch (TaskCanceledException) { return; }
        Toast = null;
        Notify();
    }

    void Sort()
    {
        Weights.Sort((a, b) => string.CompareOrdinal(a.Date, b.Date));
        Goals.Sort((a, b) => string.CompareOrdinal(a.From, b.From));
        Quick.Sort((a, b) => a.Order.CompareTo(b.Order));
        Foods.Sort((a, b) => string.Compare(Text.Fold(a.Name), Text.Fold(b.Name), StringComparison.Ordinal));
        Body.Sort((a, b) => string.CompareOrdinal(a.Date + a.Time, b.Date + b.Time));
        Workouts.Sort((a, b) => string.CompareOrdinal(a.Date, b.Date));
        Steps.Sort((a, b) => string.CompareOrdinal(a.Date, b.Date));
    }

    void Notify() => Changed?.Invoke();
}
