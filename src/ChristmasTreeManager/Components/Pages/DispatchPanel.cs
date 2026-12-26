using ChristmasTreeManager.Services;
using Microsoft.AspNetCore.Components;

namespace ChristmasTreeManager.Components.Pages;

public abstract class DispatchPanel : ComponentBase, IDisposable
{
    [Inject] private RunUpdates Updates { get; set; } = null!;
    [Inject] private ILogger<DispatchPanel> Log { get; set; } = null!;
    [Inject] private DispatchService Service { get; set; } = null!;
    private protected DispatchService Dispatch => Service;
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim wake = new(0, 1);
    protected bool Busy;
    protected string? Notice, Error;
    protected abstract Task Read();
    protected abstract void Clear();

    protected override void OnAfterRender(bool firstRender)
    {
        if (!firstRender) return;
        Updates.Changed += Wake;
        _ = Watch(lifetime.Token);
    }

    protected void Wake()
    {
        try { wake.Release(); } catch (SemaphoreFullException) { }
    }

    private async Task Watch(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                try { await Read(); }
                catch (Exception ex)
                {
                    Clear();
                    if (ex is AccessDeniedException) return;
                    Log.LogWarning(ex, "Einsatzdaten konnten nicht geladen werden");
                }
                if (token.IsCancellationRequested) return;
                StateHasChanged();
                await wake.WaitAsync(TimeSpan.FromSeconds(20), token);
                await Task.Delay(200, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { if (!token.IsCancellationRequested) StateHasChanged(); }
    }

    protected async Task Act(Func<Task> action, string message)
    {
        if (Busy) return;
        Busy = true;
        Error = Notice = null;
        try { await action(); Notice = message; }
        catch (SeasonException ex) { Error = ex.Message; }
        catch (AccessDeniedException) { Clear(); Error = "Zugriff nicht mehr möglich."; }
        catch (Exception ex)
        {
            Error = "Aktion fehlgeschlagen. Bitte den aktuellen Stand prüfen.";
            Log.LogWarning(ex, "Einsatzaktion fehlgeschlagen");
        }
        finally { Busy = false; Wake(); }
    }

    protected static string Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, PayPalApi.Berlin).ToString("dd.MM. HH:mm");
    public void Dispose()
    {
        Updates.Changed -= Wake;
        lifetime.Cancel();
        lifetime.Dispose();
        GC.SuppressFinalize(this);
    }
}
