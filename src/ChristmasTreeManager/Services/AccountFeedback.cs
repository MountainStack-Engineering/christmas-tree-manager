using Microsoft.AspNetCore.WebUtilities;

namespace ChristmasTreeManager.Services;

/// <summary>Antwort der Browserfunktion <c>ctmAccount.signIn</c>: Status und Endadresse der Anmeldeanfrage.</summary>
public sealed record SignInResponse(int Status, string? Url);

/// <summary>Was der Server an einer Registrierung oder Passwortänderung abgelehnt hat.</summary>
public enum AccountProblem
{
    Other,
    DuplicateAccount,
    InvalidEmail,
    WeakPassword,
    WrongCurrentPassword,
    UnknownAccount
}

/// <summary>
/// Deutsche Anzeigen des Kontobereichs. AccountController und SecurityService bleiben, wie sie sind: Sie melden
/// englische Texte. Die Seiten zeigen nie einen Text des Servers oder aus der Adresse, sondern nur die festen
/// Meldungen dieser Klasse.
/// </summary>
public static class AccountFeedback
{
    public const string EmailRequired = "Bitte E-Mail angeben.";
    public const string EmailInvalid = "Bitte eine gültige E-Mail angeben.";
    public const string EmailTaken = "Diese E-Mail hat schon ein Konto.";
    public const string PasswordRequired = "Bitte Passwort angeben.";
    public const string PasswordRepeatRequired = "Bitte Passwort wiederholen.";
    public const string CurrentPasswordRequired = "Bitte bisheriges Passwort angeben.";
    public const string CurrentPasswordWrong = "Das bisherige Passwort stimmt nicht.";
    public const string NewPasswordRequired = "Bitte neues Passwort angeben.";
    public const string NewPasswordRepeatRequired = "Bitte neues Passwort wiederholen.";
    public const string PasswordsDiffer = "Die Passwörter stimmen nicht überein.";
    // Entspricht den Passwortregeln der App: Program.cs ändert die Vorgaben von ASP.NET Core Identity nicht.
    public const string PasswordRule = "Das Passwort braucht mindestens 6 Zeichen, je einen Groß- und Kleinbuchstaben, eine Ziffer und ein Sonderzeichen.";
    public const string PasswordChanged = "Passwort geändert.";
    public const string WrongCredentials = "E-Mail oder Passwort stimmt nicht.";
    public const string NotConfirmed = "Ihr Konto ist noch nicht bestätigt. Bitte öffnen Sie zuerst den Link in der E-Mail.";
    public const string ConfirmationLinkInvalid = "Der Bestätigungslink ist ungültig oder wurde schon verwendet.";
    public const string SignInFailed = "Die Anmeldung hat nicht geklappt. Bitte versuchen Sie es noch einmal.";
    public const string RequestFailed = "Das hat nicht geklappt. Bitte versuchen Sie es später noch einmal oder wenden Sie sich an die Orga.";
    public const string Registered = "Konto angelegt. Bitte bestätigen Sie es über den Link in der E-Mail, dann können Sie sich anmelden.";
    public const string ResetRequested = "Wenn es zu dieser E-Mail ein Konto gibt, kommt gleich eine E-Mail mit einem Bestätigungslink. Nach der Bestätigung bekommen Sie ein neues Passwort per E-Mail.";
    public const string AccountConfirmed = "Ihr Konto ist bestätigt. Sie können sich jetzt anmelden.";
    public const string PasswordReset = "Ihr Passwort wurde zurückgesetzt. Sie bekommen gleich eine E-Mail mit dem neuen Passwort.";

    /// <summary>Hinweiswerte, mit denen die Registrierung und die Passwortanfrage zur Anmeldung zurückführen.</summary>
    public const string RegisteredInfo = "registered";
    public const string ResetRequestedInfo = "reset-requested";

    public const string LoginPage = "login";
    public const string RegisterPage = "application-user/register";
    public const string ForgotPasswordPage = "forgot-password";

    private const string SignInAction = "Account/Login";

    /// <summary>Fehlerwert der Anmeldeadresse, wie AccountController ihn setzt. Ein unbekannter Wert ergibt die allgemeine Meldung.</summary>
    public static string? LoginError(string? value) => value switch
    {
        null or "" => null,
        "microsoft" => "Microsoft-Anmeldung fehlgeschlagen. Bitte die Einladung annehmen und das freigegebene Konto wählen.",
        "Invalid user or password" => WrongCredentials,
        "User email not confirmed" => NotConfirmed,
        "Invalid user or confirmation code" or "Invalid user" => ConfirmationLinkInvalid,
        _ => SignInFailed
    };

