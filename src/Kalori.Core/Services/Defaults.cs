using Kalori.Core.Models;

namespace Kalori.Core.Services;

/// <summary>İlk açılıştaki başlangıç değerleri. Kişisel kayıt içermez; kayıtlar yalnızca içe aktarmayla gelir.</summary>
public static class Defaults
{
    public static List<Goal> Goals() =>
    [
        new() { From = "2026-11-19", Kcal = 2480, P = 160, C = 289, F = 76 },
        new() { From = "2026-11-28", Kcal = 2360, P = 160, C = 259, F = 76 },
    ];

    public static List<QuickItem> Quick()
    {
        QuickItem[] items =
        [
            new() { Name = "Kahvaltı karışımı", Meal = Meals.Breakfast, Kcal = 505, P = 37, C = 50, F = 17 },
            new() { Name = "Shake 2 ölçek + 400 ml süt", Meal = Meals.Shake, Kcal = 408, P = 60, C = 21, F = 9 },
            new() { Name = "Shake 1 ölçek + 200 ml süt", Meal = Meals.Shake, Kcal = 203, P = 30, C = 10, F = 5 },
            new() { Name = "Pirinç 80 g + tavuk 150 g + salata", Meal = "", Kcal = 560, P = 54, C = 68, F = 6 },
            new() { Name = "Pirinç 80 g + beyaz balık + sebze + salata", Meal = "", Kcal = 550, P = 48, C = 88, F = 4 },
            new() { Name = "Enginar + 4 sarma + 2 ton balığı", Meal = "", Kcal = 535, P = 33, C = 27, F = 31 },
            new() { Name = "Meyve suyu 1 bardak", Meal = Meals.Drink, Kcal = 65, P = 1, C = 15, F = 0 },
            new() { Name = "Fıstık 35 g", Meal = Meals.Snack, Kcal = 205, P = 9, C = 6, F = 18 },
            new() { Name = "Efervesan tablet", Meal = Meals.Supplement, Kcal = 8, P = 0, C = 1, F = 0 },
            new() { Name = "Espresso", Meal = Meals.Drink, Kcal = 3, P = 0, C = 0, F = 0 },
        ];
        for (var i = 0; i < items.Length; i++)
        {
            items[i].Id = $"varsayilan-{i + 1:00}";
            items[i].Order = i;
        }
        return [.. items];
    }

    /// <summary>
    /// Config/nutrition.json'daki etiket değerleri. Proteinli süt içeceğinin etiketinde yalnızca
    /// kalori ve protein var; karbonhidrat ve yağ etiket fotoğrafıyla tamamlanabilir.
    /// </summary>
    public static List<Food> Foods() =>
    [
        new() { Id = "varsayilan-protein-tozu", Name = "Protein tozu", Aliases = ["whey", "protein"], Basis = "g",
                Kcal = 367, P = 75, C = 6, F = 3, Units = [new("ölçek", 32)], Note = "1 ölçek 32 g.", Source = "varsayılan" },
        new() { Id = "varsayilan-yarim-yagli-sut", Name = "Yarım yağlı süt (%1,5)", Aliases = ["yarım yağlı süt", "süt"], Basis = "g",
                Kcal = 41.9, P = 3.0, C = 4.1, F = 1.5, Units = [new("bardak", 200)], Source = "varsayılan" },
        new() { Id = "varsayilan-proteinli-sut", Name = "Proteinli süt içeceği", Aliases = ["proteinli süt"], Basis = "ml",
                Kcal = 84, P = 7, C = 0, F = 0, Note = "Etikette yalnızca kalori ve protein var.", Source = "varsayılan" },
        new() { Id = "varsayilan-kahvalti-sutu", Name = "Kahvaltı sütü", Aliases = [], Basis = "g",
                Kcal = 62.95, P = 5, C = 2.05, F = 0.75, Units = [new("porsiyon", 200)],
                Note = "100 ml proteinli süt içeceği + 100 g yarım yağlı süt (200 g).", Source = "varsayılan" },
    ];
}
