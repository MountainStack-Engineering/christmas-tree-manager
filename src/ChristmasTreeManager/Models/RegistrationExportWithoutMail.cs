namespace ChristmasTreeManager.Models;

/// <summary>Eine Zeile von CSV und Excel einer Tour beim Umfang „Zugeordnete Touren“: wie <see cref="RegistrationExport"/>, ohne Mail.</summary>
public sealed class RegistrationExportWithoutMail
{
    public string Id { get; init; } = string.Empty;

    public string Address { get; init; } = string.Empty;

    internal bool PayPalName { get; set; }
    public string Customer { get; init; } = string.Empty;

    public uint TreeCount { get; init; }

    public string Comment { get; init; } = string.Empty;

    public string Phone { get; init; } = string.Empty;

    public static RegistrationExportWithoutMail From(RegistrationExport row) => new()
    {
        Id = row.Id,
        Address = row.Address,
        Customer = row.Customer,
        PayPalName = row.PayPalName,
        TreeCount = row.TreeCount,
        Comment = row.Comment,
        Phone = row.Phone
    };
}
