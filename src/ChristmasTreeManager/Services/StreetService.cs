using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using Microsoft.EntityFrameworkCore;
using Radzen;

namespace ChristmasTreeManager.Services;

internal sealed class StreetService(ApplicationDbContext context, AccessService access, RunUpdates? updates) : DataService(context, access)
{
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
            return DistributionTourService.FlyerStreets(flyerItems);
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

        updates?.Publish();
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

        updates?.Publish();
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
        updates?.Publish();

        return Street.FromEntity(itemToDelete);
    }
}
