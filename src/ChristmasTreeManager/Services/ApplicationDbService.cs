using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using Microsoft.EntityFrameworkCore;
using Radzen;
using System.Data;
using System.Linq.Dynamic.Core;

namespace ChristmasTreeManager.Services;

public class ApplicationDbService(ApplicationDbContext context)
{
    private readonly ApplicationDbContext _context = context;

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

    public IQueryable<RegistrationEntity> GetRegistrationEntities()
    {
        return _context.Registrations.AsQueryable();
    }

    public async Task<IQueryable<Registration>> GetRegistrations(Query? query = null)
    {
        var items = GetRegistrationEntities();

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
        return (await GetCollectionStreetGroups(collectionTourId)).SelectMany(street => street.Pickups).AsQueryable();
    }

    private async Task<List<CollectionStreetGroup>> GetCollectionStreetGroups(string collectionTourId)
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
                group.Select(RegistrationExport.FromEntity).ToList()))
            .ToList();
    }

    public async Task<Registration?> GetRegistrationById(string id)
    {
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
        var entities = await PickupQuery().ToListAsync(cancellationToken);
        return entities.Select(PickupRow.FromEntity).ToList();
    }

    /// <summary>Eine Abholung mit ihrer Tour, frisch gelesen; <c>null</c>, wenn es die ID nicht gibt.</summary>
    public async Task<PickupRow?> GetPickupRowById(string id, CancellationToken cancellationToken = default)
    {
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
        var entity = registration.ToEntity();
        entity.CreatedBy = user;
        entity.CreatedAt = DateTime.UtcNow;
        entity.UpdatedBy = string.Empty;
        entity.UpdatedAt = DateTime.UtcNow;

        try
        {
            _context.Registrations.Add(entity);
            _context.SaveChanges();
        }
        catch
        {
            _context.Entry(entity).State = EntityState.Detached;
            throw;
        }

        // FromEntity reads the street and registration point; load them in case they were not tracked by this context.
        _context.Entry(entity).Reference(e => e.Street).Load();
        _context.Entry(entity).Reference(e => e.RegistrationPoint).Load();

        return Registration.FromEntity(entity);
    }

    public async Task<Registration> UpdateRegistration(string user, string id, Registration registration)
    {
        var itemToUpdate = _context.Registrations
            .Where(i => i.Id == id)
            .FirstOrDefault();
        if (itemToUpdate is null)
        {
            throw new Exception("Item no longer available");
        }

        var entryToUpdate = _context.Entry(itemToUpdate);
        entryToUpdate.Entity.RegistrationPointId = registration.RegistrationPointId!;
        entryToUpdate.Entity.RegistrationDate = registration.RegistrationDate;
        entryToUpdate.Entity.Customer = registration.Customer!;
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
        entryToUpdate.State = EntityState.Modified;
        _context.SaveChanges();

        return Registration.FromEntity(entryToUpdate.Entity);
    }

    public async Task<Registration> DeleteRegistration(string id)
    {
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

    public IQueryable<CollectionTourEntity> GetCollectionTourEntities()
    {
        return _context.CollectionTours.AsQueryable();
    }

    public async Task<IQueryable<CollectionTour>> GetCollectionTours(Query? query = null)
    {
        var items = GetCollectionTourEntities();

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
        var tours = await _context.CollectionTours.AsNoTracking().OrderBy(tour => tour.Name).ThenBy(tour => tour.Id)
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

    public async Task<CollectionTourDetail?> GetCollectionTourDetail(string id)
    {
        var tour = await GetCollectionTourById(id);
        if (tour is null) return null;

        var streetCount = await _context.Streets.CountAsync(street => street.CollectionTourId == id);
        return new(tour, streetCount, await GetCollectionStreetGroups(id));
    }

    public async Task<CollectionTourExport?> GetCollectionTourExport(string collectionTourId)
    {
        var tour = await GetCollectionTourById(collectionTourId);
        return tour is null ? null : CollectionTourExport.Create(tour, (await GetRegistrationsForCollectionTour(collectionTourId)).ToList());
    }

    public async Task<CollectionTour?> GetCollectionTourById(string id)
    {
        var tour = await _context.CollectionTours.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
        return tour is null ? null : CollectionTour.FromEntity(tour);
    }

    public async Task<CollectionTour> CreateCollectionTour(string user, CollectionTour collectionTour)
    {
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

    public Task<List<string>> GetCollectionTourStreetNames(string tourId) =>
        _context.Streets.Where(street => street.CollectionTourId == tourId)
            .OrderBy(street => street.Name).ThenBy(street => street.Id)
            .Select(street => street.Name).ToListAsync();

    public async Task<CollectionTour> DeleteCollectionTour(string id)
    {
        var tour = await GetCollectionTourById(id)
            ?? throw new DbUpdateConcurrencyException("Diese Tour ist nicht mehr verfügbar.");
        var streets = await GetCollectionTourStreetNames(id);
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
            streets = await GetCollectionTourStreetNames(id);
            if (streets.Count > 0) throw new CollectionTourHasStreetsException(streets);
            throw;
        }

        return tour;
    }

    public IQueryable<DistributionTourEntity> GetDistributionTourEntities()
    {
        return _context.DistributionTours.AsQueryable();
    }

    public async Task<IQueryable<DistributionTour>> GetDistributionTours(Query? query = null)
    {
        var items = GetDistributionTourEntities();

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
    /// Die Straßen einer Zetteltour nach Namen, bei gleichem Namen nach ID, mit geladenen Tourbeziehungen.
    /// Tourdetail, Vorschau und Ausdruck lesen dieselbe Auswahl; die Straßendateien binden sie über Filter und Sortierung.
    /// </summary>
    private async Task<List<Street>> GetDistributionTourStreets(string distributionTourId, CancellationToken cancellationToken)
    {
        var streets = await _context.Streets.AsNoTracking()
            .Where(street => street.DistributionTourId == distributionTourId)
            .Include(street => street.DistributionTour)
            .Include(street => street.CollectionTour)
            .OrderBy(street => street.Name).ThenBy(street => street.Id)
            .ToListAsync(cancellationToken);

        return streets.Select(Street.FromEntity).ToList();
    }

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

    public async Task<DistributionTour?> GetDistributionTourById(string id, CancellationToken cancellationToken = default)
    {
        var tour = await _context.DistributionTours.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        return tour is null ? null : DistributionTour.FromEntity(tour);
    }

    public async Task<DistributionTour> CreateDistributionTour(string user, DistributionTour distributionTour, CancellationToken cancellationToken = default)
    {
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

    public Task<List<string>> GetDistributionTourStreetNames(string tourId, CancellationToken cancellationToken = default) =>
        _context.Streets.Where(street => street.DistributionTourId == tourId)
            .OrderBy(street => street.Name).ThenBy(street => street.Id)
            .Select(street => street.Name).ToListAsync(cancellationToken);

    /// <summary>Löscht eine Zetteltour ohne Straßen. Eine Tour mit Straßen bleibt samt ihren Straßen bestehen.</summary>
    public async Task<DistributionTour> DeleteDistributionTour(string id, CancellationToken cancellationToken = default)
    {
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

    public IQueryable<RegistrationPointEntity> GetRegistrationPointEntities()
    {
        return _context.RegistrationPoints.AsQueryable();
    }

    public async Task<IQueryable<RegistrationPoint>> GetRegistrationPoints(Query? query = null)
    {
        var items = GetRegistrationPointEntities();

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
        var items = _context.RegistrationPoints
            .Where(i => i.Id == id)
            .AsNoTracking();

        var itemToReturn = items.FirstOrDefault();
        if (itemToReturn is null) return null;

        return await Task.FromResult(RegistrationPoint.FromEntity(itemToReturn));
    }

    public async Task<RegistrationPoint> CreateRegistrationPoint(string user, RegistrationPoint registrationPoint)
    {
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

    public async Task<RegistrationPoint> DeleteRegistrationPoint(string id)
    {
        var itemToDelete = _context.RegistrationPoints.FirstOrDefault(i => i.Id == id);
        if (itemToDelete is null)
        {
            throw new Exception("Item no longer available");
        }

        _context.RegistrationPoints.Remove(itemToDelete);
        try
        {
            _context.SaveChanges();
        }
        catch
        {
            _context.Entry(itemToDelete).State = EntityState.Unchanged;
            throw;
        }

        return RegistrationPoint.FromEntity(itemToDelete);
    }

    public IQueryable<StreetEntity> GetStreetEntities()
    {
        return _context.Streets.AsQueryable();
    }

    public async Task<IQueryable<Street>> GetStreets(Query? query = null)
    {
        var items = GetStreetEntities();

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

    public async Task<Street> DeleteStreet(string id)
    {
        var itemToDelete = _context.Streets.FirstOrDefault(i => i.Id == id);
        if (itemToDelete is null)
        {
            throw new Exception("Item no longer available");
        }

        _context.Streets.Remove(itemToDelete);
        try
        {
            _context.SaveChanges();
        }
        catch
        {
            _context.Entry(itemToDelete).State = EntityState.Unchanged;
            throw;
        }

        return Street.FromEntity(itemToDelete);
    }
}