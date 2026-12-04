using System.Text.Json;
using Kalori.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Kalori.Web.Platform;

/// <summary>IPlatform'un tarayıcı hali: wwwroot/js/kalori-web.js içindeki window.kalori nesnesini çağırır.</summary>
public sealed class WebPlatform(IJSRuntime js) : IPlatform, IDisposable
{
    readonly IJSInProcessRuntime _sync = (IJSInProcessRuntime)js;
    DotNetObjectReference<ResumeListener>? _resume;

    public async Task<List<T>> GetAllAsync<T>(string store) =>
        await js.InvokeAsync<List<T>>("kalori.db.getAll", store) ?? [];

    public Task PutAsync<T>(string store, T item) => js.InvokeVoidAsync("kalori.db.put", store, item).AsTask();

    public Task PutManyAsync<T>(string store, IEnumerable<T> items) =>
        js.InvokeVoidAsync("kalori.db.putMany", store, items.ToList()).AsTask();

    public Task DeleteAsync(string store, string key) => js.InvokeVoidAsync("kalori.db.remove", store, key).AsTask();
    public Task ClearAsync(string store) => js.InvokeVoidAsync("kalori.db.clear", store).AsTask();
    public Task<string?> GetMetaAsync(string key) => js.InvokeAsync<string?>("kalori.db.getMeta", key).AsTask();
    public Task SetMetaAsync(string key, string value) => js.InvokeVoidAsync("kalori.db.setMeta", key, value).AsTask();
    public Task<bool> RequestPersistAsync() => js.InvokeAsync<bool>("kalori.persist").AsTask();

    // Saat dilimi verisi uygulamaya gömülmüyor; yerel tarih ve saat tarayıcıdan okunur.
    public string Today() => _sync.Invoke<string>("kalori.today");
    public int Hour() => _sync.Invoke<int>("kalori.hour");
    public long NowMs() => _sync.Invoke<long>("kalori.now");

    public void OnResume(Action callback)
    {
        _resume?.Dispose();
        _resume = DotNetObjectReference.Create(new ResumeListener(callback));
        _sync.InvokeVoid("kalori.onResume", _resume);
    }

    public Task<JsonElement> ReadXlsxAsync(ElementReference fileInput) =>
        js.InvokeAsync<JsonElement>("kalori.files.readXlsx", fileInput).AsTask();

    public Task<string> ReadTextAsync(ElementReference fileInput) =>
        js.InvokeAsync<string>("kalori.files.readText", fileInput).AsTask();

    public Task SaveXlsxAsync(string fileName, string sheetName, object?[][] rows) =>
        js.InvokeVoidAsync("kalori.files.saveXlsx", fileName, sheetName, rows).AsTask();

    public Task SaveTextAsync(string fileName, string text, string mime) =>
        js.InvokeVoidAsync("kalori.files.saveText", fileName, text, mime).AsTask();

    public async Task<Photo?> ReadImageAsync(ElementReference fileInput)
    {
        try { return await js.InvokeAsync<Photo?>("kalori.files.readImage", fileInput); }
        catch (JSException) { return null; }
    }

    public Task ScrollTopAsync() => js.InvokeVoidAsync("scrollTo", 0, 0).AsTask();

    public Task SetThemeAsync(string theme) => js.InvokeVoidAsync("kalori.setTheme", theme).AsTask();

    public void Dispose() => _resume?.Dispose();

    public sealed class ResumeListener(Action callback)
    {
        [JSInvokable] public void Resume() => callback();
    }
}
