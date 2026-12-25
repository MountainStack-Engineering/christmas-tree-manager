namespace ChristmasTreeManager.Models;

public sealed record TourCover
{
    public string Number { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Contact { get; set; } = "";
    public string Start { get; set; } = "";
    public string Lunch { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Safety { get; set; } = "";

    public static TourCover Default() => new()
    {
        Start = "08:00 Uhr · Abfahrt am Haus",
        Lunch = "13:00 Uhr · Mittagessen am Haus",
        Notes = "Am Haus gibt es eine Versorgungsstation für zwischendurch.\nMeldet fertige Touren bitte am Haus, damit ihr andere Teams unterstützen könnt. Dann können wir den Tag gemeinsam im Stüberl ausklingen lassen.",
        Safety = "Der Konsum von Alkohol und Betäubungsmitteln ist untersagt.\nBeachtet die StVO.\nKeine Personen auf der Ladefläche mitnehmen.\nFahrweise an die Witterung anpassen.\nLadung sichern."
    };

    public bool IsValid() =>
        Number.Length <= 12 && Phone.Length <= 38 && Contact.Length <= 140 &&
        Start.Length <= 65 && Lunch.Length <= 65 &&
        Notes.Length <= 420 && Safety.Length <= 360 &&
        Notes.Count(c => c == '\n') < 7 && Safety.Count(c => c == '\n') < 7;
}

internal sealed record SavedCover(TourCover Text, Guid Revision, bool Custom);
