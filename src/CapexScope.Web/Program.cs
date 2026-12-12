using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using CapexScope.Web;
using CapexScope.Web.State;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.Services.AddSingleton<BrowserIo>();
builder.Services.AddSingleton<AppState>();
await builder.Build().RunAsync();
