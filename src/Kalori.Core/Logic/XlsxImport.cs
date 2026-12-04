using System.Globalization;
using System.Text.Json;
using Kalori.Core.Models;

namespace Kalori.Core.Logic;

public sealed class ImportResult
{
    public List<Entry> Entries { get; } = [];
    public List<Weight> Weights { get; } = [];
    public List<Goal> Goals { get; } = [];
    public List<BodyMeasurement> Body { get; } = [];
    public List<Workout> Workouts { get; } = [];
    public List<StepDay> Steps { get; } = [];
    public Profile? Profile { get; set; }
    public List<string> Warnings { get; } = [];
    public bool IsEmpty => Entries.Count == 0 && Weights.Count == 0 && Goals.Count == 0 &&
                           Body.Count == 0 && Workouts.Count == 0 && Steps.Count == 0;
}

/// <summary>
/// kalori_takip.xlsx düzenini okur. Sayfalar ham satırlar olarak gelir:
/// { "Sayfa adı": [[A1, B1, ...], [A2, ...], ...] }; hücreler metin, sayı ya da null.
/// Dosyayı açma işini tarayıcıda SheetJS yapar; kurallar burada, test edilebilir halde durur.
/// </summary>
public static class XlsxImport
{
    public const string LogSheet = "Günlük Kayıt";
    public const string WeightSheet = "Kilo Takibi";
    public const string ProfileSheet = "Profil";
    public const string TrainingSheet = "Antrenman";

    const int LogFirstRow = 5;      // 4. satır başlık
    const int WeightFirstRow = 5;
    const int GoalFirstRow = 32;    // Profil!A32:E

    public static ImportResult Parse(JsonElement sheets)
    {
        var result = new ImportResult();
        if (sheets.ValueKind != JsonValueKind.Object)
        {
            result.Warnings.Add("Dosya okunamadı.");
            return result;
        }

        if (Find(sheets, LogSheet) is { } log) ReadLog(log, result);
        else result.Warnings.Add($"\"{LogSheet}\" sayfası bulunamadı.");

        if (Find(sheets, WeightSheet) is { } weights)
        {
            ReadWeights(weights, result);
            ReadBody(weights, result);
        }
        else result.Warnings.Add($"\"{WeightSheet}\" sayfası bulunamadı.");

        if (Find(sheets, ProfileSheet) is { } profile)
        {
            ReadGoals(profile, result);
            ReadProfile(profile, result);
        }
        else result.Warnings.Add($"\"{ProfileSheet}\" sayfası bulunamadı.");

        // Antrenman sayfası isteğe bağlı: yoksa uyarı verilmez.
        if (Find(sheets, TrainingSheet) is { } training)
        {
            ReadWorkouts(training, result);
            ReadSteps(training, result);
        }

        return result;
    }

    // A sütununda tarih olan satır yeni bir günü başlatır; B-G: öğün, içerik, kcal, P, K, Y.
    static void ReadLog(JsonElement rows, ImportResult result)
    {
        string? day = null;
        long order = 0;
        for (var r = LogFirstRow - 1; r < rows.GetArrayLength(); r++)
        {
            var row = rows[r];
            if (TryDate(Cell(row, 0), out var d)) day = Dates.Iso(d);

            var desc = Text(Cell(row, 2));
            var hasKcal = TryNumber(Cell(row, 3), out var kcal);
            if (desc.Length == 0 && !hasKcal) continue;
            if (day is null)
            {
                result.Warnings.Add($"{LogSheet} {r + 1}. satır: tarihsiz kayıt atlandı.");
                continue;
            }

            TryNumber(Cell(row, 4), out var p);
            TryNumber(Cell(row, 5), out var c);
            TryNumber(Cell(row, 6), out var f);
            result.Entries.Add(new Entry
            {
                Date = day,
                Meal = Meals.Normalize(Text(Cell(row, 1))),
                Desc = desc,
                Kcal = kcal, P = p, C = c, F = f,
                Ts = ++order,
            });
        }
    }

