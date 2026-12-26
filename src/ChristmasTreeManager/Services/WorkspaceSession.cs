using ChristmasTreeManager.Models;

namespace ChristmasTreeManager.Services;

public enum StatusKind
{
    Ok,
    Warning,
    Error
}

/// <summary>Eine Meldung der Statusausgabe im gemeinsamen Rahmen, optional mit einem Link zur nächsten Aktion.</summary>
public sealed record StatusMessage(StatusKind Kind, string Text, string? LinkLabel = null, string? LinkHref = null, string? Note = null)
{
    /// <summary>
    /// Meldung nach dem Speichern: nennt die Sammeltour der Straße oder warnt, wenn sie fehlt. Verweise erscheinen nur,
    /// wenn das Konto ihr Ziel öffnen darf.
    /// </summary>
    public static StatusMessage ForSavedPickup(PickupRow row, string? note = null, Access? access = null)
    {
        var saved = $"Abholung gespeichert: {row.Customer}, {row.Address}.";
        if (row.CollectionTourId is null)
        {
            // Bis zum Paket für Straßen führt der Link auf die heutige Straßenseite.
            var toStreets = access is null || access.Has(Rights.StreetsMaintain);
            return new(StatusKind.Warning, $"{saved} Achtung: {row.StreetName} gehört noch zu keiner Sammeltour.", toStreets ? "Straße einer Tour zuordnen" : null, toStreets ? "streets" : null, note);
        }

        var toTour = access is null || access.CoversTour(Rights.ToursRead, row.CollectionTourId);
        return new(StatusKind.Ok, $"{saved} Sie steht auf {row.CollectionTourName}.", toTour ? $"{row.CollectionTourName} öffnen" : null,
            toTour ? $"collection-tours/{Uri.EscapeDataString(row.CollectionTourId)}/registrations" : null, note);
    }
}

/// <summary>Eine in dieser Sitzung erfasste Abholung für die Seitenspalte des Formulars.</summary>
public sealed record RecentPickup(string Id, string Title, string? TourName);

/// <summary>
/// Zustand einer Sitzung (ein Dienst je Verbindung): die Statusausgabe des Rahmens und die zuletzt erfassten
/// Abholungen. Er bleibt beim Wechsel zwischen Formular und Liste erhalten, solange nicht neu geladen wird.
/// </summary>
public sealed class WorkspaceSession
{
    public const int RecentLimit = 5;
    public const string MergeNotice = "Mit bestehender Anmeldung zusammengeführt. Bäume und Beträge wurden addiert.";
    internal string? MergedPickupId { get; set; }

    private readonly List<RecentPickup> _recent = [];

    public StatusMessage? Status { get; private set; }

    /// <summary>Adresse der Seite, auf der die Meldung entstand.</summary>
    public string? StatusLocation { get; private set; }

    public IReadOnlyList<RecentPickup> RecentPickups => _recent;

    public event Action? Changed;

    public void ShowStatus(StatusMessage message, string location)
    {
        Status = message;
        StatusLocation = location;
        Changed?.Invoke();
    }

    public void ClearStatus()
    {
        if (Status is null) return;
        Status = null;
        StatusLocation = null;
        Changed?.Invoke();
    }

    /// <summary>
    /// Nach einer Navigation: entfernt die Meldung der vorherigen Seite. Eine Meldung, die die Zielseite beim
    /// Aufbau schon gesetzt hat, bleibt stehen.
    /// </summary>
    public void ClearStatusUnlessAt(string location)
    {
        if (!string.Equals(StatusLocation, location, StringComparison.Ordinal)) ClearStatus();
    }

    public void RememberPickup(PickupRow row)
    {
        _recent.RemoveAll(r => r.Id == row.Id);
        _recent.Insert(0, new RecentPickup(row.Id, $"{row.Customer}, {row.Address}", row.CollectionTourName));
        if (_recent.Count > RecentLimit) _recent.RemoveRange(RecentLimit, _recent.Count - RecentLimit);
    }
}
