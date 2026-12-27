using System.Net.Mail;

namespace ChristmasTreeManager.Services;

internal static class TaskRecipient
{
    private const string Prefix = "mailto:";
    internal const string Invalid = "Bitte eine einzelne vollständige E-Mail-Adresse oder einen Namen ohne @ eingeben.";

    internal static bool IsDirect(string? id) => id?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static bool Valid(string address) =>
        address.Length <= 254 && !address.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))
        && !address.Any(c => c is ';' or ',' or '<' or '>' or '"')
        && MailAddress.TryCreate(address, out var mail) && mail.Address == address
        && mail.User.Length <= 64 && !mail.User.StartsWith('.') && !mail.User.EndsWith('.')
        && !mail.User.Contains("..") && mail.Host.Contains('.') && !mail.Host.EndsWith('.')
        && Uri.CheckHostName(mail.Host) == UriHostNameType.Dns;

    internal static string? Address(string? id, IReadOnlyDictionary<string, string> people)
    {
        if (id == null) return null;
        if (!IsDirect(id)) return people.GetValueOrDefault(id);
        var address = id[Prefix.Length..];
        return Valid(address) ? address : null;
    }

    internal static string Bind(string address, IReadOnlyDictionary<string, string> people)
    {
        if (!Valid(address)) throw new SeasonException(Invalid);
        var matches = people.Where(p => p.Value.Equals(address, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
        if (matches.Count > 1) throw new SeasonException("Diese E-Mail-Adresse gehört zu mehreren CTM-Konten.");
        return matches.Count == 1 ? matches[0].Key : Prefix + address;
    }
}
