namespace ChristmasTreeManager.Services;

/// <summary>
/// Welche Seite welches Recht braucht, nach der Zuordnungstabelle im Entwurf. Der Rahmen prüft vor jeder Seite;
/// Seiten ohne Eintrag (Start, Mehr, Profil, Anmeldung, Registrieren) braucht nur die Anmeldung.
/// </summary>
public static class PageRights
{
    /// <summary>Recht und gegebenenfalls Sammeltour einer Adresse; <c>null</c> für Seiten ohne Fachrecht.</summary>
    public static (string Right, string? TourId)? For(string relativePath)
    {
        var segments = relativePath.Split('?', '#')[0].Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
        if (segments.Length == 0) return null;
        var first = segments[0].ToLowerInvariant();
        var second = segments.Length > 1 ? segments[1].ToLowerInvariant() : string.Empty;
        return first switch
        {
            "einsatzleitung" => (Rights.ToursOperate, null),
            "jahresberichte" => (Rights.Money, null),
            "registrations" => (Rights.PickupsRead, null),
            "registration" when second == "add" => (Rights.PickupsCreate, null),
            "registration" => (Rights.PickupsEdit, null),
            "collection-tours" when segments.Length >= 3 => (Rights.ToursRead, segments[1]),
            "collection-tours" or "sammeltag" => (Rights.ToursRead, null),
            "collection-tour" => (Rights.ToursMaintain, null),
            "distribution-tours" => (Rights.FlyersRead, null),
            "distribution-tour" => (Rights.FlyersMaintain, null),
            "streets" => (Rights.StreetsRead, null),
            "street" => (Rights.StreetsMaintain, null),
            "registration-points" => (Rights.PointsRead, null),
            "registration-point" => (Rights.PointsMaintain, null),
            "application-users" or "application-roles" or "application-role" => (Rights.Admin, null),
            "application-user" when second == "register" => null,
            "application-user" => (Rights.Admin, null),
            _ => null
        };
    }

    /// <summary>Die Zugriffsmeldung für eine Seite, oder <c>null</c>, wenn das Konto sie öffnen darf.</summary>
    public static string? DeniedText(Access access, string relativePath)
    {
        if (Uri.UnescapeDataString(relativePath.Split('?', '#')[0].Trim('/')).Equals("einsatzleitung", StringComparison.OrdinalIgnoreCase)
            && !access.MayDispatch)
            return Rights.Denied(Rights.OnlyAllTours);
        if (Uri.UnescapeDataString(relativePath.Split('?', '#')[0].Trim('/')).Equals("sammeltag", StringComparison.OrdinalIgnoreCase)
            && !access.MayViewFleet)
            return Rights.Denied(Rights.OnlyAllTours);
        // Vor dem Einschalten gilt die Gleichbehandlung von heute; die Anmeldung prüft der Router.
        if (!access.Active || For(relativePath) is not { } need) return null;
        if (!access.Has(need.Right)) return access.DeniedText(need.Right);
        if (need.TourId is not null && Rights.Find(need.Right)!.Scoped && !access.CoversTour(need.Right, need.TourId)) return Rights.Denied(Rights.TourNotAssigned);
        return null;
    }
}
