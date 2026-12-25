using ChristmasTreeManager.Models;
using ChristmasTreeManager.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChristmasTreeManager.Controllers;

/// <summary>
/// Die Dateiadressen. Jede verlangt eine Anmeldung und das Recht ihrer Ausgabe nach dem Inventar; ohne Recht antwortet sie
/// 403 ohne Datei. Abfrageparameter erweitern nie Umfang oder Spalten: Ein Parameter auf ein Feld, das die Ausgabe für das
/// Konto nicht enthält, antwortet 400. Abgewiesene Aufrufe beantwortet <see cref="ProtectedAddresses"/>.
/// </summary>
[Authorize]
public partial class ExportController : Controller
{
    private readonly ApplicationDbService _applicationDbService;
    private readonly ExportService _exportService;
    private readonly AccessService _access;

    private readonly IConfiguration? _configuration;
    private string Name(string? requested, string fallback) => ExportNames.Download(_configuration, requested, fallback);

    private readonly TourPassService? _passes;

    public ExportController(ApplicationDbService service, ExportService exportService, AccessService access, TourPassService? passes = null, IConfiguration? configuration = null)
    {
        _applicationDbService = service;
        _exportService = exportService;
        _access = access;
        _passes = passes;
        _configuration = configuration;
    }

    [HttpGet("/export/collectiontours/csv")]
    [HttpGet("/export/collectiontours/csv(fileName='{fileName}')")]
    public async Task<IActionResult> ExportCollectionToursToCSV(string? fileName = null)
    {
        var tours = await CollectionToursInScope();
        return tours is null ? BadRequest() : _exportService.ToCSV(tours, Name(fileName, CollectionTourFiles.ListName));
    }

    [HttpGet("export/collectiontours/{collectionTourId}/registrations/csv")]
    [HttpGet("export/collectiontours/{collectionTourId}/registrations/csv(fileName='{fileName}')")]
    public async Task<IActionResult> ExportCollectionToursToCSV(string collectionTourId, string? fileName = null)
    {
        var (tour, rows) = await CollectionTourFile(collectionTourId);
        return rows is null ? BadRequest() : _exportService.ToCSV(rows, Name(fileName, CollectionTourFiles.DetailName(tour?.Name)));
    }

    [HttpGet("export/collectiontours/{collectionTourId}/registrations/pdf")]
    [HttpGet("export/collectiontours/{collectionTourId}/registrations/pdf(fileName='{fileName}')")]
    public async Task<IActionResult> ExportCollectionToursToPDF(string collectionTourId, string? fileName = null)
    {
        var tour = await _applicationDbService.GetCollectionTourExport(collectionTourId, CollectionTourOutput.Pdf);
        if (!ExportFields.Allows(Request.Query, ExportFields.Pdf)) return BadRequest();
        Response.Headers.CacheControl = "private, no-store";
        if (tour != null) tour.Cover = (await _applicationDbService.LoadCover(collectionTourId)).Text;
        var link = tour == null || _passes == null ? null : await _passes.PrintAsync(collectionTourId, Request);
        return _exportService.CollectionToursToPDF(tour, Name(fileName, CollectionTourFiles.DetailName(tour?.Name)), link);
    }

    [HttpGet("/export/collectiontours/excel")]
    [HttpGet("/export/collectiontours/excel(fileName='{fileName}')")]
    public async Task<IActionResult> ExportCollectionToursToExcel(string? fileName = null)
    {
        var tours = await CollectionToursInScope();
        return tours is null ? BadRequest() : _exportService.ToExcel(tours, Name(fileName, CollectionTourFiles.ListName), tourSheetName: "Sammeltouren");
    }

    [HttpGet("export/collectiontours/{collectionTourId}/registrations/excel")]
    [HttpGet("export/collectiontours/{collectionTourId}/registrations/excel(fileName='{fileName}')")]
    public async Task<IActionResult> ExportCollectionToursToExcel(string collectionTourId, string? fileName = null)
    {
        var (tour, rows) = await CollectionTourFile(collectionTourId);
        return rows is null ? BadRequest() : _exportService.ToExcel(rows, Name(fileName, CollectionTourFiles.DetailName(tour?.Name)), tourSheetName: "Sammeltouren");
    }

