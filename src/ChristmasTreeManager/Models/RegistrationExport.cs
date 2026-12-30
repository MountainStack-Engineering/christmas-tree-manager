using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Services;

namespace ChristmasTreeManager.Models;

public class RegistrationExport
{
    public string Id { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    internal bool PayPalName { get; set; }
    public string Customer { get; set; } = string.Empty;

    public uint TreeCount { get; set; } = 1;

    public string Comment { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public string Mail { get; set; } = string.Empty;

    // Internal so the CSV and Excel columns stay unchanged.
    internal string Street { get; private init; } = "";
    internal MapPoint? Location { get; private init; }

    public static RegistrationExport FromEntity(RegistrationEntity entity) => FromEntity(entity, false);

    internal static RegistrationExport FromEntity(RegistrationEntity entity, bool printMap)
    {
        return new RegistrationExport()
        {
            Id = entity.Id,
            Street = entity.Street.Name,
            Location = !printMap ? null : entity.PickupLatitude is double lat && entity.PickupLongitude is double lng
                ? new MapPoint(lat, lng)
                : LocalAddresses.Find(entity.Street.ZipCode, entity.Street.Name, entity.DisplayHousenumber),
            Address = $"{entity.Street.City} | {entity.Street.Name} {entity.Housenumber}{entity.HousenumberPostfix}",
            Customer = entity.Customer,
            TreeCount = entity.TreeCount,
            Comment = entity.Comment,
            Phone = entity.Phone,
            Mail = entity.Mail
        };
    }
}