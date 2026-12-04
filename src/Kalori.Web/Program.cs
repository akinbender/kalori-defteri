using Kalori.Core;
using Kalori.Core.Services;
using Kalori.Web.Platform;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

// Arayüzün tamamı Kalori.Core içinde; burası yalnızca tarayıcı tarafını bağlar.
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Fotoğraf servisi uygulamanın sunulduğu adresin /api/ yolunda (serve-phone.py aktarır).
builder.Services.AddScoped(_ => new HttpClient
{
    BaseAddress = new Uri(builder.HostEnvironment.BaseAddress),
    Timeout = TimeSpan.FromSeconds(120),
});
builder.Services.AddScoped<IPlatform, WebPlatform>();
builder.Services.AddKaloriCore();

await builder.Build().RunAsync();
