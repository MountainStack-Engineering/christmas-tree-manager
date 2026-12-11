namespace ChristmasTreeManager.Services;

/// <summary>
/// Schutz der HTTP-Adressen vor ihren Controllern: Jede Dateiadresse unter <c>/export</c> verlangt in jedem
/// Betriebszustand eine Anmeldung (401). Die technischen Adressen <c>/__ssrsreport</c>, <c>/ssrsproxy/…</c> und
/// <c>/upload/…</c> brauchen dazu das Verwaltungsrecht; vor dem Einschalten und nach einem Abbruch hat es niemand (403).
/// Weist der Fachdienst eine Aktion ohne Recht ab, antwortet die Adresse 403 mit der Meldung und ohne Daten.
/// </summary>
public sealed class ProtectedAddresses(RequestDelegate next)
{
    public static bool IsFile(PathString path) => path.StartsWithSegments("/export");

    public static bool IsTechnical(PathString path) =>
        path.StartsWithSegments("/__ssrsreport") || path.StartsWithSegments("/ssrsproxy") || path.StartsWithSegments("/upload");

    /// <summary>Adressen, die mit Statuscodes statt mit einer Weiterleitung zur Anmeldung antworten.</summary>
    public static bool IsAddress(PathString path) => IsFile(path) || IsTechnical(path) || path.StartsWithSegments("/odata");

    /// <summary>Die Anmelde-Cookies: Seiten leiten wie heute zur Anmeldung, die Adressen antworten mit 401 und 403.</summary>
    public static void UseStatusCodes(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions options)
    {
        options.Events.OnRedirectToLogin = context =>
        {
            if (IsAddress(context.Request.Path)) context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            else context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            if (IsAddress(context.Request.Path)) context.Response.StatusCode = StatusCodes.Status403Forbidden;
            else context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
    }

    public async Task InvokeAsync(HttpContext context, AccessService access)
    {
        var path = context.Request.Path;
        if (IsFile(path) || IsTechnical(path))
        {
            if (context.User.Identity?.IsAuthenticated != true)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            if (IsTechnical(path))
            {
                var actor = await access.ForAsync(context.User, context.RequestAborted);
                if (!actor.MayUseTechnical)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "text/plain; charset=utf-8";
                    await context.Response.WriteAsync(actor.Active ? Rights.Missing(Rights.Admin) : Rights.TechnicalLocked, context.RequestAborted);
                    return;
                }
            }
        }

        try
        {
            await next(context);
        }
        catch (AccessDeniedException denied) when (!context.Response.HasStarted)
        {
            // Eine Fachaktion ohne Recht, etwa eine Datei: 403 mit der Meldung, ohne Datei und ohne Daten.
            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "text/plain; charset=utf-8";
            await context.Response.WriteAsync(denied.Message, context.RequestAborted);
        }
    }
}
