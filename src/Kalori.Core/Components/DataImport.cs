using Kalori.Core.Logic;
using Kalori.Core.Models;
using Kalori.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Kalori.Core.Components;

/// <summary>Kurulum ve ayarlar ekranının ortak içe aktarma adımları.</summary>
public static class DataImport
{
    /// <summary>Excel dosyasını okuyup veriye katar. Sonuç metnini döner; hata varsa null ve uyarı.</summary>
    public static async Task<(bool Ok, string Message)> XlsxAsync(AppState state, IPlatform platform, ElementReference input)
    {
        ImportResult parsed;
        try
        {
            parsed = XlsxImport.Parse(await platform.ReadXlsxAsync(input));
        }
        catch (Exception)
        {
            return (false, "Dosya açılamadı. kalori_takip.xlsx biçiminde bir Excel dosyası seç.");
        }
        if (parsed.IsEmpty) return (false, "Dosyada aktarılacak kayıt bulunamadı.");

        var s = await state.ImportAsync(parsed);
        var parts = new List<string> { $"{s.Entries} kayıt" };
        if (s.Weights > 0) parts.Add($"{s.Weights} tartı");
        if (s.Goals > 0) parts.Add($"{s.Goals} hedef");
        if (s.Body > 0) parts.Add($"{s.Body} S400 ölçümü");
        if (s.Workouts > 0) parts.Add($"{s.Workouts} antrenman");
        if (s.Steps > 0) parts.Add($"{s.Steps} gün adım");
        var text = string.Join(", ", parts) + " aktarıldı";
        if (s.SkippedEntries > 0) text += $" ({s.SkippedEntries} kayıt zaten vardı)";
        return (true, text);
    }

    public static async Task<Backup?> ReadBackupAsync(IPlatform platform, ElementReference input)
    {
        try { return AppState.ParseBackup(await platform.ReadTextAsync(input)); }
        catch (Exception) { return null; }
    }
}
