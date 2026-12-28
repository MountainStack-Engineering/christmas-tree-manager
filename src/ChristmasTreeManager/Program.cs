using ChristmasTreeManager.Components;
using ChristmasTreeManager.Configuration;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Infrastructure.Identity;
using ChristmasTreeManager.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.OData.ModelBuilder;
using Radzen;
using Toolbelt.Blazor.Extensions.DependencyInjection;

QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders =
        ForwardedHeaders.XForwardedFor |
        ForwardedHeaders.XForwardedProto |
        ForwardedHeaders.XForwardedHost;
});

// Add services to the container.
builder.Services
    .AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddHubOptions(options => options.MaximumReceiveMessageSize = 10 * 1024 * 1024);

builder.Services.AddControllers();
builder.Services.AddRadzenComponents();
builder.Services.AddHotKeys2();
builder.Services.AddScoped<WorkspaceSession>();

builder.Services
    .AddDbContext<ApplicationDbContext>(options =>
     {
         var connectionString = builder.Configuration.GetConnectionString("Application");
         var databaseProvider = builder.Configuration.GetValue(nameof(DatabaseProvider), DatabaseProvider.Sqlite.Name);
         if (databaseProvider == DatabaseProvider.Sqlite.Name)
         {
             Console.WriteLine("[ApplicationDbContext] Use DatabaseProvider.Sqlite");
             options.UseSqlite(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly));
         }
         else if (databaseProvider == DatabaseProvider.Postgres.Name)
         {
             Console.WriteLine("[ApplicationDbContext] Use DatabaseProvider.Postgres");
             options.UseNpgsql(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Postgres.Assembly));
         }
         else
         {
             throw new InvalidOperationException("No valid database provider found!");
         }
     })
    .AddScoped<ApplicationDbService>()
    .AddScoped<CollectionRunService>()
    .AddScoped<FleetService>()
    .AddScoped<DispatchService>()
    .AddScoped<TourPassService>()
    .AddScoped<ExportService>();

builder.Services
    .AddDbContext<IdentityDbContext>(options =>
    {
        var connectionString = builder.Configuration.GetConnectionString("Application");
        var databaseProvider = builder.Configuration.GetValue(nameof(DatabaseProvider), DatabaseProvider.Sqlite.Name);
        if (databaseProvider == DatabaseProvider.Sqlite.Name)
        {
            Console.WriteLine("[IdentityDbContext] Use DatabaseProvider.Sqlite");
            options.UseSqlite(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly));
        }
        else if (databaseProvider == DatabaseProvider.Postgres.Name)
        {
            Console.WriteLine("[IdentityDbContext] Use DatabaseProvider.Postgres");
            options.UseNpgsql(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Postgres.Assembly));
        }
        else
        {
            throw new InvalidOperationException("No valid database provider found!");
        }
    })
    .AddScoped<SecurityService>()
    .AddScoped<AuthenticationStateProvider, ApplicationAuthenticationStateProvider>()
    .AddScoped<AccessService>()
    .AddScoped<PayPalImporter>()
    .AddScoped<SeasonReportService>()
    .AddScoped<OperationsReview>()
    .AddScoped<MicrosoftInvitations>()
    .AddScoped<AccountAdministration>();

builder.Services.AddAuthentication();
builder.Services.AddAuthorization();
builder.Services.AddIdentity<ApplicationUser, ApplicationRole>()
    .AddEntityFrameworkStores<IdentityDbContext>()
    .AddDefaultTokenProviders();

// Seiten führen ohne Anmeldung wie heute zur Anmeldung. Die HTTP-Adressen für Dateien, Konten, Berichte und Uploads
// antworten dagegen mit 401 ohne Anmeldung und 403 ohne Recht, ohne Weiterleitung.
builder.Services.ConfigureApplicationCookie(ProtectedAddresses.UseStatusCodes);
builder.Services.AddMicrosoftLogin(builder.Configuration);
builder.Services.AddScoped<CampaignBoard>();
builder.Services.AddSingleton<TaskMailbox>();
builder.Services.AddHostedService<TaskReminders>();
builder.Services.AddHttpClient(TaskMailbox.Target, c => c.Timeout = TimeSpan.FromSeconds(20))
    .ConfigurePrimaryHttpMessageHandler(() => ApiGateway.Handler("login.microsoftonline.com", 8443,
        builder.Configuration.GetValue<bool>("Entra:Gateway")));
builder.Services.AddSingleton<RunUpdates>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<VehiclePositions>();
builder.Services.AddSingleton<PayPalAutoSync>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<PayPalAutoSync>());

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<VoiceAllowance>();
builder.Services.AddScoped<VoiceAssistant>();
builder.Services.AddHttpClient(VoiceAssistant.Client, client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
    client.MaxResponseContentBufferSize = 64 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() =>
    ApiGateway.Handler(VoiceAssistant.Host, 8446, builder.Configuration.GetValue<bool>("VoiceAi:Gateway")))
    .RemoveAllLoggers();

