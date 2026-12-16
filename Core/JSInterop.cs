using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Magic.Demo.Core;

public static class JSInterop
{
    private static IJSRuntime? runtime;

    public static void Initialize(IJSRuntime js) => runtime = js;

    public static async Task<string?> GetLocalStorageAsync(string key)
        => runtime is null ? null : await runtime.InvokeAsync<string?>("magicDemo.storage.get", key);

    public static async Task SetLocalStorageAsync(string key, string value)
    {
        if (runtime is not null) await runtime.InvokeVoidAsync("magicDemo.storage.set", key, value);
    }

    public static async Task RemoveLocalStorageAsync(string key)
    {
        if (runtime is not null) await runtime.InvokeVoidAsync("magicDemo.storage.remove", key);
    }

    public static async Task DownloadTextAsync(string fileName, string content)
    {
        if (runtime is not null) await runtime.InvokeVoidAsync("magicDemo.downloadText", fileName, content);
    }

    public static async Task CopyTextAsync(string text)
    {
        if (runtime is not null) await runtime.InvokeVoidAsync("magicDemo.copyText", text);
    }

    public static async Task ClickFileInputAsync(ElementReference element)
    {
        if (runtime is not null) await runtime.InvokeVoidAsync("magicDemo.clickFile", element);
    }
}
