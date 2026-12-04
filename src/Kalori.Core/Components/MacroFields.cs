using Kalori.Core.Logic;

namespace Kalori.Core.Components;

/// <summary>Formlardaki kcal / P / K / Y alanlarının metin hali ve doğrulaması.</summary>
public sealed class MacroFields
{
    public string Kcal { get; set; } = "";
    public string P { get; set; } = "";
    public string C { get; set; } = "";
    public string F { get; set; } = "";

    public static MacroFields From(double kcal, double p, double c, double f) => new()
    {
        Kcal = Fmt.Field(kcal), P = Fmt.Field(p), C = Fmt.Field(c), F = Fmt.Field(f),
    };

    public static bool Bad(string text) => !Fmt.TryParse(text, out _);

    public bool Valid => !Bad(Kcal) && !Bad(P) && !Bad(C) && !Bad(F);

    static double Num(string text) => Fmt.TryParse(text, out var v) ? v : 0;

    public double P_ => Num(P);
    public double C_ => Num(C);
    public double F_ => Num(F);

    /// <summary>Makrolardan hesaplanan kalori (4/4/9).</summary>
    public double FromMacros => Math.Round(P_ * 4 + C_ * 4 + F_ * 9);

    /// <summary>Kalori boş bırakılırsa makrolardan hesaplanan değer kullanılır.</summary>
    public double Kcal_ => Kcal.Trim().Length == 0 ? FromMacros : Num(Kcal);
}
