using ChristmasTreeManager.Data.Application;

namespace ChristmasTreeManager.Models;

/// <summary>
/// Eine Abholung für Liste und Statusmeldung: reiner Straßenname und die Sammeltour der Straße.
/// Eigener Zeilentyp, damit <see cref="Registration"/> der unveränderte Vertrag der Exporte bleibt.
/// </summary>
public sealed record PickupRow
{
    internal Guid EditVersion { get; init; }
    internal long CollectionRevision { get; init; }

    public required string Id { get; init; }

    public required string Customer { get; init; }

    public required string StreetName { get; init; }

    public string City { get; init; } = string.Empty;

    public string District { get; init; } = string.Empty;

    public uint Housenumber { get; init; }

    public string HousenumberPostfix { get; init; } = string.Empty;

    public string Phone { get; init; } = string.Empty;

    public string Mail { get; init; } = string.Empty;

    public string Comment { get; init; } = string.Empty;

    public uint TreeCount { get; init; }

    public decimal Donation { get; init; }

    /// <summary>Kalendertag der Anmeldung; wird nicht in eine Zeitzone umgerechnet.</summary>
    public DateTime RegistrationDate { get; init; }

    /// <summary>Zeitstempel der Entität, Schlüssel für die Erfassungsreihenfolge.</summary>
    public DateTime CreatedAt { get; init; }

    public string RegistrationPointId { get; init; } = string.Empty;

    public string RegistrationPointName { get; init; } = string.Empty;

    public string? CollectionTourId { get; init; }

    public string? CollectionTourName { get; init; }

    /// <summary>Straße mit Hausnummer und Zusatz, zum Beispiel „Ahornweg 7b“.</summary>
    public string Address => $"{StreetName} {Housenumber}{HousenumberPostfix}";

    /// <summary>Erwartet eine Entität mit geladener Straße, deren Sammeltour und Annahmestelle.</summary>
    public static PickupRow FromEntity(RegistrationEntity entity) => new()
    {
        Id = entity.Id,
        EditVersion = entity.EditVersion,
        CollectionRevision = entity.CollectionRevision,
        Customer = entity.Customer,
        StreetName = entity.Street.Name,
        City = entity.Street.City,
        District = entity.Street.District,
        Housenumber = entity.Housenumber,
        HousenumberPostfix = entity.HousenumberPostfix,
        Phone = entity.Phone ?? string.Empty,
        Mail = entity.Mail ?? string.Empty,
        Comment = entity.Comment ?? string.Empty,
        TreeCount = entity.TreeCount,
        Donation = entity.Donation,
        RegistrationDate = entity.RegistrationDate,
        CreatedAt = entity.CreatedAt,
        RegistrationPointId = entity.RegistrationPointId,
        RegistrationPointName = entity.RegistrationPoint.Name,
        CollectionTourId = entity.Assignment?.TourId ?? entity.Street.CollectionTour?.Id,
        CollectionTourName = entity.Assignment?.Tour.Name ?? entity.Street.CollectionTour?.Name
    };
}
