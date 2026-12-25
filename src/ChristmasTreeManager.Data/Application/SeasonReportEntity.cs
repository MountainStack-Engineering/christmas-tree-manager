using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ChristmasTreeManager.Data.Application;

// Ein abgeschlossener Jahrgang ist zugleich die Sperre gegen einen erneuten Import.
public sealed class SeasonReportEntity
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Year { get; set; }
    public DateTime ClosedAtUtc { get; set; }
    public required string Summary { get; set; }
}
