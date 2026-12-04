using System.Text.Json;
using Kalori.Core.Logic;
using Kalori.Core.Models;

namespace Kalori.Core.Tests;

public class ImportTests
{
    // kalori_takip.xlsx ile aynı düzende, uydurma verili küçük bir çalışma kitabı.
    static JsonElement Workbook()
    {
        var log = new List<object?[]>
        {
            new object?[] { "Günlük Kalori Kaydı" },
            new object?[] { "Mavi hücreler senin gireceğin alanlar." },
            new object?[] { },
            new object?[] { "Tarih", "Öğün", "İçerik", "Kalori (kcal)", "Protein (g)", "Karbonhidrat (g)", "Yağ (g)", "Gün (otomatik)" },
            new object?[] { 46345, null, null, null, null, null, null, 46345 },
            new object?[] { null, "Akşam yemeği", "Çorba ve salata", 600, 35, 50, 25, 46345 },
            new object?[] { 46346, null, null, null, null, null, null, 46346 },
            new object?[] { null, "Kahvaltı", "Yulaf", 480, 30, 55, 14, 46346 },
            new object?[] { null, "içecek", "Espresso", 3, 0, 0, 0, 46346 },
            new object?[] { null, null, null, null, null, null, null, 46346 },
            new object?[] { "21.11.2026", "Shake", "Shake 1 ölçek", "203", "30", "10", "5,5" },
        };

        var weights = new List<object?[]>
        {
            new object?[] { "Haftalık Kilo Takibi" }, new object?[] { "Açıklama" }, new object?[] { "1) Haftalık tartı" },
            new object?[] { "Tarih", "Kilo (kg)", "Önceki tartıya göre (kg)", "Not" },
            new object?[] { 46347, 79.8, null, "başlangıç" },
            new object?[] { 46354, 79.6, -0.2 },
            new object?[] { 46355, 79.39999999999999, -0.2 },
            new object?[] { }, new object?[] { },
            new object?[] { "2) Vücut kompozisyonu" },
            new object?[] { "Ölçüm tarihi", "Yağ kütlesi (kg)" },
            new object?[] { 46354, 16.5 },     // yağ kütlesi: kilo değil, okunmamalı
        };

        var profile = new List<object?[]>();
        for (var i = 0; i < 28; i++) profile.Add([$"satır {i + 1}", 175]);
        profile.Add(["Haftalık hedef geçmişi"]);
        profile.Add(["Her cumartesi yeni hedefi yaz."]);
        profile.Add(["Hafta başı", "Kalori (kcal)", "Protein (g)", "Karbonhidrat (g)", "Yağ (g)", "Açıklama"]);
        profile.Add([46345, 2480, 160, 289, 76, "Başlangıç"]);
        profile.Add([46347, 2480, 160, 289, 76, "Cumartesi"]);
        profile.Add([46354, 2360, 160, 259, 76, "Yeni hedef"]);

        var json = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["Günlük Kayıt"] = log, ["Günlük Özet"] = new List<object?[]>(),
            ["Kilo Takibi"] = weights, ["Profil"] = profile,
        });
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    [Fact]
    public void A_date_row_starts_a_day_and_the_rows_under_it_belong_to_that_day()
    {
        var result = XlsxImport.Parse(Workbook());

        Assert.Equal(4, result.Entries.Count);
        Assert.Equal(["2026-11-19", "2026-11-20", "2026-11-20", "2026-11-21"], result.Entries.Select(e => e.Date));

        var dinner = result.Entries[0];
        Assert.Equal(Meals.Dinner, dinner.Meal);
        Assert.Equal("Çorba ve salata", dinner.Desc);
        Assert.Equal((600, 35, 50, 25), (dinner.Kcal, dinner.P, dinner.C, dinner.F));
    }

    [Fact]
    public void Meal_names_text_dates_and_text_numbers_are_understood()
    {
        var result = XlsxImport.Parse(Workbook());

        Assert.Equal(Meals.Drink, result.Entries[2].Meal);
        var shake = result.Entries[3];           // tarih ve değerler aynı satırda, metin olarak
        Assert.Equal("2026-11-21", shake.Date);
        Assert.Equal(203, shake.Kcal);
        Assert.Equal(5.5, shake.F);
    }

    [Fact]
    public void Entries_keep_their_file_order()
    {
        var ts = XlsxImport.Parse(Workbook()).Entries.Select(e => e.Ts).ToList();
        Assert.Equal(ts.OrderBy(t => t), ts);
        Assert.Equal(ts.Count, ts.Distinct().Count());
    }

    [Fact]
    public void Weights_stop_before_the_body_composition_table()
    {
        var result = XlsxImport.Parse(Workbook());

        Assert.Equal(3, result.Weights.Count);
        Assert.Equal(("2026-11-21", 79.8), (result.Weights[0].Date, result.Weights[0].Kg));
        Assert.Equal(("2026-11-29", 79.4), (result.Weights[2].Date, result.Weights[2].Kg));
        Assert.DoesNotContain(result.Weights, w => w.Kg < 50);
    }

    [Fact]
    public void Dated_goals_come_from_profile_row_32_on()
    {
        var goals = XlsxImport.Parse(Workbook()).Goals;

        Assert.Equal(["2026-11-19", "2026-11-21", "2026-11-28"], goals.Select(g => g.From));
        Assert.Equal((2360, 160, 259, 76), (goals[2].Kcal, goals[2].P, goals[2].C, goals[2].F));
    }

    [Fact]
    public void Missing_sheets_are_reported_not_thrown()
    {
        var result = XlsxImport.Parse(JsonDocument.Parse("""{ "Sayfa1": [["a"]] }""").RootElement);

        Assert.True(result.IsEmpty);
        Assert.Equal(3, result.Warnings.Count);
    }

    [Fact]
    public void An_entry_before_any_date_is_skipped_with_a_warning()
    {
        var json = """{ "Günlük Kayıt": [[],[],[],["Tarih"],[null,"Kahvaltı","Yulaf",500,30,50,10]], "Kilo Takibi": [], "Profil": [] }""";
        var result = XlsxImport.Parse(JsonDocument.Parse(json).RootElement);

        Assert.Empty(result.Entries);
        Assert.Single(result.Warnings);
    }
}