    // A tarih, B kg. Altındaki ikinci tablo (vücut kompozisyonu) başlığında durur.
    static void ReadWeights(JsonElement rows, ImportResult result)
    {
        for (var r = WeightFirstRow - 1; r < rows.GetArrayLength(); r++)
        {
            var a = Cell(rows[r], 0);
            if (IsBlank(a)) continue;
            if (!TryDate(a, out var d)) break;
            if (TryNumber(Cell(rows[r], 1), out var kg) && kg > 0)
                Upsert(result.Weights, new Weight { Date = Dates.Iso(d), Kg = Math.Round(kg, 2) }, w => w.Date);
        }
    }

    // A32'den itibaren: tarih, kcal, protein, karbonhidrat, yağ.
    static void ReadGoals(JsonElement rows, ImportResult result)
    {
        for (var r = GoalFirstRow - 1; r < rows.GetArrayLength(); r++)
        {
            var a = Cell(rows[r], 0);
            if (IsBlank(a)) continue;
            if (!TryDate(a, out var d)) break;
            if (!TryNumber(Cell(rows[r], 1), out var kcal) || kcal <= 0) continue;
            TryNumber(Cell(rows[r], 2), out var p);
            TryNumber(Cell(rows[r], 3), out var c);
            TryNumber(Cell(rows[r], 4), out var f);
            Upsert(result.Goals, new Goal { From = Dates.Iso(d), Kcal = kcal, P = p, C = c, F = f }, g => g.From);
        }
    }

    // "Ölçüm tarihi" başlıklı tablo (Xiaomi S400): A tarih, B yağ kütlesi, C yağ %, D yağsız kütle,
    // E kas kütlesi, F cihaz BMR, G iç organ yağı, H not.
    static void ReadBody(JsonElement rows, ImportResult result)
    {
        var header = FindRow(rows, 0, "ölçüm tarihi");
        if (header < 0) return;
        for (var r = header + 1; r < rows.GetArrayLength(); r++)
        {
            var row = rows[r];
            if (IsBlank(Cell(row, 0))) continue;
            if (!TryDate(Cell(row, 0), out var d)) break;
            double? N(int col) => TryNumber(Cell(row, col), out var v) && v > 0 ? Math.Round(v, 2) : null;
            var note = Text(Cell(row, 7));
            var m = new BodyMeasurement
            {
                Date = Dates.Iso(d),
                FatMass = N(1), FatPct = N(2), LeanMass = N(3), MuscleMass = N(4), Bmr = N(5), VisceralFat = N(6),
                Note = note,
                Fasted = IsFasted(note),
            };
            if (m.FatMass is null && m.LeanMass is null && m.MuscleMass is null) continue;
            m.FillDerived();
            m.Id = $"xlsx-{m.Date}";
            Upsert(result.Body, m, x => x.Date);
        }
    }

    /// <summary>Not "aç karnına" diyorsa ve "değil" demiyorsa aç ölçüm sayılır; not yoksa aç kabul edilir.</summary>
    static bool IsFasted(string note)
    {
        var n = Logic.Text.Fold(note);
        if (n.Length == 0) return true;
        return n.Contains("ac karnina") && !n.Contains("degil");
    }

    // "Antrenman türü" başlıklı tablo: A tarih, B tür, C süre, D ort. nabız, E bileklik kcal, F not.
    static void ReadWorkouts(JsonElement rows, ImportResult result)
    {
        var header = FindRow(rows, 1, "antrenman turu");
        if (header < 0) return;
        var n = 0;
        for (var r = header + 1; r < rows.GetArrayLength(); r++)
        {
            var row = rows[r];
            if (IsBlank(Cell(row, 0))) continue;
            if (!TryDate(Cell(row, 0), out var d)) break;
            var type = Text(Cell(row, 1));
            if (type.Length == 0) continue;
            TryNumber(Cell(row, 2), out var minutes);
            result.Workouts.Add(new Workout
            {
                Id = $"xlsx-{Dates.Iso(d)}-{++n}",
                Date = Dates.Iso(d), Type = type, Minutes = minutes,
                AvgHr = TryNumber(Cell(row, 3), out var hr) && hr > 0 ? hr : null,
                BandKcal = TryNumber(Cell(row, 4), out var bk) && bk > 0 ? bk : null,
                Note = Text(Cell(row, 5)),
            });
        }
    }

