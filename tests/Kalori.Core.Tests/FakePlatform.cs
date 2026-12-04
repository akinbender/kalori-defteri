using System.Text.Json;
using Kalori.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Kalori.Core.Tests;

/// <summary>IndexedDB yerine bellekte duran sahte platform. Kayıtlar JSON olarak tutulur, gerçek depo gibi kopyalanır.</summary>
public sealed class FakePlatform : IPlatform
{
    public Dictionary<string, Dictionary<string, string>> Data { get; } = [];
    public Dictionary<string, string> Meta { get; } = [];
    public string TodayValue { get; set; } = "2026-12-02";
    public int HourValue { get; set; } = 12;
    public long Clock { get; set; } = 1_000_000;
    public List<(string Name, object?[][] Rows)> SavedSheets { get; } = [];
    public Action? Resume { get; private set; }

    static readonly Dictionary<string, string> Keys = new()
    {
        [Stores.Entries] = "id", [Stores.Weights] = "date", [Stores.Goals] = "from", [Stores.Quick] = "id",
        [Stores.Foods] = "id", [Stores.Body] = "id", [Stores.Workouts] = "id", [Stores.Steps] = "date",
    };

    Dictionary<string, string> Store(string name) =>
        Data.TryGetValue(name, out var s) ? s : Data[name] = [];

    public Task<List<T>> GetAllAsync<T>(string store) =>
        Task.FromResult(Store(store).Values.Select(j => JsonSerializer.Deserialize<T>(j)!).ToList());

    public Task PutAsync<T>(string store, T item)
    {
        var json = JsonSerializer.Serialize(item);
        using var doc = JsonDocument.Parse(json);
        Store(store)[doc.RootElement.GetProperty(Keys[store]).GetString()!] = json;
        return Task.CompletedTask;
    }

    public async Task PutManyAsync<T>(string store, IEnumerable<T> items)
    {
        foreach (var item in items.ToList()) await PutAsync(store, item);
    }

    public Task DeleteAsync(string store, string key) { Store(store).Remove(key); return Task.CompletedTask; }
    public Task ClearAsync(string store) { Store(store).Clear(); return Task.CompletedTask; }
    public Task<string?> GetMetaAsync(string key) => Task.FromResult(Meta.GetValueOrDefault(key));
    public Task SetMetaAsync(string key, string value) { Meta[key] = value; return Task.CompletedTask; }
    public Task<bool> RequestPersistAsync() => Task.FromResult(true);
    public string Today() => TodayValue;
    public int Hour() => HourValue;
    public long NowMs() => Clock += 1000;
    public void OnResume(Action callback) => Resume = callback;
    public Task<JsonElement> ReadXlsxAsync(ElementReference fileInput) => throw new NotSupportedException();
    public Task<string> ReadTextAsync(ElementReference fileInput) => throw new NotSupportedException();
    public Task SaveXlsxAsync(string fileName, string sheetName, object?[][] rows) { SavedSheets.Add((fileName, rows)); return Task.CompletedTask; }
    public Task SaveTextAsync(string fileName, string text, string mime) => Task.CompletedTask;
    public Task SetThemeAsync(string theme) => Task.CompletedTask;
    public Task ScrollTopAsync() => Task.CompletedTask;
    public Task<Photo?> ReadImageAsync(ElementReference fileInput) => Task.FromResult<Photo?>(null);
}
