using System.IO.Compression;
using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

internal sealed record TaskFileInfo(Guid Id, string Name, int Size)
{
    internal string Url(Guid taskId) => $"export/aufgaben/{taskId:D}/anhang/{Id:D}";
    internal static string FormatSize(long size) => size >= 1024 * 1024
        ? $"{size / 1048576d:0.#} MB" : $"{Math.Max(1, (size + 1023) / 1024)} KB";
}

internal sealed record NewTaskFile(string Name, byte[] Content);

internal sealed class TaskFiles
{
    internal const int MaxCount = 10;
    internal const int MaxFile = 10 * 1024 * 1024;
    internal const int MaxTask = 20 * 1024 * 1024;
    // Keep headroom for the rest of the database in the existing single-file backup.
    private const int MaxStorage = 150 * 1024 * 1024;
    internal const string Accept = ".pdf,.jpg,.jpeg,.png,.webp,.heic,.heif,.docx,.xlsx,.pptx";
    internal List<NewTaskFile> Added { get; } = [];
    internal HashSet<Guid> Removed { get; } = [];

    internal static void CheckName(string name, long size)
    {
        if (name.Length is < 1 or > 180 || name != name.Trim() || name.IndexOfAny(['/', '\\', ':', '"', '<', '>', '|', '?', '*']) >= 0
            || name.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format))
            throw new SeasonException("Bitte einen kürzeren Dateinamen ohne Sonderzeichen verwenden.");
        if (size is < 1 or > MaxFile)
            throw new SeasonException("Eine Datei ist leer oder größer als 10 MB.");
        if (!Accept.Split(',').Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase))
            throw new SeasonException("Bitte PDF, Foto oder Office-Datei ohne Makros auswählen.");
    }

    private static bool Office(byte[] bytes, string part)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
            return archive.GetEntry("[Content_Types].xml") != null && archive.GetEntry(part) != null
                && !archive.Entries.Any(e => e.Name.Equals("vbaProject.bin", StringComparison.OrdinalIgnoreCase));
        }
        catch (InvalidDataException) { return false; }
    }

    internal static void Validate(NewTaskFile file)
    {
        var bytes = file.Content;
        CheckName(file.Name, bytes.Length);
        ReadOnlySpan<byte> data = bytes;
        var valid = Path.GetExtension(file.Name).ToLowerInvariant() switch
        {
            ".pdf" => data.StartsWith("%PDF-"u8),
            ".jpg" or ".jpeg" => data.StartsWith<byte>([0xff, 0xd8, 0xff]),
            ".png" => data.StartsWith<byte>([0x89, 0x50, 0x4e, 0x47, 13, 10, 26, 10]),
            ".webp" => data.StartsWith("RIFF"u8) && data.Length >= 12 && data[8..].StartsWith("WEBP"u8),
            ".heic" or ".heif" => data.Length >= 12 && data[4..].StartsWith("ftyp"u8)
                && System.Text.Encoding.ASCII.GetString(data[8..12]) is "heic" or "heix" or "mif1" or "msf1" or "hevc",
            ".docx" => Office(bytes, "word/document.xml"),
            ".xlsx" => Office(bytes, "xl/workbook.xml"),
            ".pptx" => Office(bytes, "ppt/presentation.xml"),
            _ => false
        };
        if (!valid) throw new SeasonException($"„{file.Name}“ passt nicht zum Dateityp oder enthält Makros.");
    }

    internal async Task Apply(ApplicationDbContext db, Guid taskId)
    {
        if (Added.Count == 0 && Removed.Count == 0) return;
        var existing = db.TaskAttachments.Where(a => a.TaskId == taskId);
        if (Removed.Count > 0 && await existing.Where(a => Removed.Contains(a.Id)).ExecuteDeleteAsync() != Removed.Count)
            throw new SeasonException("Der Anhang wurde inzwischen geändert. Bitte neu laden.");
        if (Added.Count == 0) return;
        var size = Added.Sum(f => (long)f.Content.Length);
        if (Added.Count + await existing.CountAsync() > MaxCount || size + await existing.SumAsync(f => (long)f.Size) > MaxTask)
            throw new SeasonException("Pro Aufgabe sind bis zu 10 Dateien und insgesamt 20 MB möglich.");
        if (size + await db.TaskAttachments.SumAsync(f => (long)f.Size) > MaxStorage)
            throw new SeasonException("Der Speicher für Aufgabenanhänge ist voll. Bitte die Organisation kontaktieren.");
        foreach (var file in Added)
        {
            Validate(file);
            db.TaskAttachments.Add(new TaskAttachment { Id = Guid.NewGuid(), TaskId = taskId, Name = file.Name,
                Size = file.Content.Length, Content = file.Content });
        }
    }
}
