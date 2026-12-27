namespace ChristmasTreeManager.Data.Application;

public sealed class TaskAttachment
{
    public Guid Id { get; set; }
    public Guid TaskId { get; set; }
    public required string Name { get; set; }
    public int Size { get; set; }
    public required byte[] Content { get; set; }
}