    // Die Adressen der Zettelverteilung behalten ihre bisherige Zugriffsregel. Ohne weitere Angabe liefern sie alle
    // Zetteltouren nach Namen, bei gleichem Namen nach ID, unter den Dateinamen der Zettelverteilung.
    [HttpGet("/export/distributiontours/csv")]
    [HttpGet("/export/distributiontours/csv(fileName='{fileName}')")]
    public async Task<IActionResult> ExportDistributionToursToCSV(string? fileName = null)
    {
        await Require(Rights.FlyersRead);
        return await Listed(typeof(DistributionTour), [], async query =>
        {
            if (string.IsNullOrEmpty(query.OrderBy)) query.OrderBy = "Name, Id";
            return _exportService.ToCSV(await _applicationDbService.GetDistributionTours(query), Name(fileName, DistributionTourFiles.ListName));
        });
    }

    [HttpGet("/export/distributiontours/excel")]
    [HttpGet("/export/distributiontours/excel(fileName='{fileName}')")]
    public async Task<IActionResult> ExportDistributionToursToExcel(string? fileName = null)
    {
        await Require(Rights.FlyersRead);
        return await Listed(typeof(DistributionTour), [], async query =>
        {
            if (string.IsNullOrEmpty(query.OrderBy)) query.OrderBy = "Name, Id";
            return _exportService.ToExcel(await _applicationDbService.GetDistributionTours(query), Name(fileName, DistributionTourFiles.ListName), tourSheetName: "Zetteltouren");
        });
    }

    [HttpGet("export/distributiontours/{distributionTourId}/streets/pdf")]
    [HttpGet("export/distributiontours/{distributionTourId}/streets/pdf(fileName='{fileName}')")]
    public async Task<IActionResult> ExportDistributionToursToPDF(string distributionTourId, string? fileName = null)
    {
        var tour = await _applicationDbService.GetDistributionTourExport(distributionTourId, HttpContext.RequestAborted);
        if (!ExportFields.Allows(Request.Query, ExportFields.FlyerPdf)) return BadRequest();
        return _exportService.DistributionToursToPDF(tour, Name(fileName, DistributionTourFiles.DetailName(tour?.Name)));
    }

    [HttpGet("/export/distributiontours/pdf")]
    [HttpGet("/export/distributiontours/pdf(fileName='{fileName}')")]
    public async Task<IActionResult> ExportDistributionTourListToPDF(string? fileName = null)
    {
        await Require(Rights.FlyersRead);
        if (!ExportFields.Allows(Request.Query, ExportFields.FlyerPdf)) return BadRequest();
        var tours = await _applicationDbService.GetDistributionTourExports(HttpContext.RequestAborted);
        if (tours.Count == 0) return NoContent();
        return _exportService.DistributionTourListToPDF(tours, Name(fileName, DistributionTourFiles.ListName));
    }

    [HttpGet("/export/registrationpoints/csv")]
    [HttpGet("/export/registrationpoints/csv(fileName='{fileName}')")]
    public async Task<IActionResult> ExportRegistrationPointsToCSV(string? fileName = null)
    {
        await Require(Rights.PointsRead);
        return await Listed(typeof(RegistrationPoint), [], async query => _exportService.ToCSV(await _applicationDbService.GetRegistrationPoints(query), Name(fileName, "RegistrationPoints")));
    }

    [HttpGet("/export/registrationpoints/excel")]
    [HttpGet("/export/registrationpoints/excel(fileName='{fileName}')")]
    public async Task<IActionResult> ExportRegistrationPointsToExcel(string? fileName = null)
    {
        await Require(Rights.PointsRead);
        return await Listed(typeof(RegistrationPoint), [], async query => _exportService.ToExcel(await _applicationDbService.GetRegistrationPoints(query), Name(fileName, "RegistrationPoints")));
    }

    [HttpGet("/export/registrations/csv")]
    [HttpGet("/export/registrations/csv(fileName='{fileName}')")]
    public async Task<IActionResult> ExportRegistrationsToCSV(string? fileName = null)
    {
        await Require(Rights.PickupsExport);
        return await Listed(typeof(Registration), RegistrationPaths, async query => _exportService.ToCSV(await _applicationDbService.GetRegistrations(query), Name(fileName, "Registrations")));
    }

    [HttpGet("/export/registrations/excel")]
    [HttpGet("/export/registrations/excel(fileName='{fileName}')")]
    public async Task<IActionResult> ExportRegistrationsToExcel(string? fileName = null)
    {
        await Require(Rights.PickupsExport);
        return await Listed(typeof(Registration), RegistrationPaths, async query => _exportService.ToExcel(await _applicationDbService.GetRegistrations(query), Name(fileName, "Registrations")));
    }

