using System.Text.Json;
using CatToMoon.Shared.Models;
using Microsoft.JSInterop;

namespace CatToMoon.Client.Pwa.Services;

public sealed class IndexedDbCommandQueue(IJSRuntime js) : IAsyncDisposable
{
    private IJSObjectReference? _module;

    private async ValueTask<IJSObjectReference> GetModuleAsync()
    {
        if (_module is not null)
            return _module;

        try
        {
            _module = await js.InvokeAsync<IJSObjectReference>("import", "./js/offlineQueue.js");
            return _module;
        }
        catch (JSException ex)
        {
            throw new InvalidOperationException("Failed to load IndexedDB JS module.", ex);
        }
    }

    public async ValueTask EnqueueAsync(OfflineCommandDto command)
    {
        try
        {
            var mod = await GetModuleAsync();
            var json = JsonSerializer.Serialize(command, MissionJsonContext.Default.OfflineCommandDto);
            await mod.InvokeVoidAsync("enqueueCommand", json);
        }
        catch (JSException)
        {
            // Ignore transient JS interop failures when browser storage is locked
        }
    }

    public async ValueTask<List<OfflineCommandDto>> GetAllAsync()
    {
        try
        {
            var mod = await GetModuleAsync();
            var json = await mod.InvokeAsync<string>("getAllCommandsJson");
            return JsonSerializer.Deserialize(json, MissionJsonContext.Default.ListOfflineCommandDto) ?? [];
        }
        catch (JSException)
        {
            return [];
        }
    }

    public async ValueTask ClearAsync()
    {
        try
        {
            var mod = await GetModuleAsync();
            await mod.InvokeVoidAsync("clearCommands");
        }
        catch (JSException)
        {
            // Ignore transient JS interop failures
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            try
            {
                await _module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // Safe to ignore on page unload
            }
        }
    }
}
