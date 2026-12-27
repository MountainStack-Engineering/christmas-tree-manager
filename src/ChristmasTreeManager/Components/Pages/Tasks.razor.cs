using ChristmasTreeManager.Services;
using Microsoft.AspNetCore.Components.Forms;

namespace ChristmasTreeManager.Components.Pages;

public partial class Tasks
{
    private TaskFiles files = new();
    private string? fileError;
    private bool uploading;
    private int picker;

    private void ToggleFile(Guid id)
    {
        if (!files.Removed.Add(id)) files.Removed.Remove(id);
    }

    private async Task PickFiles(InputFileChangeEventArgs args)
    {
        if (busy || draft == null || list == null) return;
        var target = files;
        busy = uploading = true;
        fileError = null;
        try
        {
            var kept = list.Files[draft.Id].Where(f => !target.Removed.Contains(f.Id)).ToList();
            if (args.FileCount + kept.Count + target.Added.Count > TaskFiles.MaxCount)
                throw new SeasonException("Pro Aufgabe sind bis zu 10 Dateien möglich.");
            var selection = args.GetMultipleFiles(TaskFiles.MaxCount);
            foreach (var file in selection) TaskFiles.CheckName(file.Name, file.Size);
            if (kept.Sum(f => f.Size) + target.Added.Sum(f => f.Content.Length) + selection.Sum(f => f.Size) > TaskFiles.MaxTask)
                throw new SeasonException("Die Anhänge dieser Aufgabe dürfen zusammen höchstens 20 MB groß sein.");

            var batch = new List<NewTaskFile>();
            foreach (var file in selection)
            {
                var attachment = new NewTaskFile(file.Name, new byte[checked((int)file.Size)]);
                await using var stream = file.OpenReadStream(TaskFiles.MaxFile);
                await stream.ReadExactlyAsync(attachment.Content);
                TaskFiles.Validate(attachment);
                batch.Add(attachment);
            }
            target.Added.AddRange(batch);
        }
        catch (SeasonException ex) { fileError = ex.Message; }
        catch (Exception) { fileError = "Die Auswahl konnte nicht geladen werden. Bitte erneut auswählen."; }
        finally
        {
            picker++;
            busy = uploading = false;
        }
    }
}
