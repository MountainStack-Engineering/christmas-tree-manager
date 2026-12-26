using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Radzen;
using System.Data;
using System.Linq.Dynamic.Core;

namespace ChristmasTreeManager.Services;

/// <summary>
/// Der Fachdienst. Blazor-Seiten rufen ihn direkt auf, deshalb prüft jede öffentliche Methode vor jedem Lesen und
/// Schreiben selbst das Recht des angemeldeten Kontos über den gemeinsamen Entscheider, frisch aus dem
/// Identity-Speicher. Ohne Recht wirft sie <see cref="AccessDeniedException"/> mit der Meldung für die Oberfläche und
/// ändert nichts. Interne Teilabfragen laufen über den Datenkontext; für sie zählt die Prüfung der äußeren Methode.
/// </summary>
public partial class ApplicationDbService(ApplicationDbContext context, AccessService access, IConfiguration? configuration = null, RunUpdates? updates = null)
{
    private readonly ApplicationDbContext _context = context;
    private readonly AccessService _access = access;

    // Abholungen, die dieses Konto in dieser Sitzung erfasst hat: Mit „Abholungen erfassen“ allein liest es nur diese.
    private readonly HashSet<string> _createdInSession = new(StringComparer.Ordinal);

    /// <summary>Prüft, ob das Konto eines der Rechte hat; sonst wird die Aktion mit der Zugriffsmeldung abgewiesen.</summary>
    private async Task<Access> Require(params string[] anyOf)
    {
        var current = await _access.CurrentAsync();
        if (anyOf.Any(current.Has)) return current;
        throw new AccessDeniedException(current.DeniedText(anyOf[0]));
    }

    /// <summary>Wie <see cref="Require"/>, dazu muss die Sammeltour im Umfang des Rechts liegen.</summary>
    private async Task<Access> RequireTour(string right, string? tourId)
    {
        var current = await Require(right);
        if (!current.CoversTour(right, tourId)) throw new AccessDeniedException(Rights.Denied(Rights.TourNotAssigned));
        return current;
    }

    /// <summary>Die Sammeltouren, die ein Konto mit diesem Recht erreicht; <c>null</c> für alle.</summary>
    private static IReadOnlySet<string>? ToursOf(Access current, string right) =>
        current.ScopeOf(right) == Rights.AllTours ? null : current.Tours;

    /// <summary>Löschen mit Folgen: Hängen Abholungen daran, braucht es zusätzlich „Abholungen löschen“.</summary>
    private static void RequireDeleteWithPickups(Access current, string what, int pickups)
    {
        if (pickups == 0 || current.Has(Rights.PickupsDelete)) return;
        throw new AccessDeniedException($"{what} hat {pickups} {(pickups == 1 ? "Abholung" : "Abholungen")}. Zum Löschen fehlt Ihnen das Recht „{Rights.LabelOf(Rights.PickupsDelete)}“. Nichts wurde gelöscht.");
    }

    private const string LockStreet = "SELECT 1 FROM \"Streets\" WHERE \"Id\" = {0} FOR UPDATE";
    private const string LockRegistrationPoint = "SELECT 1 FROM \"RegistrationPoints\" WHERE \"Id\" = {0} FOR UPDATE";

    /// <summary>
    /// Beginnt das endgültige Löschen einer Straße oder Annahmestelle. Die Datenbank löscht daran hängende Abholungen
    /// mit. Deshalb darf zwischen dem Zählen der Abholungen und dem Löschen keine andere Sitzung eine Abholung dorthin
    /// verschieben oder dort erfassen: Sonst ginge sie ohne „Abholungen löschen“ verloren. SQLite beginnt die Transaktion
    /// mit der Schreibsperre der Datei (BEGIN IMMEDIATE), andere Schreibvorgänge warten bis zum Ende. PostgreSQL sperrt
    /// die Zeile mit FOR UPDATE; das kollidiert mit der Sperre, die die Fremdschlüsselprüfung einer neuen Zuordnung auf
    /// diese Zeile nimmt. Eine schon laufende Zuordnung zählt danach mit, eine spätere scheitert am gelöschten Satz.
    /// </summary>
    private async Task<IDbContextTransaction> BeginGuardedDelete(string lockSql, string id)
    {
        var transaction = await _context.Database.BeginTransactionAsync();
        if (_context.Database.ProviderName == "Npgsql.EntityFrameworkCore.PostgreSQL")
            await _context.Database.ExecuteSqlRawAsync(lockSql, id);
        return transaction;
    }

    public void Reset() => _context.ChangeTracker.Entries().Where(e => e.Entity is not null).ToList().ForEach(e => e.State = EntityState.Detached);

    public void ApplyQuery<T>(ref IQueryable<T> items, Query? query = null)
    {
        if (query is null) return;

        if (!string.IsNullOrEmpty(query.Filter))
        {
            if (query.FilterParameters is not null)
            {
                if (query.FilterParameters[0] is string stringParam && string.IsNullOrEmpty(stringParam))
                {
                    // can not apply invalid filter param
                }
                else
                {
                    items = items.Where(query.Filter, query.FilterParameters);
                }
            }
            else
            {
                items = items.Where(query.Filter);
            }
        }

        if (!string.IsNullOrEmpty(query.OrderBy))
        {
            items = items.OrderBy(query.OrderBy);
        }

        if (query.Skip.HasValue)
        {
            items = items.Skip(query.Skip.Value);
        }

        if (query.Top.HasValue)
        {
            items = items.Take(query.Top.Value);
        }
    }
}
