using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace ChristmasTreeManager.Services;

public sealed class TourPrintLink(string url, DateOnly? lastDay, string? code = null, string? pin = null)
{
    public string Url { get; } = url;
    public DateOnly? LastDay { get; } = lastDay;
    public string? Code { get; } = code;
    public string? Pin { get; } = pin;
}

public sealed class CrewSession
{
    internal CrewSession(string tourId, string digest, string callsign)
        => (TourId, Digest, Callsign) = (tourId, digest, callsign);

    public string TourId { get; }
    public string Callsign { get; }
    internal string Digest { get; }
}

// The QR only pre-fills the public code. The PIN authenticates this print, never an Identity account.
public sealed class TourPassService(IServiceScopeFactory scopes, AccessService access,
    IConfiguration config, IHostEnvironment environment, IDataProtectionProvider protection)
{
    private const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    private readonly PasswordHasher<TourPassEntity> hasher = new();
    private readonly ITimeLimitedDataProtector tickets = protection.CreateProtector("CTM.Crew.PIN.v1").ToTimeLimitedDataProtector();

    private static AccessDeniedException InvalidLogin() =>
        new("Tourcode oder PIN ungültig. Nach fünf Fehlversuchen bitte fünf Minuten warten.");

    public static bool CanIssue(Access actor, string id) =>
        (actor.Developer || actor.Active && actor.UserId != null) &&
        actor.Has(Rights.ToursMaintain) && actor.CoversTour(Rights.ToursRead, id) &&
        actor.CoversTour(Rights.ToursOperate, id) && actor.CoversTour(Rights.ToursPrint, id);

    private static string Digest(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    public async Task<TourPrintLink?> PrintAsync(string id, HttpRequest request)
    {
        var current = await access.CurrentAsync();
        if (!current.CoversTour(Rights.ToursPrint, id)) throw Denied();
        var origin = config["Aktion:BasisUrl"];
        if (string.IsNullOrWhiteSpace(origin) && environment.IsDevelopment() && request.Host.HasValue)
            origin = $"{request.Scheme}://{request.Host}";
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var url) ||
            (url.Scheme != "https" && !(environment.IsDevelopment() && url.IsLoopback && url.Scheme == "http")) ||
            url.UserInfo.Length != 0 || url.PathAndQuery != "/" || url.Fragment.Length != 0) return null;
        var regular = new TourPrintLink($"{url}collection-tours/{Uri.EscapeDataString(id)}/run", null);
        if (!CanIssue(current, id) || !DateOnly.TryParseExact(config["Aktion:Abholtag"], "yyyy-MM-dd", out var day))
            return regular;
        var end = TimeZoneInfo.ConvertTimeToUtc(day.AddDays(1).ToDateTime(TimeOnly.MinValue),
            TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));
        if (end <= DateTime.UtcNow) return regular;

        var code = RandomNumberGenerator.GetString(Alphabet, 8);
        var pin = RandomNumberGenerator.GetString("0123456789", 6);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var pass = new TourPassEntity
        {
            CollectionTourId = id, Digest = Digest(code), ExpiresUtc = end,
            IssuerId = current.Developer ? "dev" : "user:" + current.UserId
        };
        pass.PinHash = hasher.HashPassword(pass, pin);
        db.TourPasses.Add(pass);
        await db.SaveChangesAsync();
        return new($"{url}einsatz#{code}", day, code, pin);
    }

    public async Task<CrewSession> SignInAsync(string code, string pin, string name)
    {
        code = code.Trim().Replace(" ", "").Replace("-", "").ToUpperInvariant();
        var callsign = name.Trim();
        if (code.Length != 8 || code.Any(c => !Alphabet.Contains(c)) ||
            pin.Length != 6 || !pin.All(char.IsAsciiDigit) ||
            callsign.Length > 32 || callsign.Any(char.IsControl)) throw InvalidLogin();

        var digest = Digest(code);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = DateTime.UtcNow;
        var cutoff = now.AddMinutes(-5);
        var matches = db.TourPasses.Where(p => p.Digest == digest && p.PinHash != null && p.ExpiresUtc > now);
        // Reserve an attempt atomically before verifying, including across simultaneous devices.
        var reserved = await matches.Where(p => p.Attempts < 5 || p.LastAttemptUtc <= cutoff)
            .ExecuteUpdateAsync(set => set
                .SetProperty(p => p.Attempts, p => p.LastAttemptUtc <= cutoff ? 1 : p.Attempts + 1)
                .SetProperty(p => p.LastAttemptUtc, now));
        if (reserved != 1) throw InvalidLogin();
        var pass = await matches.AsNoTracking().SingleOrDefaultAsync();
        if (pass?.PinHash == null || hasher.VerifyHashedPassword(pass, pass.PinHash, pin) == PasswordVerificationResult.Failed)
            throw InvalidLogin();

        var crew = new CrewSession(pass.CollectionTourId, digest, callsign.Length == 0 ? "Tourteam" : callsign);
        await VerifyAsync(db, access, environment, crew, crew.TourId);
        await matches.Where(p => p.Attempts == pass.Attempts && p.LastAttemptUtc == pass.LastAttemptUtc)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.Attempts, 0));
        return crew;
    }

    public string Ticket(CrewSession crew) =>
        tickets.Protect(JsonSerializer.Serialize(new[] { crew.TourId, crew.Digest, crew.Callsign }), TimeSpan.FromHours(12));

    public async Task<CrewSession> ResumeAsync(string ticket)
    {
        if (ticket.Length is < 32 or > 2048) throw Denied();
        string payload;
        try { payload = tickets.Unprotect(ticket); }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { throw Denied(); }
        var values = JsonSerializer.Deserialize<string[]>(payload)!;
        var crew = new CrewSession(values[0], values[1], values[2]);
        await using var scope = scopes.CreateAsyncScope();
        await VerifyAsync(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(), access, environment, crew, crew.TourId);
        return crew;
    }

    internal static async Task VerifyAsync(ApplicationDbContext db, AccessService access, IHostEnvironment? environment,
        CrewSession crew, string? id)
    {
        if (id == null || id != crew.TourId) throw Denied();
        var now = DateTime.UtcNow;
        var issuer = await db.TourPasses.Where(p => p.Digest == crew.Digest && p.PinHash != null && p.CollectionTourId == id && p.ExpiresUtc > now)
            .Select(p => p.IssuerId).SingleOrDefaultAsync();
        if (issuer == "dev" && environment?.IsDevelopment() == true) return;
        if (issuer == null || !issuer.StartsWith("user:", StringComparison.Ordinal)) throw Denied();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, issuer[5..])], "Issuer"));
        if (!CanIssue(await access.ForAsync(principal), id)) throw Denied();
    }

    public async Task<int> RevokeAsync(string id)
    {
        var actor = await access.CurrentAsync();
        if (!actor.Has(Rights.ToursMaintain) || !actor.CoversTour(Rights.ToursRead, id)) throw Denied();
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.TourPasses.Where(p => p.CollectionTourId == id).ExecuteDeleteAsync();
    }

    internal static AccessDeniedException Denied() => new("Dieser Tourzugang ist ungültig, abgelaufen oder gesperrt. Bitte die Einsatzleitung kontaktieren.");
}
