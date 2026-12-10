using ChristmasTreeManager.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using System.Globalization;

namespace ChristmasTreeManager.Services;

/// <summary>
/// Texte der Benutzer- und Rollenverwaltung, die Formulare und Identity-Endpunkte gemeinsam verwenden: Der
/// Endpunkt übersetzt eine Ablehnung des Identity-Speichers in diese Meldungen, das Formular zeigt sie am Feld.
/// </summary>
public static class AccountTexts
{
    public const string EmailRequired = "Bitte E-Mail angeben.";
    public const string EmailInvalid = "Bitte eine gültige E-Mail angeben.";
    public const string EmailTaken = "Diese E-Mail hat schon ein Konto.";
    public const string PasswordRequired = "Bitte Passwort angeben.";
    public const string PasswordMismatch = "Die Passwörter stimmen nicht überein.";

    /// <summary>Die Passwortregel der App (Vorgaben von ASP.NET Core Identity), als Hinweis unter dem Feld.</summary>
    public const string PasswordRule = "Mindestens 6 Zeichen, mit Groß- und Kleinbuchstaben, Ziffer und Sonderzeichen.";
    public const string PasswordTooWeak = "Das Passwort ist zu schwach. " + PasswordRule;
    public const string RoleNameRequired = "Bitte Namen der Rolle angeben.";
    public const string RoleExists = "Diese Rolle gibt es schon.";
    public const string Rejected = "Die Änderung wurde abgelehnt.";
    public const string UserGone = "Dieses Konto gibt es nicht mehr.";
    public const string RoleGone = "Diese Rolle gibt es nicht mehr.";
    public const string Irreversible = "Das lässt sich nicht rückgängig machen.";

    // Namen und E-Mails werden wie in der Abholungsliste ausdrücklich deutsch sortiert, nicht nach der Kultur des Servers.
    private static readonly CompareInfo German = CultureInfo.GetCultureInfo("de-DE").CompareInfo;

    public static Comparer<string?> GermanOrder { get; } = Comparer<string?>.Create((a, b) =>
    {
        var byText = German.Compare(a ?? string.Empty, b ?? string.Empty, CompareOptions.IgnoreCase);
        return byText != 0 ? byText : string.CompareOrdinal(a, b);
    });

    /// <summary>Deutsche Meldung zu einer Ablehnung durch den Identity-Speicher; jeder Grund erscheint einmal.</summary>
    public static string ForRejection(IdentityResult result) =>
        string.Join(" ", result.Errors.Select(error => error.Code switch
        {
            "DuplicateUserName" or "DuplicateEmail" => EmailTaken,
            "InvalidUserName" or "InvalidEmail" => EmailInvalid,
            "DuplicateRoleName" => RoleExists,
            "InvalidRoleName" => RoleNameRequired,
            _ when error.Code.StartsWith("Password", StringComparison.Ordinal) => PasswordTooWeak,
            _ => Rejected
        }).Distinct());

    /// <summary>Die Kennung, unter der ein Konto in Liste, Meldung und Rückfrage steht: seine E-Mail.</summary>
    public static string NameOf(ApplicationUser user) => string.IsNullOrEmpty(user.Email) ? user.UserName ?? string.Empty : user.Email;

    /// <summary>Die Rollen eines Kontos, nach Namen A–Z.</summary>
    public static List<string> RoleNamesOf(ApplicationUser user) =>
        (user.Roles ?? []).Select(role => role.Name ?? string.Empty).Order(GermanOrder).ToList();

    public static StatusMessage UserSaved(ApplicationUser user)
    {
        var roles = RoleNamesOf(user);
        return new(StatusKind.Ok, $"Benutzer gespeichert: {NameOf(user)}{(roles.Count > 0 ? $" ({string.Join(", ", roles)})" : ", ohne Rolle")}.");
    }

    public static string DeleteUserQuestion(string name) => $"Das Konto „{name}“ wird gelöscht. Es kann sich danach nicht mehr anmelden. {Irreversible}";

    /// <summary>Rückfrage zum Löschen einer Rolle: nennt die Konten, die sie verlieren.</summary>
    public static string DeleteRoleQuestion(string roleName, IReadOnlyCollection<string> accounts) => accounts.Count == 0
        ? $"Die Rolle „{roleName}“ wird gelöscht. Kein Konto hat sie. {Irreversible}"
        : $"Die Rolle „{roleName}“ wird gelöscht und {accounts.Count} {(accounts.Count == 1 ? "Konto" : "Konten")} entzogen: {string.Join(", ", accounts)}. Die Konten bleiben bestehen und können sich weiter anmelden. {Irreversible}";
}
