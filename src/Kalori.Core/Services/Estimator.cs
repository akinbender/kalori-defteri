using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kalori.Core.Logic;
using Kalori.Core.Models;

namespace Kalori.Core.Services;

/// <summary>Telefonda küçültülmüş fotoğraf (JPEG, base64).</summary>
public sealed record Photo(
    [property: JsonPropertyName("base64")] string Base64,
    [property: JsonPropertyName("mime")] string Mime);

public sealed record MealItem(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("foodId")] string FoodId,
    [property: JsonPropertyName("amount")] double Amount,
    [property: JsonPropertyName("unit")] string Unit,
    [property: JsonPropertyName("kcal")] double Kcal,
    [property: JsonPropertyName("p")] double P,
    [property: JsonPropertyName("c")] double C,
    [property: JsonPropertyName("f")] double F);

public sealed record MealResult(
    [property: JsonPropertyName("desc")] string Desc,
    [property: JsonPropertyName("note")] string Note,
    [property: JsonPropertyName("items")] List<MealItem> Items);

public sealed record LabelResult(
    [property: JsonPropertyName("readable")] bool Readable,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("basis")] string Basis,
    [property: JsonPropertyName("kcal")] double Kcal,
    [property: JsonPropertyName("p")] double P,
    [property: JsonPropertyName("c")] double C,
    [property: JsonPropertyName("f")] double F,
    [property: JsonPropertyName("servingName")] string ServingName,
    [property: JsonPropertyName("servingAmount")] double ServingAmount,
    [property: JsonPropertyName("missing")] List<string> Missing);

public sealed record ScaleMetric(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("value")] double Value);

public sealed record ScaleResult(
    [property: JsonPropertyName("readable")] bool Readable,
    [property: JsonPropertyName("date")] string Date,
    [property: JsonPropertyName("time")] string Time,
    [property: JsonPropertyName("metrics")] List<ScaleMetric> Metrics);

/// <summary>
/// Hesaplamada kullanılacak etiket değerleri ve kurallar: Config/nutrition.json.
/// Dosya olduğu gibi servise gönderilir; orada Claude isteğinin parçası olur.
/// </summary>
public sealed class NutritionConfig
{
    public JsonElement Raw { get; }

    NutritionConfig(JsonElement raw) => Raw = raw;

    public static NutritionConfig Load()
    {
        using var stream = typeof(NutritionConfig).GetTypeInfo().Assembly
            .GetManifestResourceStream("Kalori.Config.nutrition.json")
            ?? throw new InvalidOperationException("nutrition.json gömülü değil.");
        using var doc = JsonDocument.Parse(stream);
        return new NutritionConfig(doc.RootElement.Clone());
    }
}

public interface IEstimator
{
    /// <summary>Son kontrolde servis hazırdı. Değilse fotoğraf düğmeleri "servis kapalı" der.</summary>
    bool Ready { get; }

    /// <summary>Servisin durumunu sorar (bilgisayardaki Kalori.Api, serve-phone.py üzerinden).</summary>
    Task<bool> CheckAsync();

    /// <summary>
    /// Metinden ve/veya fotoğraftan öğün tahmini. Hesaplanamazsa null; o durumda form elle doldurulur.
    /// Kütüphanede olan kalemler kimlikleriyle döner, değerleri uygulama kendisi hesaplar.
    /// </summary>
    Task<MealResult?> EstimateAsync(string text, Photo? image, IReadOnlyList<Food> foods, CancellationToken cancel = default);

    Task<LabelResult?> ReadLabelAsync(Photo image, string hint, CancellationToken cancel = default);

    Task<ScaleResult?> ReadScaleAsync(Photo image, CancellationToken cancel = default);
}

/// <summary>
/// Claude'a doğrudan gitmez: API anahtarı tarayıcıda durmaz. İstekler uygulamanın sunulduğu adresteki
/// /api/ yoluna gider; tools/serve-phone.py onları bilgisayardaki Kalori.Api servisine aktarır.
/// </summary>
public sealed class Estimator(NutritionConfig config, HttpClient http) : IEstimator
{
    public bool Ready { get; private set; }

