// Kalori defteri fotoğraf servisi: bilgisayarda çalışır, Claude API anahtarını tutar.
// Telefondaki uygulama /api/... isteklerini tools/serve-phone.py üzerinden buraya gönderir;
// anahtar telefona hiç gitmez. Yanıtlar her zaman JSON; hesaplanamazsa 422 döner ve form elle doldurulur.

using System.Text.Json;
using System.Text.Json.Nodes;
using Anthropic;
using Anthropic.Models.Beta;
using Anthropic.Models.Beta.Messages;

// Varsayılan en ucuz model: Claude Haiku 5.5 (fotoğraf başına yaklaşık 0,1 cent). Etiket ve ekran okuma,
// porsiyon tahmini için yeterli. Daha güçlü model için KALORI_MODEL=claude-sonnet-5-5 ya da claude-opus-5-5.
var Model = Environment.GetEnvironmentVariable("KALORI_MODEL") is { Length: > 0 } m ? m.Trim() : "claude-haiku-5-5";

// Reddedilen isteği aynı çağrıda başka modele yönlendirme (server-side fallback) yalnızca bu modellerde var;
// Haiku 5.5'te yok: reddedilirse 422 döner ve form elle doldurulur.
var Fallback = Model.StartsWith("claude-opus-5") || Model.StartsWith("claude-sonnet-5-5") || Model.StartsWith("claude-fable");

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 12 * 1024 * 1024);
var app = builder.Build();

var key = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
var client = string.IsNullOrWhiteSpace(key) ? null : new AnthropicClient { ApiKey = key };
var log = app.Logger;

app.MapGet("/api/status", () => Results.Json(new { ready = client is not null, model = Model }));

// Yemek: metin ve/veya fotoğraf. Kütüphanedeki yiyecekler isteğe eklenir; Claude bunları kimlikleriyle işaret eder,
// değerleri telefondaki uygulama kendi kütüphanesinden grama göre hesaplar.
app.MapPost("/api/meal", async (JsonObject body, CancellationToken ct) =>
{
    var text = body["text"]?.GetValue<string>() ?? "";
    var foods = body["foods"]?.ToJsonString() ?? "[]";
    var rules = body["config"]?.ToJsonString() ?? "{}";
    var prompt =
        $"""
        Kullanıcının yediği öğünü kalem kalem çıkar. Öğün açıklaması: "{text}"

        Kullanıcının kendi yiyecek kütüphanesi (değerler 100 g ya da 100 ml başına; "units" ölçü birimlerinin g/ml karşılığı):
        {foods}

        Etiket değerleri ve tartım kuralları:
        {rules}

        Kurallar:
        - Bir kalem kütüphanedeki bir yiyecekle aynıysa "foodId" alanına onun kimliğini yaz ve miktarı g ya da ml olarak "amount" alanına yaz.
          Bu kalemlerde kcal/p/c/f alanlarını 0 bırak; değerleri uygulama kütüphaneden hesaplar.
        - Kütüphanede olmayan kalemler için "foodId" boş olsun; "amount" tahmini gram, kcal/p/c/f bu miktar için tahminin.
        - Fotoğraf varsa porsiyonu tabak, kaşık, ambalaj gibi ipuçlarından tahmin et; açıklamada miktar yazıyorsa onu kullan.
        - Pirinç çiğ ağırlıkla, tavuk ve balık pişmiş ağırlıkla tartılır; hava fritözünde yağ eklenmez.
        - "desc": öğünün kısa Türkçe açıklaması, miktarlarla (ör. "80 g pirinç, 150 g tavuk, salata").
        - "note": emin olmadığın noktayı tek cümleyle yaz; yoksa boş bırak.
        """;
    var schema = Schema(new JsonObject
    {
        ["desc"] = Str(), ["note"] = Str(),
        ["items"] = new JsonObject
        {
            ["type"] = "array",
            ["items"] = Obj(new JsonObject
            {
                ["name"] = Str(), ["foodId"] = Str(), ["amount"] = Num(), ["unit"] = Str(),
                ["kcal"] = Num(), ["p"] = Num(), ["c"] = Num(), ["f"] = Num(),
            }),
        },
    });
    return await Ask(prompt, body, schema, Effort.Medium, ct);
});

// Besin etiketi fotoğrafı: 100 g / 100 ml başına değerler.
app.MapPost("/api/label", async (JsonObject body, CancellationToken ct) =>
{
    var hint = body["hint"]?.GetValue<string>() ?? "";
    var prompt =
        $"""
        Fotoğraftaki besin değerleri etiketini oku. {(hint.Length > 0 ? $"Kullanıcının verdiği ad: \"{hint}\"." : "")}
        - Değerleri 100 g (katı) ya da 100 ml (sıvı) başına ver; etiket yalnızca porsiyon başına veriyorsa 100'e çevir.
        - "basis": "g" ya da "ml".
        - "name": ürünün kısa Türkçe adı (marka varsa ekle).
        - Etikette porsiyon ya da ölçek yazıyorsa "servingName" (ör. "ölçek", "porsiyon", "adet") ve "servingAmount" (g/ml) ver; yoksa "" ve 0.
        - Etikette olmayan bir değer için 0 yaz ve "missing" listesine ekle ("kcal", "p", "c", "f").
        - Etiket okunamıyorsa "readable": false.
        """;
    var schema = Schema(new JsonObject
    {
        ["readable"] = new JsonObject { ["type"] = "boolean" },
        ["name"] = Str(), ["basis"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("g", "ml") },
        ["kcal"] = Num(), ["p"] = Num(), ["c"] = Num(), ["f"] = Num(),
        ["servingName"] = Str(), ["servingAmount"] = Num(),
        ["missing"] = new JsonObject { ["type"] = "array", ["items"] = Str() },
    });
    return await Ask(prompt, body, schema, Effort.Low, ct);
});

