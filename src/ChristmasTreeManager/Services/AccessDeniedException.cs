namespace ChristmasTreeManager.Services;

/// <summary>Eine Fachaktion ohne Recht; die Meldung ist die Zugriffsmeldung für die Oberfläche.</summary>
public sealed class AccessDeniedException(string message) : Exception(message);

/// <summary>Die Ausgaben einer Sammeltour: PDF zum Ausdrucken, CSV und Excel als Datei.</summary>
public enum CollectionTourOutput
{
    Pdf,
    File
}
