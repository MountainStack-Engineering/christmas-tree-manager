using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Models;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace ChristmasTreeManager.Services;

public partial class ApplicationDbService
{
    private static string CoverKey(string? id) => id == null ? "default" : "tour:" + id;

    private TourCover DefaultCover() => TourCover.Default() with
    {
        Phone = configuration?["Aktion:Kummernummer"] ?? "",
        Contact = configuration?["Aktion:Kontakt"] ?? ""
    };

    private static SavedCover ReadCover(TourCoverEntity row) =>
        new(JsonSerializer.Deserialize<TourCover>(row.Content)!, row.Revision, true);

    internal async Task<SavedCover> LoadCover(string? id)
    {
        if (id == null) await Require(Rights.ToursMaintain);
        else await RequireTour(Rights.ToursPrint, id);

        var key = CoverKey(id);
        var fallback = CoverKey(null);
        var rows = await _context.TourCovers.AsNoTracking()
            .Where(x => x.Id == key || x.Id == fallback).ToListAsync();
        if (rows.FirstOrDefault(x => x.Id == key) is { } own) return ReadCover(own);
        var template = rows.Count == 0 ? DefaultCover() : ReadCover(rows[0]).Text;
        return new(template, Guid.Empty, false);
    }

    // null setzt die Tour auf die gemeinsame Vorlage bzw. die Vorlage auf die Grundwerte zurück.
    internal async Task SaveCover(string? id, Guid revision, TourCover? text)
    {
        await Require(Rights.ToursMaintain);
        if (text is not null && (!text.IsValid() || id == null && text.Number.Length != 0))
            throw new ArgumentException("Bitte prüfe die Textlängen. Hinweise und Sicherheit dürfen jeweils bis zu sieben Zeilen enthalten.");

        var key = CoverKey(id);
        var row = await _context.TourCovers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key);
        if ((row?.Revision ?? Guid.Empty) != revision) throw new DbUpdateConcurrencyException();
        if (row == null && text == null) return;
        var entity = row ?? new TourCoverEntity
        {
            Id = key, CollectionTourId = id,
            Content = ""
        };
        try
        {
            if (text == null) _context.TourCovers.Remove(entity);
            else
            {
                if (row == null) _context.Add(entity);
                else _context.Attach(entity);
                entity.Revision = Guid.NewGuid();
                entity.Content = JsonSerializer.Serialize(text);
            }
            await _context.SaveChangesAsync();
        }
        finally { _context.Entry(entity).State = EntityState.Detached; }
    }
}