    // "Adım" başlıklı tablo: A tarih, B adım, C mesafe km, D bileklik günlük toplam kcal.
    static void ReadSteps(JsonElement rows, ImportResult result)
    {
        var header = FindRow(rows, 1, "adim");
        if (header < 0) return;
        for (var r = header + 1; r < rows.GetArrayLength(); r++)
        {
            var row = rows[r];
            if (IsBlank(Cell(row, 0))) continue;
            if (!TryDate(Cell(row, 0), out var d)) break;
            if (!TryNumber(Cell(row, 1), out var steps) || steps <= 0) continue;
            Upsert(result.Steps, new StepDay
            {
                Date = Dates.Iso(d), Steps = steps,
                Km = TryNumber(Cell(row, 2), out var km) && km > 0 ? km : null,
                BandKcal = TryNumber(Cell(row, 3), out var bk) && bk > 0 ? bk : null,
            }, x => x.Date);
        }
    }

    // Profil sayfasındaki girdiler; A sütunundaki etikete göre bulunur.
    static void ReadProfile(JsonElement rows, ImportResult result)
    {
        var p = new Profile();
        var found = 0;
        void Take(string label, Action<double> set)
        {
            var r = FindRow(rows, 0, label);
            if (r >= 0 && TryNumber(Cell(rows[r], 1), out var v)) { set(v); found++; }
        }
        Take("boy", v => p.HeightCm = v);
        Take("yas", v => p.Age = v);
        Take("cinsiyet", v => p.SexOffset = v);
        Take("aktivite", v => p.Activity = v);
        Take("kalori acigi", v => p.Deficit = v > 1 ? v / 100 : v);
        Take("protein (g/kg)", v => p.ProteinPerKg = v);
        Take("yag (g/kg)", v => p.FatPerKg = v);
        if (found >= 4) result.Profile = p;
    }

    /// <summary>Verilen sütunu bu metinle başlayan ilk satır (Türkçe harfler sadeleştirilerek).</summary>
    static int FindRow(JsonElement rows, int col, string startsWith)
    {
        for (var r = 0; r < rows.GetArrayLength(); r++)
            if (Logic.Text.Fold(Text(Cell(rows[r], col))).StartsWith(Logic.Text.Fold(startsWith), StringComparison.Ordinal)) return r;
        return -1;
    }

    static void Upsert<T>(List<T> list, T item, Func<T, string> key)
    {
        var i = list.FindIndex(x => key(x) == key(item));
        if (i >= 0) list[i] = item; else list.Add(item);
    }

    static JsonElement? Find(JsonElement sheets, string name)
    {
        foreach (var p in sheets.EnumerateObject())
            if (string.Equals(p.Name.Trim(), name, StringComparison.OrdinalIgnoreCase) &&
                p.Value.ValueKind == JsonValueKind.Array) return p.Value;
        return null;
    }

    static JsonElement? Cell(JsonElement row, int col) =>
        row.ValueKind == JsonValueKind.Array && col < row.GetArrayLength() ? row[col] : null;

    static bool IsBlank(JsonElement? cell) =>
        cell is not { } c || c.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ||
        (c.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(c.GetString()));

    static string Text(JsonElement? cell) => cell is not { } c ? "" : c.ValueKind switch
    {
        JsonValueKind.String => (c.GetString() ?? "").Trim(),
        JsonValueKind.Number => Fmt.Num(c.GetDouble()),
        _ => "",
    };

    static bool TryNumber(JsonElement? cell, out double value)
    {
        value = 0;
        if (cell is not { } c) return false;
        if (c.ValueKind == JsonValueKind.Number) { value = c.GetDouble(); return true; }
        if (c.ValueKind == JsonValueKind.String)
            return double.TryParse((c.GetString() ?? "").Trim().Replace(',', '.'),
                NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        return false;
    }

    // Tarih hücresi Excel seri numarası olarak ya da "19.11.2026" / "2026-11-19" metni olarak gelebilir.
    static bool TryDate(JsonElement? cell, out DateOnly date)
    {
        date = default;
        if (cell is not { } c) return false;
        if (c.ValueKind == JsonValueKind.Number)
        {
            var n = c.GetDouble();
            if (n is < 36526 or > 73050) return false;   // 2000-2099 dışı tarih değildir
            date = Dates.FromExcelSerial(n);
            return true;
        }
        if (c.ValueKind != JsonValueKind.String) return false;
        var s = (c.GetString() ?? "").Trim();
        return DateOnly.TryParseExact(s, ["dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }
}
