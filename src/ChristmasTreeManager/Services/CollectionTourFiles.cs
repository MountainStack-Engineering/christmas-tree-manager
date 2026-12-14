using ChristmasTreeManager.Models;
using System.Text;
using System.Text.RegularExpressions;

namespace ChristmasTreeManager.Services;

/// <summary>
/// Namen und Inhalte der Tourausgaben. Datei und Vorschau lesen hier dieselben Zeilen: bei jedem Aufruf frisch, mit dem
/// Recht der Ausgabe und nur für Touren in ihrem Umfang.
/// </summary>
public static class CollectionTourFiles
{
    public const string ListName = "sammeltouren";

    public static string DetailName(string? name)
    {
        var slug = Slug(name);
        return slug.Length == 0 ? "sammeltour" : $"sammeltour-{slug}";
    }

    /// <summary>
    /// Die Tourliste als Datei mit „Sammellisten als Datei ausgeben“: nur Touren im Umfang dieses Rechts, nach Namen.
    /// <c>$skip</c> und <c>$top</c> gelten erst nach der Begrenzung auf den Umfang.
    /// </summary>
    public static async Task<List<CollectionTour>> ListAsync(ApplicationDbService service, Access current, Radzen.Query? query = null)
    {
        if (!current.Has(Rights.ToursExport)) throw new AccessDeniedException(current.DeniedText(Rights.ToursExport));
        query ??= new Radzen.Query();
        if (string.IsNullOrEmpty(query.OrderBy)) query.OrderBy = "Name, Id";
        var (skip, top) = (query.Skip, query.Top);
        (query.Skip, query.Top) = (null, null);

        IEnumerable<CollectionTour> tours = (await service.GetCollectionTours(query)).ToList();
        if (current.ScopeOf(Rights.ToursExport) != Rights.AllTours) tours = tours.Where(tour => tour.Id is not null && current.Tours.Contains(tour.Id));
        if (skip.HasValue) tours = tours.Skip(skip.Value);
        if (top.HasValue) tours = tours.Take(top.Value);
        return tours.ToList();
    }

    /// <summary>Haben CSV und Excel einer Tour für dieses Konto die E-Mail? Nur beim Umfang „Alle Touren“.</summary>
    public static bool FileWithMail(Access current) => current.ScopeOf(Rights.ToursExport) == Rights.AllTours;

    /// <summary>Die Zeilen von CSV und Excel einer Tour: beim Umfang „Zugeordnete Touren“ ohne die Spalte Mail.</summary>
    public static IQueryable FileRows(CollectionTourExport? tour, bool withMail)
    {
        var pickups = tour?.Registrations ?? [];
        return withMail ? pickups.AsQueryable() : pickups.Select(RegistrationExportWithoutMail.From).ToList().AsQueryable();
    }

    /// <summary>Der Tourname für einen Dateinamen: klein, Umlaute als ae, oe, ue und ß als ss, alles andere als Bindestrich.</summary>
    public static string Slug(string? name)
    {
        var nameForFile = (name ?? string.Empty).Normalize(NormalizationForm.FormC).ToLowerInvariant()
            .Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");
        return Regex.Replace(nameForFile, "[^a-z0-9]+", "-").Trim('-');
    }
}