// Xiaomi S400 (Mi Fitness / Zepp) ekran görüntüsü: görünen tüm vücut ölçümleri.
app.MapPost("/api/scale", async (JsonObject body, CancellationToken ct) =>
{
    var prompt =
        """
        Bu, Xiaomi S400 akıllı tartının uygulamasından bir ekran görüntüsü ya da tartı ekranının fotoğrafı.
        Görünen ölçümlerin hepsini "metrics" listesine yaz; görünmeyenleri ekleme, tahmin etme.
        Metrik adları: weight (kg), bmi, fatPct (%), fatMass (kg), leanMass (yağsız kütle, kg), muscleMass (kas kütlesi, kg),
        musclePct (%), waterPct (%), proteinPct (%), boneMass (kg), visceralFat (iç organ yağı seviyesi), bmr (kcal),
        metabolicAge (yıl), bodyScore (puan), heartRate (bpm).
        Ekranda tarih/saat görünüyorsa "date" (yyyy-MM-dd) ve "time" (HH:mm) ver; yoksa "".
        Görüntü bir tartı ölçümü değilse "readable": false.
        """;
    var schema = Schema(new JsonObject
    {
        ["readable"] = new JsonObject { ["type"] = "boolean" },
        ["date"] = Str(), ["time"] = Str(),
        ["metrics"] = new JsonObject
        {
            ["type"] = "array",
            ["items"] = Obj(new JsonObject
            {
                ["name"] = new JsonObject
                {
                    ["type"] = "string",
                    ["enum"] = new JsonArray("weight", "bmi", "fatPct", "fatMass", "leanMass", "muscleMass", "musclePct",
                        "waterPct", "proteinPct", "boneMass", "visceralFat", "bmr", "metabolicAge", "bodyScore", "heartRate"),
                },
                ["value"] = Num(),
            }),
        },
    });
    return await Ask(prompt, body, schema, Effort.Low, ct);
});

app.Run();

// ---- Claude çağrısı ----

async Task<IResult> Ask(string prompt, JsonObject body, Dictionary<string, JsonElement> schema, Effort effort, CancellationToken ct)
{
    if (client is null) return Results.Json(new { error = "API anahtarı yok" }, statusCode: 503);

    var content = new List<BetaContentBlockParam>();
    if (body["image"]?.GetValue<string>() is { Length: > 0 } image)
    {
        var mime = body["mime"]?.GetValue<string>() ?? "image/jpeg";
        content.Add(new BetaImageBlockParam
        {
            Source = new BetaBase64ImageSource { Data = image, MediaType = mime },
        });
    }
    content.Add(new BetaTextBlockParam { Text = prompt });

    try
    {
        const string system = "Türkçe bir kişisel kalori defteri uygulaması için veri çıkarıyorsun. Yalnızca istenen JSON'u üret; sayılarda nokta ondalık ayırıcıdır.";
        var output = new BetaOutputConfig { Effort = effort, Format = new BetaJsonOutputFormat { Schema = schema } };
        List<BetaMessageParam> messages = [new BetaUserMessageParam { Content = content }];
        MessageCreateParams request = Fallback
            ? new()
            {
                Model = Model, MaxTokens = 8000, System = system, OutputConfig = output, Messages = messages,
                // Güvenlik sınıflandırıcısı reddederse istek aynı çağrı içinde uygun bir modele yönlendirilir.
                Betas = ["server-side-fallback-2026-07-01"],
                Fallbacks = new Default(),
            }
            : new() { Model = Model, MaxTokens = 8000, System = system, OutputConfig = output, Messages = messages };
        var response = await client.Beta.Messages.Create(request, ct);

        if (response.StopReason == "refusal" || response.StopReason == "max_tokens")
        {
            log.LogWarning("Claude yanıtı tamamlanmadı: {Reason}", response.StopReason);
            return Results.Json(new { error = "Hesaplanamadı" }, statusCode: 422);
        }
        var json = string.Concat(response.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(t => t.Text));
        return Results.Text(json, "application/json");
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
        log.LogError(e, "Claude isteği başarısız");
        return Results.Json(new { error = "Hesaplanamadı" }, statusCode: 502);
    }
}

static JsonObject Str() => new() { ["type"] = "string" };
static JsonObject Num() => new() { ["type"] = "number" };

static JsonObject Obj(JsonObject properties) => new()
{
    ["type"] = "object",
    ["properties"] = properties,
    ["required"] = new JsonArray(properties.Select(p => (JsonNode?)p.Key).ToArray()),
    ["additionalProperties"] = false,
};

static Dictionary<string, JsonElement> Schema(JsonObject properties) =>
    JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(Obj(properties).ToJsonString())!;