    /// <summary>Hinweiswert der Anmeldeadresse. Ein unbekannter Wert ergibt keine Anzeige.</summary>
    public static string? LoginInfo(string? value) => value switch
    {
        "expired" => "Deine Sitzung ist abgelaufen. Bitte melde dich erneut an.",
        "Your registration has been confirmed" => AccountConfirmed,
        "Password reset successful. You will receive an email with your new password." => PasswordReset,
        RegisteredInfo => Registered,
        ResetRequestedInfo => ResetRequested,
        _ => null
    };

    /// <summary>
    /// Die Rücksprungadresse als Ziel innerhalb der App, ohne führenden Schrägstrich und mit ihrem Querystring.
    /// Alles andere (fremde oder absolute Adressen, Schemata, Rückstriche, Steuerzeichen) ergibt kein Ziel.
    /// </summary>
    public static string? LocalTarget(string? redirectUrl)
    {
        if (string.IsNullOrWhiteSpace(redirectUrl)) return null;
        if (redirectUrl.Any(c => char.IsControl(c) || c == '\\')) return null;

        // AccountController gibt das Ziel nach einem fehlgeschlagenen Formular-POST mit „~/“ zurück.
        if (redirectUrl.StartsWith("~/", StringComparison.Ordinal)) redirectUrl = redirectUrl[1..];
        var target = redirectUrl.StartsWith('/') ? redirectUrl[1..] : redirectUrl;
        if (target.Length == 0 || target.StartsWith('/') || target.StartsWith('~')) return null;

        // Ein Doppelpunkt vor dem ersten Trenner wäre ein Schema wie „https:“ oder „javascript:“.
        var firstSegment = target.Split('/', '?', '#')[0];
        return firstSegment.Contains(':') ? null : target;
    }

    /// <summary>Adresse einer Seite des Kontobereichs; Hinweis und Rücksprungadresse reisen als Parameter mit.</summary>
    public static string PageAddress(string page, string? target, string? info = null)
    {
        var parameters = new Dictionary<string, string?>();
        if (info is not null) parameters["info"] = info;
        if (target is not null) parameters["redirectUrl"] = target;
        return QueryHelpers.AddQueryString(page, parameters);
    }

    /// <summary>
    /// Wertet die Antwort der Anmeldeanfrage aus: <c>null</c> heißt angemeldet, sonst die deutsche Meldung.
    /// Angemeldet ist, wen der Server von der Anmeldeaktion weg auf eine andere Seite als die Anmeldung geleitet hat.
    /// </summary>
    public static string? SignInError(SignInResponse? response, string baseUri)
    {
        if (response is null || response.Status <= 0 || string.IsNullOrEmpty(response.Url)) return SignInFailed;
        if (!Uri.TryCreate(baseUri, UriKind.Absolute, out var root) || !Uri.TryCreate(response.Url, UriKind.Absolute, out var final)) return SignInFailed;
        if (!string.Equals(root.GetLeftPart(UriPartial.Authority), final.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)) return SignInFailed;
        if (!final.AbsolutePath.StartsWith(root.AbsolutePath, StringComparison.OrdinalIgnoreCase)) return SignInFailed;

        var page = final.AbsolutePath[root.AbsolutePath.Length..].Trim('/');
        if (string.Equals(page, SignInAction, StringComparison.OrdinalIgnoreCase)) return SignInFailed;
        if (!string.Equals(page, LoginPage, StringComparison.OrdinalIgnoreCase)) return null;

        return LoginError(QueryHelpers.ParseQuery(final.Query).TryGetValue("error", out var error) ? error.ToString() : null) ?? SignInFailed;
    }

    /// <summary>Ordnet den Antworttext einer abgelehnten Anfrage ein. Der Text selbst wird nie angezeigt.</summary>
    public static AccountProblem Classify(string? serverText)
    {
        var text = serverText ?? string.Empty;
        if (text.Contains("Incorrect password", StringComparison.OrdinalIgnoreCase)) return AccountProblem.WrongCurrentPassword;
        if (text.Contains("is already taken", StringComparison.OrdinalIgnoreCase)) return AccountProblem.DuplicateAccount;
        if (text.Contains("Passwords must", StringComparison.OrdinalIgnoreCase)) return AccountProblem.WeakPassword;
        if (text.Contains("is invalid", StringComparison.OrdinalIgnoreCase)) return AccountProblem.InvalidEmail;
        if (text.Trim().Trim('"') == "Invalid user name.") return AccountProblem.UnknownAccount;
        return AccountProblem.Other;
    }
}

/// <summary>Eine Meldung an einem Feld der Kontoformulare; das Feld heißt wie sein Eingabefeld.</summary>
public sealed record AccountFieldError(string Field, string Label, string Message);