builder.Services.AddHttpClient(PayPalApi.ClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
    client.MaxResponseContentBufferSize = 8 * 1024 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() =>
    ApiGateway.Handler(PayPalApi.LiveHost, 8445, builder.Configuration.GetValue<bool>("PayPal:Gateway")));

var isDevelopment = builder.Environment.IsDevelopment();

builder.Services
    .AddHttpClient("ChristmasTreeManager", (sp, client) =>
    {
        var httpContextAccessor = sp.GetRequiredService<IHttpContextAccessor>();
        var request = httpContextAccessor.HttpContext?.Request;
        if (request is not null)
        {
            // In Development: use actual request scheme (allows HTTP)
            // In Production: prefer X-Forwarded-Proto header, default to HTTPS
            string scheme;
            if (isDevelopment)
            {
                scheme = request.Scheme; // Use actual scheme (http or https)
            }
            else
            {
                var forwardedProto = request.Headers["X-Forwarded-Proto"].FirstOrDefault();
                scheme = !string.IsNullOrEmpty(forwardedProto)
                    ? forwardedProto
                    : "https"; // Default to https in production
            }
            var uri = new Uri($"{scheme}://{request.Host}");
            client.BaseAddress = uri;
        }
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false })
    .AddHeaderPropagation(o => o.Headers.Add("Cookie"));

builder.Services.AddHeaderPropagation(o => o.Headers.Add("Cookie"));
builder.Services
    .AddControllers()
    .AddOData(o =>
    {
        var oDataBuilder = new ODataConventionModelBuilder();

        oDataBuilder.EntitySet<ApplicationUser>("ApplicationUsers");
        var usersType = oDataBuilder.StructuralTypes.First(x => x.ClrType == typeof(ApplicationUser));
        usersType.AddProperty(typeof(ApplicationUser).GetProperty(nameof(ApplicationUser.Password)));
        usersType.AddProperty(typeof(ApplicationUser).GetProperty(nameof(ApplicationUser.ConfirmPassword)));
        usersType.AddCollectionProperty(typeof(ApplicationUser).GetProperty(nameof(ApplicationUser.CollectionTours)));

        oDataBuilder.EntitySet<ApplicationRole>("ApplicationRoles");

        o.AddRouteComponents("odata/Identity", oDataBuilder.GetEdmModel()).Count().Filter().OrderBy().Expand().Select().SetMaxTop(null).TimeZone = TimeZoneInfo.Utc;
    });

var app = builder.Build();
app.UseForwardedHeaders();
app.UseHttpsRedirection();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.MapControllers();
app.UseHeaderPropagation();
var contentTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
contentTypes.Mappings[".onnx"] = "application/octet-stream";
contentTypes.Mappings[".mjs"] = "text/javascript";
app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = contentTypes,
    OnPrepareResponse = file =>
    {
        var path = file.Context.Request.Path;
        if (path == "/js/voice-worker.js" || path.StartsWithSegments("/voice"))
            file.Context.Response.Headers["Cross-Origin-Embedder-Policy"] = "credentialless";
    }
});
app.UseAuthentication();
app.UseAuthorization();
// Blazor wechselt die Seite ohne neues Dokument. Der lokale Sprach-Worker braucht
// deshalb bereits beim Einstieg in die angemeldete Oberfläche einen isolierten Tab.
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true && HttpMethods.IsGet(context.Request.Method))
    {
        context.Response.OnStarting(() =>
        {
            if (context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true)
            {
                context.Response.Headers["Cross-Origin-Opener-Policy"] = "same-origin";
                context.Response.Headers["Cross-Origin-Embedder-Policy"] = "credentialless";
            }
            return Task.CompletedTask;
        });
    }
    await next();
});
// Dateiadressen verlangen immer eine Anmeldung; Berichte und Uploads dazu das Verwaltungsrecht, das vor dem Einschalten niemand hat.
app.UseMiddleware<ProtectedAddresses>();
app.UseAntiforgery();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

try
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.MigrateAsync();
    scope.ServiceProvider.GetRequiredService<IdentityDbContext>().SeedSupperUser();
    await SeasonPlanning.RestoreAsync(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(), app.Configuration);
}
catch
{
    //NOP
}

// Der Übergang zu Rollenrechten hat eine eigene Fehlerbehandlung: Ein Fehler bricht ihn ohne Teilzustand ab und steht im Log.
var transitionLogger = app.Services.GetRequiredService<ILogger<RightsTransition>>();
try
{
    await RightsTransition.RunAsync(app.Services, RightsSettings.From(app.Configuration), transitionLogger);
}
catch (Exception ex)
{
    transitionLogger.LogError(ex, "{Message}", $"{Rights.NotActivePrefix}: Der Übergang ist mit einem Fehler abgebrochen. Nichts wurde geändert.");
}

await app.RunAsync();
