using System.ComponentModel.DataAnnotations;

namespace ChristmasTreeManager.Data.Application;

public sealed class CampaignTask
{
    public Guid Id { get; set; }
    public int Year { get; set; }
    public int Position { get; set; }
    public string Title { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Owner { get; set; } = "";
    // CTM user ID or an explicit mailto: address. Free-text owners never trigger delivery.
    public string? AssigneeId { get; set; }
    public DateTime DueUtc { get; set; }
    public int? LeadMinutes { get; set; }
    public DateTime? CompletedUtc { get; set; }
    public string? CompletedBy { get; set; }
    [ConcurrencyCheck] public Guid Revision { get; set; }
    public DateTime? NotifyUtc { get; set; }
    public bool AssignmentPending { get; set; }
    public DateTime? RetryUtc { get; set; }
    public int Attempts { get; set; }
    public bool MailFailed { get; set; }
}
