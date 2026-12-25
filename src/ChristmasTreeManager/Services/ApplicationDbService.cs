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
public partial class ApplicationDbService(ApplicationDbContext context, AccessService access, IConfiguration? configuration = null)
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

    /// <summary>Start liest Tageswerte und nur die fünf angezeigten Adressen. Mit dem Geldrecht
    /// allein verlassen ausschließlich Tageswerte für Bäume und Beträge die Datenbank.</summary>
    public async Task<PickupOverview> GetPickupOverview(CancellationToken cancellationToken = default)
    {
        var current = await Require(Rights.PickupsRead, Rights.Money);
        var read = current.Has(Rights.PickupsRead);
        var money = current.Has(Rights.Money);
        var rows = _context.Registrations.AsNoTracking();
        // Überzahlungen je Anmeldung zählen einzeln. Eine Unterzahlung schmälert keine andere Spende.
        // Separate Zahlungen werden zuerst gruppiert, damit Bäume und Grundbetrag nur einmal zählen.
        var extras = _context.PayPalImports.AsNoTracking().Where(p => p.ExtraDonationCents != null);
        var extraDays = money ? await extras.Where(p => p.RegistrationId != null)
            .GroupBy(p => p.Registration!.RegistrationDate.Date)
            .Select(g => new { Day = g.Key, Amount = g.Sum(p => p.ExtraDonationCents!.Value) })
            .ToDictionaryAsync(g => g.Day, g => g.Amount / 100d, cancellationToken) : new Dictionary<DateTime, double>();
        var unassigned = money ? await extras.Where(p => p.RegistrationId == null)
            .SumAsync(p => p.ExtraDonationCents!.Value, cancellationToken) / 100d : 0;
        var amounts = rows.Select(r => new
        {
            r.RegistrationDate, r.RegistrationPointId, Point = r.RegistrationPoint.Name,
            Trees = (long)r.TreeCount, r.Donation,
            Extra = r.Donation > r.TreeCount * PickupOverview.PricePerTree
                ? r.Donation - r.TreeCount * PickupOverview.PricePerTree : 0
        });
        var summaries = await amounts.GroupBy(item => item.RegistrationDate.Date).OrderBy(g => g.Key)
            .Select(g => new PickupDay(g.Key, g.Sum(i => i.Trees), read ? g.Count() : null,
                money ? g.Sum(i => i.Donation) : null, money ? g.Sum(i => i.Extra) : null))
            .ToListAsync(cancellationToken);
        var days = summaries.Select(d => d with
        {
            Revenue = d.Revenue + extraDays.GetValueOrDefault(d.Date),
            Donations = d.Donations + extraDays.GetValueOrDefault(d.Date)
        }).ToList();
        if (!read) return new(days, [], [], read, money, unassigned);

        var extraPoints = money ? await extras.Where(p => p.RegistrationId != null)
            .GroupBy(p => p.Registration!.RegistrationPointId)
            .Select(g => new { Id = g.Key, Amount = g.Sum(p => p.ExtraDonationCents!.Value) })
            .ToDictionaryAsync(g => g.Id, g => g.Amount / 100d, cancellationToken) : new Dictionary<string, double>();
        var groups = await amounts.GroupBy(i => new { i.RegistrationPointId, i.Point })
            .OrderByDescending(g => g.Sum(i => i.Trees)).ThenBy(g => g.Key.Point)
            .Select(g => new { g.Key, Trees = g.Sum(i => i.Trees), Count = g.Count(),
                Revenue = money ? g.Sum(i => i.Donation) : (double?)null,
                Tips = money ? g.Sum(i => i.Extra) : (double?)null })
            .ToListAsync(cancellationToken);
        var points = groups.Select(g =>
        {
            double? extra = money ? extraPoints.GetValueOrDefault(g.Key.RegistrationPointId) : null;
            return new PointTotal(g.Key.Point, g.Trees, g.Count, g.Revenue + extra, g.Tips, extra);
        }).ToList();
        var recent = await rows.OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id)
            .Take(5)
            .Select(item => new OverviewPickup(item.Customer, item.Street.Name, item.Housenumber,
                item.HousenumberPostfix, item.TreeCount, item.Street.CollectionTourId,
                item.Street.CollectionTour == null ? null : item.Street.CollectionTour.Name))
            .ToListAsync(cancellationToken);
        return new(days, points, recent, read, money, unassigned);
    }

    public async Task<IQueryable<Registration>> GetRegistrations(Query? query = null)
    {
        await Require(Rights.PickupsRead, Rights.PickupsExport);
        // Straße und Annahmestelle gehören zu jeder Zeile, auch ohne „$expand“ in der Adresse.
        var items = _context.Registrations.Include(item => item.Street).Include(item => item.RegistrationPoint).AsQueryable();

        if (query is not null)
        {
            if (!string.IsNullOrEmpty(query.Expand))
            {
                var propertiesToExpand = query.Expand.Split(',');
                foreach (var p in propertiesToExpand)
                {
                    items = items.Include(p.Trim());
                }
            }

            ApplyQuery(ref items, query);
        }

        return await Task.FromResult(items.Select(Registration.FromEntity).AsQueryable());
    }

    public async Task<IQueryable<RegistrationExport>> GetRegistrationsForCollectionTour(string collectionTourId)
    {
        var current = await RequireTour(Rights.ToursRead, collectionTourId);
        return (await GetCollectionStreetGroups(collectionTourId, WithoutMail(current, Rights.ToursRead)))
            .SelectMany(street => street.Pickups).AsQueryable();
    }

    /// <summary>Beim Umfang „Zugeordnete Touren“ zeigt keine Tourausgabe die E-Mail.</summary>
    private static bool WithoutMail(Access current, string right) => current.ScopeOf(right) != Rights.AllTours;

    private async Task<List<CollectionStreetGroup>> GetCollectionStreetGroups(string collectionTourId, bool withoutMail, bool printMap = false)
    {
        var registrations = await _context.Registrations.AsNoTracking()
            .Where(item => item.Street.CollectionTourId == collectionTourId)
            .Include(item => item.Street)
            .OrderBy(item => item.Street.CollectionTourOrderNumber)
            .ThenBy(item => item.Street.Name)
            .ThenBy(item => item.StreetId)
            .ThenBy(item => item.Housenumber)
            .ThenBy(item => item.HousenumberPostfix)
            .ThenBy(item => item.Id)
            .ToListAsync();

        return registrations.GroupBy(item => new { item.StreetId, item.Street.CollectionTourOrderNumber, item.Street.Name })
            .Select(group => new CollectionStreetGroup(group.Key.StreetId, group.Key.CollectionTourOrderNumber, group.Key.Name,
                group.Select(r => RegistrationExport.FromEntity(r, printMap)).Select(pickup =>
                {
                    if (withoutMail) pickup.Mail = string.Empty;
                    return pickup;
                }).ToList()))
            .ToList();
    }

    public async Task<Registration?> GetRegistrationById(string id)
    {
        await Require(Rights.PickupsEdit);
        var items = _context.Registrations
            .Include(i => i.Street)
            .Include(i => i.RegistrationPoint)
            .Where(i => i.Id == id)
            .AsNoTracking();

        var itemToReturn = items.FirstOrDefault();
        if (itemToReturn is null) return null;

        return await Task.FromResult(Registration.FromEntity(itemToReturn));
    }

    /// <summary>
    /// Alle Abholungen für die Liste. Straße, deren Sammeltour und Annahmestelle werden ausdrücklich geladen,
    /// ohne Änderungsverfolgung, damit die Tour dem Stand der Datenbank entspricht.
    /// </summary>
    public async Task<List<PickupRow>> GetPickupRows(CancellationToken cancellationToken = default)
    {
        await Require(Rights.PickupsRead);
        var entities = await PickupQuery().ToListAsync(cancellationToken);
        return entities.Select(PickupRow.FromEntity).ToList();
    }

    /// <summary>
    /// Eine Abholung mit ihrer Tour, frisch gelesen; <c>null</c>, wenn es die ID nicht gibt. Mit „Abholungen erfassen“
    /// allein nur Abholungen, die das Konto in dieser Sitzung erfasst hat, für die Meldung nach dem Speichern.
    /// </summary>
    public async Task<PickupRow?> GetPickupRowById(string id, CancellationToken cancellationToken = default)
    {
        var current = await Require(Rights.PickupsRead, Rights.PickupsCreate);
        if (!current.Has(Rights.PickupsRead) && !_createdInSession.Contains(id)) throw new AccessDeniedException(current.DeniedText(Rights.PickupsRead));
        var entity = await PickupQuery().FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
        return entity is null ? null : PickupRow.FromEntity(entity);
    }

    private IQueryable<RegistrationEntity> PickupQuery()
    {
        return _context.Registrations
            .AsNoTracking()
            .Include(i => i.Street).ThenInclude(s => s.CollectionTour)
            .Include(i => i.RegistrationPoint);
    }

    public async Task<Registration> CreateRegistration(string user, Registration registration)
    {
        await Require(Rights.PickupsCreate);
        var entity = registration.ToEntity();
        entity.CreatedBy = user;
        entity.CreatedAt = DateTime.UtcNow;
        entity.UpdatedBy = string.Empty;
        entity.UpdatedAt = DateTime.UtcNow;

        try
        {
            await using var tx = _context.Database.CurrentTransaction == null
                ? await _context.Database.BeginTransactionAsync() : null;
            await ActionSeason.RequireOpen(_context, [ActionSeason.Year(entity.RegistrationDate)]);
            _context.Registrations.Add(entity);
            _context.SaveChanges();
            if (tx != null) await tx.CommitAsync();
        }
        catch
        {
            _context.Entry(entity).State = EntityState.Detached;
            throw;
        }

        // FromEntity reads the street and registration point; load them in case they were not tracked by this context.
        _context.Entry(entity).Reference(e => e.Street).Load();
        _context.Entry(entity).Reference(e => e.RegistrationPoint).Load();
        _createdInSession.Add(entity.Id);

        return Registration.FromEntity(entity);
    }

    public async Task<Registration> UpdateRegistration(string user, string id, Registration registration)
    {
        await Require(Rights.PickupsEdit);
        await using var tx = _context.Database.CurrentTransaction == null
            ? await _context.Database.BeginTransactionAsync() : null;
        await ActionSeason.RequireOpen(_context, [ActionSeason.Year(registration.RegistrationDate)]);
        var itemToUpdate = _context.Registrations
            .Where(i => i.Id == id)
            .FirstOrDefault();
        if (itemToUpdate is null)
        {
            throw new Exception("Item no longer available");
        }

        if (ActionSeason.Year(itemToUpdate.RegistrationDate) != ActionSeason.Year(registration.RegistrationDate)
            && await _context.PayPalImports.AnyAsync(p => p.RegistrationId == id))
            throw new SeasonException("Eine Abholung mit PayPal-Zahlung kann nicht in ein anderes Aktionsjahr verschoben werden.");
        var entryToUpdate = _context.Entry(itemToUpdate);
        entryToUpdate.Entity.RegistrationPointId = registration.RegistrationPointId!;
        entryToUpdate.Entity.RegistrationDate = registration.RegistrationDate;
        entryToUpdate.Entity.Customer = registration.Customer!;
        if (itemToUpdate.StreetId != registration.StreetId || itemToUpdate.Housenumber != registration.Housenumber ||
            itemToUpdate.HousenumberPostfix != registration.HousenumberPostfix)
        {
            entryToUpdate.Entity.PickupLatitude = null;
            entryToUpdate.Entity.PickupLongitude = null;
            entryToUpdate.Property(r => r.PickupLatitude).IsModified = true;
            entryToUpdate.Property(r => r.PickupLongitude).IsModified = true;
        }
        entryToUpdate.Entity.StreetId = registration.StreetId!;
        entryToUpdate.Entity.Housenumber = registration.Housenumber!.Value;
        entryToUpdate.Entity.HousenumberPostfix = registration.HousenumberPostfix;
        entryToUpdate.Entity.Phone = registration.Phone!;
        entryToUpdate.Entity.Mail = registration.Mail!;
        entryToUpdate.Entity.TreeCount = registration.TreeCount;
        entryToUpdate.Entity.Donation = registration.Donation;
        entryToUpdate.Entity.Comment = registration.Comment;
        entryToUpdate.Entity.UpdatedBy = user;
        entryToUpdate.Entity.UpdatedAt = DateTime.UtcNow;
        // Nur geänderte Felder schreiben. Das Fahrzeug kann inzwischen den Einsatzstatus geändert haben.
        _context.SaveChanges();
        if (tx != null) await tx.CommitAsync();

        // FromEntity liest Straße und Annahmestelle. Dieser Kontext hat sie nicht unbedingt geladen, und nach einem Wechsel
        // gehören sie zur neuen Zuordnung: Die gespeicherte Abholung samt beider Beziehungen frisch lesen.
        var saved = await PickupQuery().FirstAsync(i => i.Id == id);
        return Registration.FromEntity(saved);
    }

    public async Task<Registration> DeleteRegistration(string id)
    {
        await Require(Rights.PickupsDelete);
        // FromEntity reads the street and registration point; load them with the registration, because this context may not track them.
        var itemToDelete = _context.Registrations
            .Include(i => i.Street)
            .Include(i => i.RegistrationPoint)
            .FirstOrDefault(i => i.Id == id);

        if (itemToDelete is null)
        {
            throw new Exception("Item no longer available");
        }

        _context.Registrations.Remove(itemToDelete);
        try
        {
            _context.SaveChanges();
        }
        catch
        {
            _context.Entry(itemToDelete).State = EntityState.Unchanged;
            throw;
        }

        return Registration.FromEntity(itemToDelete);
    }

    public async Task<IQueryable<CollectionTourEntity>> GetCollectionTourEntities()
    {
        var current = await Require(Rights.ToursRead);
        return InScope(_context.CollectionTours.AsQueryable(), ToursOf(current, Rights.ToursRead));
    }

    private static IQueryable<CollectionTourEntity> InScope(IQueryable<CollectionTourEntity> tours, IReadOnlySet<string>? scope)
    {
        if (scope is null) return tours;
        var ids = scope.ToArray();
        return tours.Where(tour => ids.Contains(tour.Id));
    }

    /// <summary>
    /// Die Tourliste mit „Sammeltouren lesen“, nur Touren im Umfang. Als Auswahl für Abholungen und Straßen nur Id und
    /// Name aller Touren: ohne „Sammeltouren lesen“ immer, mit <paramref name="forChoice"/> auch dann, wenn das Konto
    /// zusätzlich Touren lesen darf, sofern es „Straßen pflegen“ oder „Abholungen suchen und lesen“ hat. Die Rechte
    /// addieren sich, ein engerer Tourumfang verkleinert die Auswahl nicht. Der Zweck allein erteilt kein Recht.
    /// </summary>
    public async Task<IQueryable<CollectionTour>> GetCollectionTours(Query? query = null, bool forChoice = false)
    {
        var current = await Require(Rights.ToursRead, Rights.PickupsRead, Rights.StreetsMaintain);
        if (!current.Has(Rights.ToursRead) || (forChoice && (current.Has(Rights.PickupsRead) || current.Has(Rights.StreetsMaintain))))
        {
            var choices = await _context.CollectionTours.AsNoTracking().OrderBy(tour => tour.Name).ThenBy(tour => tour.Id)
                .Select(tour => new { tour.Id, tour.Name }).ToListAsync();
            return choices.Select(tour => new CollectionTour { Id = tour.Id, Name = tour.Name }).AsQueryable();
        }

        var items = InScope(_context.CollectionTours.AsQueryable(), ToursOf(current, Rights.ToursRead));

        if (query is not null)
        {
            if (!string.IsNullOrEmpty(query.Expand))
            {
                var propertiesToExpand = query.Expand.Split(',');
                foreach (var p in propertiesToExpand)
                {
                    items = items.Include(p.Trim());
                }
            }

            ApplyQuery(ref items, query);
        }

        return await Task.FromResult(items.Select(CollectionTour.FromEntity).AsQueryable());
    }

    public async Task<List<CollectionTourSummary>> GetCollectionTourSummaries()
    {
        var current = await Require(Rights.ToursRead);
        var tours = await InScope(_context.CollectionTours.AsNoTracking(), ToursOf(current, Rights.ToursRead)).OrderBy(tour => tour.Name).ThenBy(tour => tour.Id)
            .Select(tour => new
            {
                Tour = tour,
                StreetCount = tour.Streets.Count,
                PickupCount = tour.Streets.SelectMany(street => street.Registrations).Count(),
                TreeCount = tour.Streets.SelectMany(street => street.Registrations).Sum(item => (long)item.TreeCount)
            })
            .ToListAsync();

        return tours.Select(item => new CollectionTourSummary(CollectionTour.FromEntity(item.Tour),
            item.StreetCount, item.PickupCount, item.TreeCount)).ToList();
    }

    /// <summary>Das Tourdetail mit Kopf, Zählern und Abholungen; beim Umfang „Zugeordnete Touren“ ohne E-Mail.</summary>
    public async Task<CollectionTourDetail?> GetCollectionTourDetail(string id)
    {
        var current = await RequireTour(Rights.ToursRead, id);
        var tour = await GetCollectionTourById(id);
        if (tour is null) return null;

        var streetCount = await _context.Streets.CountAsync(street => street.CollectionTourId == id);
        return new(tour, streetCount, await GetCollectionStreetGroups(id, WithoutMail(current, Rights.ToursRead)));
    }

    /// <summary>
    /// Die Ausgabe einer Tour, für PDF mit „Tour als PDF ausdrucken“, für CSV und Excel mit „Sammellisten als Datei
    /// ausgeben“, jeweils nur für Touren im Umfang. Das PDF enthält weder Telefon noch E-Mail, die Dateien beim Umfang
    /// „Zugeordnete Touren“ keine E-Mail.
    /// </summary>
    public async Task<CollectionTourExport?> GetCollectionTourExport(string collectionTourId, CollectionTourOutput output)
    {
        var right = output == CollectionTourOutput.Pdf ? Rights.ToursPrint : Rights.ToursExport;
        var current = await RequireTour(right, collectionTourId);
        var tour = await GetCollectionTourById(collectionTourId);
        if (tour is null) return null;

        var pickups = (await GetCollectionStreetGroups(collectionTourId, WithoutMail(current, right),
            printMap: output == CollectionTourOutput.Pdf)).SelectMany(street => street.Pickups).ToList();
        if (output == CollectionTourOutput.Pdf)
        {
            foreach (var pickup in pickups)
            {
                pickup.Phone = string.Empty;
                pickup.Mail = string.Empty;
            }
        }

        return CollectionTourExport.Create(tour, pickups);
    }

    /// <summary>Der Tourkopf für Tourdetail, Ausgabe und Bearbeitungsformular, mit „Sammeltouren lesen“ und nur im Umfang.</summary>
    public async Task<CollectionTour?> GetCollectionTourById(string id)
    {
        await RequireTour(Rights.ToursRead, id);
        var tour = await _context.CollectionTours.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
        return tour is null ? null : CollectionTour.FromEntity(tour);
    }

    public async Task<CollectionTour> CreateCollectionTour(string user, CollectionTour collectionTour)
    {
        await Require(Rights.ToursMaintain);
        ValidateTourName(collectionTour);
        var entity = collectionTour.ToEntity();
        entity.CreatedBy = user;
        entity.CreatedAt = DateTime.UtcNow;
        entity.UpdatedBy = string.Empty;
        entity.UpdatedAt = DateTime.UtcNow;

        try
        {
            _context.CollectionTours.Add(entity);
            await _context.SaveChangesAsync();
        }
        catch
        {
            _context.Entry(entity).State = EntityState.Detached;
            throw;
        }

        return CollectionTour.FromEntity(entity);
    }

    public async Task<CollectionTour> UpdateCollectionTour(string user, string id, CollectionTour collectionTour)
    {
        await Require(Rights.ToursMaintain);
        ValidateTourName(collectionTour);
        var item = await _context.CollectionTours.FirstOrDefaultAsync(tour => tour.Id == id)
            ?? throw new DbUpdateConcurrencyException("Diese Tour ist nicht mehr verfügbar.");

        item.Name = collectionTour.Name!;
        item.Vehicle = collectionTour.Vehicle;
        item.Driver = collectionTour.Driver;
        item.TeamLeader = collectionTour.TeamLeader;
        item.Staff = collectionTour.Staff;
        item.UpdatedBy = user;
        item.UpdatedAt = DateTime.UtcNow;
        try
        {
            await _context.SaveChangesAsync();
        }
        catch
        {
            _context.Entry(item).State = EntityState.Detached;
            throw;
        }

        return CollectionTour.FromEntity(item);
    }

    private static void ValidateTourName(CollectionTour tour)
    {
        if (string.IsNullOrWhiteSpace(tour.Name))
            throw new ArgumentException("Geben Sie einen Namen ein.", nameof(tour));
        tour.Name = tour.Name.Trim();
    }

    public async Task<List<string>> GetCollectionTourStreetNames(string tourId)
    {
        await Require(Rights.ToursMaintain);
        return await StreetNamesOf(tourId);
    }

    private Task<List<string>> StreetNamesOf(string tourId) =>
        _context.Streets.Where(street => street.CollectionTourId == tourId)
            .OrderBy(street => street.Name).ThenBy(street => street.Id)
            .Select(street => street.Name).ToListAsync();

    public async Task<CollectionTour> DeleteCollectionTour(string id)
    {
        await Require(Rights.ToursMaintain);
        var stored = await _context.CollectionTours.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id)
            ?? throw new DbUpdateConcurrencyException("Diese Tour ist nicht mehr verfügbar.");
        var tour = CollectionTour.FromEntity(stored);
        var streets = await StreetNamesOf(id);
        if (streets.Count > 0) throw new CollectionTourHasStreetsException(streets);

        try
        {
            // Der Fremdschlüssel schützt auch gegen neue Zuordnungen nach der Abfrage.
            // Die direkte Anweisung löst keine Änderungen an verfolgten Straßen aus.
            var deleted = await _context.CollectionTours.Where(item => item.Id == id).ExecuteDeleteAsync();
            if (deleted == 0) throw new DbUpdateConcurrencyException("Diese Tour ist nicht mehr verfügbar.");
        }
        catch (System.Data.Common.DbException)
        {
            streets = await StreetNamesOf(id);
            if (streets.Count > 0) throw new CollectionTourHasStreetsException(streets);
            throw;
        }

        return tour;
    }

    public async Task<IQueryable<DistributionTourEntity>> GetDistributionTourEntities()
    {
        await Require(Rights.FlyersRead);
        return _context.DistributionTours.AsQueryable();
    }

    /// <summary>Die Zetteltouren mit „Zettelverteilung lesen und ausgeben“; als Auswahl für Straßen nur Id und Name.</summary>
    public async Task<IQueryable<DistributionTour>> GetDistributionTours(Query? query = null)
    {
        var current = await Require(Rights.FlyersRead, Rights.StreetsMaintain);
        if (!current.Has(Rights.FlyersRead))
        {
            var choices = await _context.DistributionTours.AsNoTracking().OrderBy(tour => tour.Name).ThenBy(tour => tour.Id)
                .Select(tour => new { tour.Id, tour.Name }).ToListAsync();
            return choices.Select(tour => new DistributionTour { Id = tour.Id, Name = tour.Name }).AsQueryable();
        }

        var items = _context.DistributionTours.AsQueryable();

        if (query is not null)
        {
            if (!string.IsNullOrEmpty(query.Expand))
            {
                var propertiesToExpand = query.Expand.Split(',');
                foreach (var p in propertiesToExpand)
                {
                    items = items.Include(p.Trim());
                }
            }

            ApplyQuery(ref items, query);
        }

        return await Task.FromResult(items.Select(DistributionTour.FromEntity).AsQueryable());
    }

    /// <summary>Alle Zetteltouren nach Namen, bei gleichem Namen nach ID, mit der Zahl ihrer Straßen und Zettel.</summary>
    public async Task<List<DistributionTourSummary>> GetDistributionTourSummaries(CancellationToken cancellationToken = default)
    {
        await Require(Rights.FlyersRead);
        var tours = await _context.DistributionTours.AsNoTracking().OrderBy(tour => tour.Name).ThenBy(tour => tour.Id)
            .Select(tour => new
            {
                Tour = tour,
                StreetCount = tour.Streets.Count,
                FormCount = tour.Streets.Sum(street => (long)street.DistributionTourFormCount)
            })
            .ToListAsync(cancellationToken);

        return tours.Select(item => new DistributionTourSummary(DistributionTour.FromEntity(item.Tour), item.StreetCount, item.FormCount)).ToList();
    }

    /// <summary>
    /// Die Straßen einer Zetteltour nach Namen, bei gleichem Namen nach ID, nur mit den Feldern der Zettelverteilung.
    /// Tourdetail, PDF-Vorschau und Ausdruck lesen dieselbe Auswahl; die Straßendateien lesen ihre Zeilen mit dem Straßenrecht über <see cref="GetStreets"/>.
    /// </summary>
    private async Task<List<Street>> GetDistributionTourStreets(string distributionTourId, CancellationToken cancellationToken)
    {
        return await FlyerStreets(_context.Streets.AsNoTracking()
            .Where(street => street.DistributionTourId == distributionTourId)
            .OrderBy(street => street.Name).ThenBy(street => street.Id))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Die Felder einer Straße, die „Zettelverteilung lesen und ausgeben“ zeigt: Name, Postleitzahl, Ort, Ortsteil,
    /// Hausnummern, Zetteltour und Zettelzahl. Sammeltour samt Besetzung, Position und Bearbeiter fehlen.
    /// </summary>
    private static IQueryable<Street> FlyerStreets(IQueryable<StreetEntity> streets) => streets.Select(street => new Street
    {
        Id = street.Id,
        ZipCode = street.ZipCode,
        City = street.City,
        District = street.District,
        Name = street.Name,
        LowestHouseNumber = street.LowestHouseNumber,
        HighestHouseNumber = street.HighestHouseNumber,
        DistributionTourId = street.DistributionTourId,
        DistributionTourFormCount = street.DistributionTourFormCount
    });

    public async Task<DistributionTourDetail?> GetDistributionTourDetail(string id, CancellationToken cancellationToken = default)
    {
        var tour = await GetDistributionTourById(id, cancellationToken);
        return tour is null ? null : new(tour, await GetDistributionTourStreets(id, cancellationToken));
    }

    public async Task<DistributionTourExport?> GetDistributionTourExport(string distributionTourId, CancellationToken cancellationToken = default)
    {
        var detail = await GetDistributionTourDetail(distributionTourId, cancellationToken);
        return detail is null ? null : DistributionTourExport.Create(detail.Tour, detail.Streets.ToList());
    }

    /// <summary>Alle druckbaren Zetteltouren mit ihren Straßen in einer Abfrage, jeweils nach Namen und ID.</summary>
    public async Task<List<DistributionTourExport>> GetDistributionTourExports(CancellationToken cancellationToken = default)
    {
        await Require(Rights.FlyersRead);
        var streets = FlyerStreets(_context.Streets.AsNoTracking());
        return await _context.DistributionTours.AsNoTracking().AsSingleQuery()
            .Where(tour => tour.Streets.Any())
            .OrderBy(tour => tour.Name).ThenBy(tour => tour.Id)
            .Select(tour => new DistributionTourExport
            {
                Id = tour.Id,
                Name = tour.Name,
                Staff = tour.Staff,
                Streets = streets.Where(street => street.DistributionTourId == tour.Id)
                    .OrderBy(street => street.Name).ThenBy(street => street.Id).ToList()
            })
            .ToListAsync(cancellationToken);
    }

    /// <summary>Tourübersicht für den Sammeldruck, mit der Anzahl nicht zugeordneter Straßen nur mit Straßenrecht.</summary>
    public async Task<DistributionTourPrintPreview> GetDistributionTourPrintPreview(CancellationToken cancellationToken = default)
    {
        var current = await Require(Rights.FlyersRead);
        var rows = await _context.DistributionTours.AsNoTracking()
            .OrderBy(tour => tour.Name).ThenBy(tour => tour.Id)
            .Select(tour => new DistributionTourPrintRow(tour.Name, tour.Streets.Count,
                tour.Streets.Sum(street => (long)street.DistributionTourFormCount)))
            .ToListAsync(cancellationToken);
        int? unassigned = current.Has(Rights.StreetsRead)
            ? await _context.Streets.CountAsync(street => street.DistributionTourId == null, cancellationToken)
            : null;
        return new(rows.Where(row => row.StreetCount > 0).ToList(), rows.Count(row => row.StreetCount == 0), unassigned);
    }

    public async Task<DistributionTour?> GetDistributionTourById(string id, CancellationToken cancellationToken = default)
    {
        await Require(Rights.FlyersRead);
        var tour = await _context.DistributionTours.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        return tour is null ? null : DistributionTour.FromEntity(tour);
    }

    public async Task<DistributionTour> CreateDistributionTour(string user, DistributionTour distributionTour, CancellationToken cancellationToken = default)
    {
        await Require(Rights.FlyersMaintain);
        ValidateTourName(distributionTour);
        var entity = distributionTour.ToEntity();
        entity.CreatedBy = user;
        entity.CreatedAt = DateTime.UtcNow;
        entity.UpdatedBy = string.Empty;
        entity.UpdatedAt = DateTime.UtcNow;

        try
        {
            _context.DistributionTours.Add(entity);
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            _context.Entry(entity).State = EntityState.Detached;
            throw;
        }

        return DistributionTour.FromEntity(entity);
    }

    public async Task<DistributionTour> UpdateDistributionTour(string user, string id, DistributionTour distributionTour, CancellationToken cancellationToken = default)
    {
        await Require(Rights.FlyersMaintain);
        ValidateTourName(distributionTour);
        var item = await _context.DistributionTours.FirstOrDefaultAsync(tour => tour.Id == id, cancellationToken)
            ?? throw new DbUpdateConcurrencyException("Diese Tour ist nicht mehr verfügbar.");

        item.Name = distributionTour.Name!;
        item.Staff = distributionTour.Staff;
        item.UpdatedBy = user;
        item.UpdatedAt = DateTime.UtcNow;
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            _context.Entry(item).State = EntityState.Detached;
            throw;
        }

        return DistributionTour.FromEntity(item);
    }

    private static void ValidateTourName(DistributionTour tour)
    {
        if (string.IsNullOrWhiteSpace(tour.Name))
            throw new ArgumentException("Bitte Tournamen angeben.", nameof(tour));
        tour.Name = tour.Name.Trim();
        tour.Staff = (tour.Staff ?? string.Empty).Trim();
    }

    public async Task<List<string>> GetDistributionTourStreetNames(string tourId, CancellationToken cancellationToken = default)
    {
        await Require(Rights.FlyersRead);
        return await _context.Streets.Where(street => street.DistributionTourId == tourId)
            .OrderBy(street => street.Name).ThenBy(street => street.Id)
            .Select(street => street.Name).ToListAsync(cancellationToken);
    }

    /// <summary>Löscht eine Zetteltour ohne Straßen. Eine Tour mit Straßen bleibt samt ihren Straßen bestehen.</summary>
    public async Task<DistributionTour> DeleteDistributionTour(string id, CancellationToken cancellationToken = default)
    {
        await Require(Rights.FlyersMaintain);
        var tour = await GetDistributionTourById(id, cancellationToken)
            ?? throw new DbUpdateConcurrencyException("Diese Tour ist nicht mehr verfügbar.");
        var streets = await GetDistributionTourStreetNames(id, cancellationToken);
        if (streets.Count > 0) throw new DistributionTourHasStreetsException(streets);

        try
        {
            // Wie bei der Sammeltour: Der Fremdschlüssel schützt auch gegen eine Zuordnung nach der Abfrage,
            // und die direkte Anweisung ändert keine verfolgte Straße.
            var deleted = await _context.DistributionTours.Where(item => item.Id == id).ExecuteDeleteAsync(cancellationToken);
            if (deleted == 0) throw new DbUpdateConcurrencyException("Diese Tour ist nicht mehr verfügbar.");
        }
        catch (System.Data.Common.DbException)
        {
            streets = await GetDistributionTourStreetNames(id, cancellationToken);
            if (streets.Count > 0) throw new DistributionTourHasStreetsException(streets);
            throw;
        }

        return tour;
    }

    public async Task<IQueryable<RegistrationPointEntity>> GetRegistrationPointEntities()
    {
        await Require(Rights.PointsRead);
        return _context.RegistrationPoints.AsQueryable();
    }

    /// <summary>Die Annahmestellen mit „Annahmestellen lesen und ausgeben“; als Auswahl für Abholungen nur Id und Name.</summary>
    public async Task<IQueryable<RegistrationPoint>> GetRegistrationPoints(Query? query = null)
    {
        var current = await Require(Rights.PointsRead, Rights.PickupsCreate, Rights.PickupsRead);
        if (!current.Has(Rights.PointsRead))
        {
            var choices = await _context.RegistrationPoints.AsNoTracking().OrderBy(point => point.Name).ThenBy(point => point.Id)
                .Select(point => new { point.Id, point.Name }).ToListAsync();
            return choices.Select(point => new RegistrationPoint { Id = point.Id, Name = point.Name }).AsQueryable();
        }

        var items = _context.RegistrationPoints.AsQueryable();

        if (query is not null)
        {
            if (!string.IsNullOrEmpty(query.Expand))
            {
                var propertiesToExpand = query.Expand.Split(',');
                foreach (var p in propertiesToExpand)
                {
                    items = items.Include(p.Trim());
                }
            }

            ApplyQuery(ref items, query);
        }

        return await Task.FromResult(items.Select(RegistrationPoint.FromEntity).AsQueryable());
    }


    public async Task<RegistrationPoint?> GetRegistrationPointById(string id)
    {
        await Require(Rights.PointsMaintain);
        var items = _context.RegistrationPoints
            .Where(i => i.Id == id)
            .AsNoTracking();

        var itemToReturn = items.FirstOrDefault();
        if (itemToReturn is null) return null;

        return await Task.FromResult(RegistrationPoint.FromEntity(itemToReturn));
    }

    public async Task<RegistrationPoint> CreateRegistrationPoint(string user, RegistrationPoint registrationPoint)
    {
        await Require(Rights.PointsMaintain);
        var entity = registrationPoint.ToEntity();
        entity.CreatedBy = user;
        entity.CreatedAt = DateTime.UtcNow;
        entity.UpdatedBy = string.Empty;
        entity.UpdatedAt = DateTime.UtcNow;

        try
        {
            _context.RegistrationPoints.Add(entity);
            _context.SaveChanges();
        }
        catch
        {
            _context.Entry(entity).State = EntityState.Detached;
            throw;
        }

        return RegistrationPoint.FromEntity(entity);
    }

    public async Task<RegistrationPoint> UpdateRegistrationPoint(string user, string id, RegistrationPoint registrationPoint)
    {
        await Require(Rights.PointsMaintain);
        var itemToUpdate = _context.RegistrationPoints
            .Where(i => i.Id == id)
            .FirstOrDefault();
        if (itemToUpdate is null)
        {
            throw new Exception("Item no longer available");
        }

        var entryToUpdate = _context.Entry(itemToUpdate);
        entryToUpdate.Entity.Name = registrationPoint.Name!;
        entryToUpdate.Entity.Address = registrationPoint.Address!;
        entryToUpdate.Entity.UpdatedBy = user;
        entryToUpdate.Entity.UpdatedAt = DateTime.UtcNow;
        entryToUpdate.State = EntityState.Modified;
        _context.SaveChanges();

        return RegistrationPoint.FromEntity(entryToUpdate.Entity);
    }

    /// <summary>
    /// Löscht eine Annahmestelle samt ihren Abholungen. Hängen Abholungen daran, braucht es zusätzlich „Abholungen
    /// löschen“. Mit <paramref name="checkOnly"/> prüft die Methode nur und löscht nichts; die Rückfrage nutzt das.
    /// </summary>
    public async Task<RegistrationPoint> DeleteRegistrationPoint(string id, bool checkOnly = false)
    {
        var current = await Require(Rights.PointsMaintain);
        await using var transaction = checkOnly ? null : await BeginGuardedDelete(LockRegistrationPoint, id);
        var itemToDelete = await _context.RegistrationPoints.FirstOrDefaultAsync(i => i.Id == id);
        if (itemToDelete is null)
        {
            throw new Exception("Item no longer available");
        }

        RequireDeleteWithPickups(current, "Diese Annahmestelle", await _context.Registrations.CountAsync(item => item.RegistrationPointId == id));
        if (checkOnly) return RegistrationPoint.FromEntity(itemToDelete);

        // Eine andere Sitzung kann erfasste Abholungen schon verschoben haben.
        // Nur die Datenbank kennt die aktuell noch zugehörigen Abholungen.
        var deleted = await _context.RegistrationPoints.Where(item => item.Id == id).ExecuteDeleteAsync();
        if (deleted != 1) throw new DbUpdateConcurrencyException("Diese Annahmestelle ist nicht mehr verfügbar.");
        await transaction!.CommitAsync();

        return RegistrationPoint.FromEntity(itemToDelete);
    }

    public async Task<IQueryable<StreetEntity>> GetStreetEntities()
    {
        await Require(Rights.StreetsRead);
        return _context.Streets.AsNoTracking();
    }

    /// <summary>
    /// Die Straßen mit „Straßen lesen und ausgeben“. Als Auswahl beim Erfassen und Korrigieren nur Name, Ort,
    /// Hausnummernbereich und Tour; mit „Zettelverteilung lesen und ausgeben“ allein nur Straßen einer Zetteltour.
    /// Eine gefilterte Abfrage mit dem Zettelrecht, wie sie das Zetteltourdetail stellt, ist nie die Auswahl des Formulars:
    /// Sie bekommt die Straßen der Zetteltour mit Zettelzahl, auch wenn das Konto außerdem Abholungen erfasst.
    /// </summary>
    public async Task<IQueryable<Street>> GetStreets(Query? query = null)
    {
        var current = await Require(Rights.StreetsRead, Rights.PickupsCreate, Rights.PickupsEdit, Rights.FlyersRead);
        var flyerView = current.Has(Rights.FlyersRead) && !string.IsNullOrEmpty(query?.Filter);
        if (!current.Has(Rights.StreetsRead) && !flyerView && (current.Has(Rights.PickupsCreate) || current.Has(Rights.PickupsEdit)))
        {
            var choices = await _context.Streets.AsNoTracking().OrderBy(street => street.Name).ThenBy(street => street.Id)
                .Select(street => new
                {
                    street.Id,
                    street.Name,
                    street.City,
                    street.ZipCode,
                    street.District,
                    street.LowestHouseNumber,
                    street.HighestHouseNumber,
                    street.CollectionTourId,
                    TourName = street.CollectionTour == null ? null : street.CollectionTour.Name
                }).ToListAsync();
            return choices.Select(street => Street.FromEntity(new StreetEntity
            {
                Id = street.Id,
                Name = street.Name,
                City = street.City,
                ZipCode = street.ZipCode,
                District = street.District,
                LowestHouseNumber = street.LowestHouseNumber,
                HighestHouseNumber = street.HighestHouseNumber,
                CollectionTourId = street.CollectionTourId,
                CollectionTour = street.CollectionTourId is null ? null : new CollectionTourEntity { Id = street.CollectionTourId, Name = street.TourName ?? string.Empty }
            })).AsQueryable();
        }

        if (!current.Has(Rights.StreetsRead))
        {
            // Mit „Zettelverteilung lesen und ausgeben“ ohne Straßenrecht: nur Straßen mit Zetteltour und nur deren Felder
            // für die Zettelverteilung, ohne verknüpfte Sammeltour; geladene Beziehungen entfallen.
            var flyerItems = _context.Streets.AsNoTracking().Where(street => street.DistributionTourId != null);
            if (query is not null) ApplyQuery(ref flyerItems, query);
            return FlyerStreets(flyerItems);
        }

        var items = _context.Streets.AsQueryable();

        if (query is not null)
        {
            if (!string.IsNullOrEmpty(query.Expand))
            {
                var propertiesToExpand = query.Expand.Split(',');
                foreach (var p in propertiesToExpand)
                {
                    items = items.Include(p.Trim());
                }
            }

            ApplyQuery(ref items, query);
        }

        return await Task.FromResult(items.Select(Street.FromEntity).AsQueryable());
    }

    public async Task<Street?> GetStreetById(string id)
    {
        await Require(Rights.StreetsMaintain);
        var items = _context.Streets
            .Include(i => i.DistributionTour)
            .Include(i => i.CollectionTour)
            .Include(i => i.Registrations)
            .Where(i => i.Id == id)
            .AsNoTracking();

        var itemToReturn = items.FirstOrDefault();
        if (itemToReturn is null) return null;

        return await Task.FromResult(Street.FromEntity(itemToReturn));
    }

    public async Task<Street> CreateStreet(string user, Street street)
    {
        await Require(Rights.StreetsMaintain);
        var entity = street.ToEntity();
        entity.CreatedBy = user;
        entity.CreatedAt = DateTime.UtcNow;
        entity.UpdatedBy = string.Empty;
        entity.UpdatedAt = DateTime.UtcNow;

        try
        {
            _context.Streets.Add(entity);
            _context.SaveChanges();
        }
        catch
        {
            _context.Entry(entity).State = EntityState.Detached;
            throw;
        }

        return Street.FromEntity(entity);
    }

    public async Task<Street> UpdateStreet(string user, string id, Street street)
    {
        await Require(Rights.StreetsMaintain);
        var itemToUpdate = _context.Streets.FirstOrDefault(i => i.Id == id);
        if (itemToUpdate is null)
        {
            throw new Exception("Item no longer available");
        }

        var entryToUpdate = _context.Entry(itemToUpdate);
        entryToUpdate.Entity.ZipCode = street.ZipCode!;
        entryToUpdate.Entity.City = street.City!;
        entryToUpdate.Entity.District = street.District!;
        entryToUpdate.Entity.Name = street.Name!;
        entryToUpdate.Entity.LowestHouseNumber = street.LowestHouseNumber;
        entryToUpdate.Entity.HighestHouseNumber = street.HighestHouseNumber;
        entryToUpdate.Entity.DistributionTourId = street.DistributionTourId;
        entryToUpdate.Entity.DistributionTourFormCount = street.DistributionTourFormCount;
        entryToUpdate.Entity.CollectionTourId = street.CollectionTourId;
        entryToUpdate.Entity.CollectionTourOrderNumber = street.CollectionTourOrderNumber;
        entryToUpdate.Entity.UpdatedBy = user;
        entryToUpdate.Entity.UpdatedAt = DateTime.UtcNow;
        entryToUpdate.State = EntityState.Modified;
        _context.SaveChanges();

        return Street.FromEntity(entryToUpdate.Entity);
    }

    /// <summary>
    /// Löscht eine Straße samt ihren Abholungen. Hängen Abholungen daran, braucht es zusätzlich „Abholungen löschen“.
    /// Mit <paramref name="checkOnly"/> prüft die Methode nur und löscht nichts; die Rückfrage nutzt das.
    /// </summary>
    public async Task<Street> DeleteStreet(string id, bool checkOnly = false)
    {
        var current = await Require(Rights.StreetsMaintain);
        await using var transaction = checkOnly ? null : await BeginGuardedDelete(LockStreet, id);
        var itemToDelete = await _context.Streets.FirstOrDefaultAsync(i => i.Id == id);
        if (itemToDelete is null)
        {
            throw new Exception("Item no longer available");
        }

        RequireDeleteWithPickups(current, "Diese Straße", await _context.Registrations.CountAsync(item => item.StreetId == id));
        if (checkOnly) return Street.FromEntity(itemToDelete);

        // Eine andere Sitzung kann erfasste Abholungen schon verschoben haben.
        // Nur die Datenbank kennt die aktuell noch zugehörigen Abholungen.
        var deleted = await _context.Streets.Where(item => item.Id == id).ExecuteDeleteAsync();
        if (deleted != 1) throw new DbUpdateConcurrencyException("Diese Straße ist nicht mehr verfügbar.");
        await transaction!.CommitAsync();

        return Street.FromEntity(itemToDelete);
    }
}
