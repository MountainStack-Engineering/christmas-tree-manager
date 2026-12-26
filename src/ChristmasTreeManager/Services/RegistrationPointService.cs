using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using Microsoft.EntityFrameworkCore;
using Radzen;

namespace ChristmasTreeManager.Services;

internal sealed class RegistrationPointService(ApplicationDbContext context, AccessService access, RunUpdates? updates) : DataService(context, access)
{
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

        updates?.Publish();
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

        updates?.Publish();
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

        if (await _context.RegistrationParts.AnyAsync(p => p.RegistrationPointId == id && p.Registration.RegistrationPointId != id))
            throw new SeasonException("Diese Annahmestelle enthält Buchungen einer zusammengeführten Anmeldung und kann nicht gelöscht werden.");
        RequireDeleteWithPickups(current, "Diese Annahmestelle", await _context.Registrations.CountAsync(item => item.RegistrationPointId == id));
        if (checkOnly) return RegistrationPoint.FromEntity(itemToDelete);

        // Eine andere Sitzung kann erfasste Abholungen schon verschoben haben.
        // Nur die Datenbank kennt die aktuell noch zugehörigen Abholungen.
        var deleted = await _context.RegistrationPoints.Where(item => item.Id == id).ExecuteDeleteAsync();
        if (deleted != 1) throw new DbUpdateConcurrencyException("Diese Annahmestelle ist nicht mehr verfügbar.");
        await transaction!.CommitAsync();
        updates?.Publish();

        return RegistrationPoint.FromEntity(itemToDelete);
    }
}
