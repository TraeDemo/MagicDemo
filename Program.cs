using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;
using Magic.Demo;
using Magic.Demo.Batch;
using Magic.Demo.Core;
using Magic.Demo.Devices;
using Magic.Demo.Scripting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddScoped<VirtualFileSystem>();
builder.Services.AddScoped<DemoConfigService>();
builder.Services.AddSingleton<DeviceSimulationService>();
builder.Services.AddScoped<DemoStateService>();
builder.Services.AddScoped<BatchInterpreter>();
builder.Services.AddScoped<ScriptLibrary>();
builder.Services.AddScoped<ScriptTemplateService>();
builder.Services.AddScoped<TemplateLibraryService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<DocumentService>();
builder.Services.AddScoped<TaskBoardService>();
builder.Services.AddScoped<ScriptCompiler>();
builder.Services.AddScoped<ScriptRunner>();

var host = builder.Build();
JSInterop.Initialize(host.Services.GetRequiredService<IJSRuntime>());
await host.Services.GetRequiredService<DemoStateService>().InitializeAsync();
host.Services.GetRequiredService<DemoConfigService>().Refresh();
host.Services.GetRequiredService<UserService>().Initialize();
await host.RunAsync();