    public async Task<bool> CheckAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            var status = await http.GetFromJsonAsync<JsonElement>("api/status", cts.Token);
            Ready = status.TryGetProperty("ready", out var r) && r.ValueKind == JsonValueKind.True;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException or NotSupportedException)
        {
            Ready = false;
        }
        return Ready;
    }

    public Task<MealResult?> EstimateAsync(string text, Photo? image, IReadOnlyList<Food> foods, CancellationToken cancel = default)
    {
        if (string.IsNullOrWhiteSpace(text) && image is null) return Task.FromResult<MealResult?>(null);
        var library = foods.Select(f => new
        {
            id = f.Id, name = f.Name, aliases = f.Aliases, basis = f.Basis,
            kcal = f.Kcal, p = f.P, c = f.C, f = f.F,
            units = f.Units.Select(u => new { u.Name, u.Amount }),
        });
        return PostAsync<MealResult>("api/meal", new { text, image = image?.Base64, mime = image?.Mime, foods = library, config = config.Raw }, cancel);
    }

    public async Task<LabelResult?> ReadLabelAsync(Photo image, string hint, CancellationToken cancel = default)
    {
        var r = await PostAsync<LabelResult>("api/label", new { image = image.Base64, mime = image.Mime, hint }, cancel);
        return r is { Readable: true } ? r : null;
    }

    public async Task<ScaleResult?> ReadScaleAsync(Photo image, CancellationToken cancel = default)
    {
        var r = await PostAsync<ScaleResult>("api/scale", new { image = image.Base64, mime = image.Mime }, cancel);
        return r is { Readable: true, Metrics.Count: > 0 } ? r : null;
    }

    async Task<T?> PostAsync<T>(string path, object body, CancellationToken cancel) where T : class
    {
        try
        {
            using var response = await http.PostAsJsonAsync(path, body, cancel);
            if (!response.IsSuccessStatusCode) return null;
            Ready = true;
            return await response.Content.ReadFromJsonAsync<T>(cancel);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException or NotSupportedException)
        {
            return null;
        }
    }
}

/// <summary>Servis yanıtlarını uygulamanın veri modeline çevirir.</summary>
public static class EstimateMapping
{
    /// <summary>Kütüphanedeki kalemler kütüphane değerleriyle, diğerleri Claude'un tahminiyle.</summary>
    public static List<FoodLine> Lines(MealResult meal, IReadOnlyList<Food> foods) =>
        meal.Items.Where(i => i.Amount > 0 || i.Kcal > 0).Select(i =>
        {
            var food = i.FoodId.Length > 0 ? foods.FirstOrDefault(f => f.Id == i.FoodId) : null;
            var unit = i.Unit is "ml" ? "ml" : "g";
            return food is not null
                ? FoodMath.Line(food, i.Amount, food.Basis, i.Amount)
                : new FoodLine(null, i.Name, i.Amount, unit, i.Amount, Math.Round(i.Kcal), Math.Round(i.P, 1), Math.Round(i.C, 1), Math.Round(i.F, 1), Estimated: true);
        }).ToList();

    public static Food ToFood(LabelResult label, Food? existing)
    {
        var food = existing?.Clone() ?? new Food();
        if (food.Name.Length == 0) food.Name = label.Name;
        food.Basis = label.Basis == "ml" ? "ml" : "g";
        food.Kcal = label.Kcal; food.P = label.P; food.C = label.C; food.F = label.F;
        if (label.ServingName.Length > 0 && label.ServingAmount > 0 && !food.Units.Any(u => Text.Fold(u.Name) == Text.Fold(label.ServingName)))
            food.Units.Add(new FoodUnit(label.ServingName, label.ServingAmount));
        food.Source = "etiket";
        if (label.Missing.Count > 0) food.Note = $"Etikette yok: {string.Join(", ", label.Missing)}";
        return food;
    }

    public static void Apply(ScaleResult scale, BodyMeasurement m)
    {
        if (Dates.TryParse(scale.Date, out _)) m.Date = scale.Date;
        if (scale.Time.Length >= 4) m.Time = scale.Time;
        foreach (var x in scale.Metrics)
        {
            var v = Math.Round(x.Value, 2);
            switch (x.Name)
            {
                case "weight": m.Weight = v; break;
                case "bmi": m.Bmi = v; break;
                case "fatPct": m.FatPct = v; break;
                case "fatMass": m.FatMass = v; break;
                case "leanMass": m.LeanMass = v; break;
                case "muscleMass": m.MuscleMass = v; break;
                case "musclePct": m.MusclePct = v; break;
                case "waterPct": m.WaterPct = v; break;
                case "proteinPct": m.ProteinPct = v; break;
                case "boneMass": m.BoneMass = v; break;
                case "visceralFat": m.VisceralFat = v; break;
                case "bmr": m.Bmr = v; break;
                case "metabolicAge": m.MetabolicAge = v; break;
                case "bodyScore": m.BodyScore = v; break;
                case "heartRate": m.HeartRate = v; break;
            }
        }
        m.FillDerived();
    }
}
