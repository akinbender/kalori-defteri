using System.Text.Json;
using Microsoft.AspNetCore.Components;

namespace Kalori.Core.Services;

/// <summary>
/// Tarayıcıya özgü her şey bu arayüzün arkasında: IndexedDB, dosya seçme ve indirme,
/// yerel saat, tema. Uygulama mantığı ve arayüz yalnızca bunu görür; testler sahtesini kullanır.
/// </summary>
public interface IPlatform
{
    // Veri (IndexedDB). Her depo bir kayıt türü tutar; anahtar alanı Stores içinde tanımlı.
    Task<List<T>> GetAllAsync<T>(string store);
    Task PutAsync<T>(string store, T item);
    Task PutManyAsync<T>(string store, IEnumerable<T> items);
    Task DeleteAsync(string store, string key);
    Task ClearAsync(string store);
    Task<string?> GetMetaAsync(string key);
    Task SetMetaAsync(string key, string value);

    /// <summary>navigator.storage.persist() ister; kalıcı depolama verildiyse true.</summary>
    Task<bool> RequestPersistAsync();

    // Yerel saat (tarayıcıdan).
    string Today();
    int Hour();
    long NowMs();

    /// <summary>Uygulama öne geldiğinde çağrılır (gün değişmiş olabilir).</summary>
    void OnResume(Action callback);

    // Dosyalar.
    /// <summary>Seçilen .xlsx dosyasını SheetJS ile açar: { sayfa adı: satırlar }.</summary>
    Task<JsonElement> ReadXlsxAsync(ElementReference fileInput);
    Task<string> ReadTextAsync(ElementReference fileInput);
    Task SaveXlsxAsync(string fileName, string sheetName, object?[][] rows);
    Task SaveTextAsync(string fileName, string text, string mime);

    /// <summary>Seçilen ya da çekilen fotoğrafı uzun kenarı 1568 px olacak şekilde küçültüp JPEG olarak verir.</summary>
    Task<Photo?> ReadImageAsync(ElementReference fileInput);

    /// <summary>Sayfayı en üste kaydırır (sekme değişince).</summary>
    Task ScrollTopAsync();

    /// <summary>"system", "light" ya da "dark".</summary>
    Task SetThemeAsync(string theme);
}

public static class Stores
{
    public const string Entries = "entries";   // anahtar: id
    public const string Weights = "weights";   // anahtar: date
    public const string Goals = "goals";       // anahtar: from
    public const string Quick = "quick";       // anahtar: id
    public const string Foods = "foods";       // anahtar: id
    public const string Body = "body";         // anahtar: id
    public const string Workouts = "workouts"; // anahtar: id
    public const string Steps = "steps";       // anahtar: date
}