    [HttpGet("/export/streets/csv")]
    [HttpGet("/export/streets/csv(fileName='{fileName}')")]
    public async Task<IActionResult> ExportStreetsToCSV(string? fileName = null)
    {
        await Require(Rights.StreetsRead);
        return await Listed(typeof(Street), StreetPaths, async query => _exportService.ToCSV(await _applicationDbService.GetStreets(query), Name(fileName, "Streets")));
    }

    [HttpGet("/export/streets/excel")]
    [HttpGet("/export/streets/excel(fileName='{fileName}')")]
    public async Task<IActionResult> ExportStreetsToExcel(string? fileName = null)
    {
        await Require(Rights.StreetsRead);
        return await Listed(typeof(Street), StreetPaths, async query => _exportService.ToExcel(
            await _applicationDbService.GetStreets(query), Name(fileName, "Streets"),
            tourSheetName: DistributionTourFiles.IsStreetFilter(query.Filter) ? "Zetteltour" : null));
    }

    /// <summary>
    /// Filter und Sortierung einer Abholungsliste über ihre Verknüpfungen: nur der Name der Annahmestelle (Spalte
    /// „RegistrationPointName“) und der Name der Straße, mit dem die Spalte „Street“ beginnt; sonst kein Feld der Straße.
    /// </summary>
    private static readonly string[] RegistrationPaths = ["RegistrationPoint/Name", "Street/Name"];

    /// <summary>Filter und Sortierung einer Straßenliste über ihre Touren: nur deren Namen, wie die Straßenliste sie zeigt.</summary>
    private static readonly string[] StreetPaths = ["CollectionTour/Name", "DistributionTour/Name"];

    /// <summary>Prüft das Recht der Adresse; ohne Recht wird der Aufruf mit 403 und ohne Datei abgewiesen.</summary>
    private async Task<Access> Require(string right)
    {
        var current = await _access.CurrentAsync(HttpContext.RequestAborted);
        if (!current.Has(right)) throw new AccessDeniedException(current.DeniedText(right));
        return current;
    }

    /// <summary>
    /// Eine Liste mit den Abfrageparametern der Adresse. Ein Parameter auf ein Feld, das die Datei nicht enthält, oder
    /// einer, den die Ausgabe nicht auswerten kann, antwortet 400 ohne Datei statt mit einer Datei oder einem Serverfehler.
    /// </summary>
    private async Task<IActionResult> Listed(Type row, string[] paths, Func<Radzen.Query, Task<FileStreamResult>> file)
    {
        if (!ExportFields.Allows(Request.Query, ExportFields.Columns(row), paths)) return BadRequest();
        try
        {
            return await file(_exportService.ExtractQuery(Request.Query));
        }
        catch (Exception ex) when (IsQueryError(ex))
        {
            return BadRequest();
        }
    }

    /// <summary>Ein Abfrageparameter, den die Ausgabe nicht auswerten kann: unbekanntes Feld, falsche Schreibweise oder Zahl.</summary>
    private static bool IsQueryError(Exception ex) =>
        ex.GetType().Name == "ParseException" || ex is InvalidOperationException or FormatException or ArgumentException;

    /// <summary>Die Tourliste mit „Sammellisten als Datei ausgeben“, nur Touren im Umfang; <c>null</c> bei unzulässigen Parametern.</summary>
    private async Task<IQueryable<CollectionTour>?> CollectionToursInScope()
    {
        var current = await Require(Rights.ToursExport);
        if (!ExportFields.Allows(Request.Query, ExportFields.Columns(typeof(CollectionTour)))) return null;
        try
        {
            return (await CollectionTourFiles.ListAsync(_applicationDbService, current, _exportService.ExtractQuery(Request.Query))).AsQueryable();
        }
        catch (Exception ex) when (IsQueryError(ex))
        {
            return null;
        }
    }

    /// <summary>CSV und Excel einer Tour: Id, Address, Customer, TreeCount, Comment, Phone und Mail; beim Umfang „Zugeordnete Touren“ ohne Mail.</summary>
    private async Task<(CollectionTourExport? Tour, IQueryable? Rows)> CollectionTourFile(string collectionTourId)
    {
        var current = await Require(Rights.ToursExport);
        var tour = await _applicationDbService.GetCollectionTourExport(collectionTourId, CollectionTourOutput.File);
        var withMail = CollectionTourFiles.FileWithMail(current);
        if (!ExportFields.Allows(Request.Query, withMail ? ExportFields.TourFile : ExportFields.TourFileWithoutMail)) return (tour, null);
        return (tour, CollectionTourFiles.FileRows(tour, withMail));
    }
}
