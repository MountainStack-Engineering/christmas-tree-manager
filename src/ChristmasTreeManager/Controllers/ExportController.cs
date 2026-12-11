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

    public ExportController(ApplicationDbService service, ExportService exportService, AccessService access)
    {
        _applicationDbService = service;
        _exportService = exportService;
        _access = access;
    }

    [HttpGet("/export/collectiontours/csv")]
    [HttpGet("/export/collectiontours/csv(fileName='{fileName}')")]
    public async Task<IActionResult> ExportCollectionToursToCSV(string? fileName = null)
    {
        var tours = await CollectionToursInScope();
        return tours is null ? BadRequest() : _exportService.ToCSV(tours, fileName ?? CollectionTourFiles.ListName);
    }

    [HttpGet("export/collectiontours/{collectionTourId}/registrations/csv")]
    [HttpGet("export/collectiontours/{collectionTourId}/registrations/csv(fileName='{fileName}')")]
    public async Task<IActionResult> ExportCollectionToursToCSV(string collectionTourId, string? fileName = null)
    {
        var (tour, rows) = await CollectionTourFile(collectionTourId);
        return rows is null ? BadRequest() : _exportService.ToCSV(rows, fileName ?? CollectionTourFiles.DetailName(tour?.Name));
    }

    [HttpGet("export/collectiontours/{collectionTourId}/registrations/pdf")]
    [HttpGet("export/collectiontours/{collectionTourId}/registrations/pdf(fileName='{fileName}')")]
    public async Task<IActionResult> ExportCollectionToursToPDF(string collectionTourId, string? fileName = null)
    {
        var tour = await _applicationDbService.GetCollectionTourExport(collectionTourId, CollectionTourOutput.Pdf);
        if (!ExportFields.Allows(Request.Query, ExportFields.Pdf)) return BadRequest();
        return _exportService.CollectionToursToPDF(tour, fileName ?? CollectionTourFiles.DetailName(tour?.Name));
    }

    [HttpGet("/export/collectiontours/excel")]
    [HttpGet("/export/collectiontours/excel(fileName='{fileName}')")]
    public async Task<IActionResult> ExportCollectionToursToExcel(string? fileName = null)
    {
        var tours = await CollectionToursInScope();
        return tours is null ? BadRequest() : _exportService.ToExcel(tours, fileName ?? CollectionTourFiles.ListName);
    }

    [HttpGet("export/collectiontours/{collectionTourId}/registrations/excel")]
    [HttpGet("export/collectiontours/{collectionTourId}/registrations/excel(fileName='{fileName}')")]
    public async Task<IActionResult> ExportCollectionToursToExcel(string collectionTourId, string? fileName = null)
    {
        var (tour, rows) = await CollectionTourFile(collectionTourId);
        return rows is null ? BadRequest() : _exportService.ToExcel(rows, fileName ?? CollectionTourFiles.DetailName(tour?.Name));
    }

    [HttpGet("/export/distributiontours/csv")]
    [HttpGet("/export/distributiontours/csv(fileName='{fileName}')")]
    public async Task<IActionResult> ExportDistributionToursToCSV(string? fileName = null)
    {
        await Require(Rights.FlyersRead);
        return await Listed(async query => _exportService.ToCSV(await _applicationDbService.GetDistributionTours(query), fileName));
    }

    [HttpGet("/export/distributiontours/excel")]
    [HttpGet("/export/distributiontours/excel(fileName='{fileName}')")]
    public async Task<IActionResult> ExportDistributionToursToExcel(string? fileName = null)
    {
        await Require(Rights.FlyersRead);
        return await Listed(async query => _exportService.ToExcel(await _applicationDbService.GetDistributionTours(query), fileName));
    }

    [HttpGet("export/distributiontours/{distributionTourId}/streets/pdf")]
    [HttpGet("export/distributiontours/{distributionTourId}/streets/pdf(fileName='{fileName}')")]
    public async Task<IActionResult> ExportDistributionToursToPDF(string distributionTourId, string? fileName = null)
    {
        return _exportService.DistributionToursToPDF(await _applicationDbService.GetDistributionTourExport(distributionTourId), fileName);
    }

    [HttpGet("/export/registrationpoints/csv")]
    [HttpGet("/export/registrationpoints/csv(fileName='{fileName}')")]
    public async Task<IActionResult> ExportRegistrationPointsToCSV(string? fileName = null)
    {
        await Require(Rights.PointsRead);
        return await Listed(async query => _exportService.ToCSV(await _applicationDbService.GetRegistrationPoints(query), fileName));
    }

    [HttpGet("/export/registrationpoints/excel")]
    [HttpGet("/export/registrationpoints/excel(fileName='{fileName}')")]
    public async Task<IActionResult> ExportRegistrationPointsToExcel(string? fileName = null)
    {
        await Require(Rights.PointsRead);
        return await Listed(async query => _exportService.ToExcel(await _applicationDbService.GetRegistrationPoints(query), fileName));
    }

    [HttpGet("/export/registrations/csv")]
    [HttpGet("/export/registrations/csv(fileName='{fileName}')")]
    public async Task<IActionResult> ExportRegistrationsToCSV(string? fileName = null)
    {
        await Require(Rights.PickupsExport);
        return await Listed(async query => _exportService.ToCSV(await _applicationDbService.GetRegistrations(query), fileName));
    }

    [HttpGet("/export/registrations/excel")]
    [HttpGet("/export/registrations/excel(fileName='{fileName}')")]
    public async Task<IActionResult> ExportRegistrationsToExcel(string? fileName = null)
    {
        await Require(Rights.PickupsExport);
        return await Listed(async query => _exportService.ToExcel(await _applicationDbService.GetRegistrations(query), fileName));
    }

    [HttpGet("/export/streets/csv")]
    [HttpGet("/export/streets/csv(fileName='{fileName}')")]
    public async Task<IActionResult> ExportStreetsToCSV(string? fileName = null)
    {
        await Require(Rights.StreetsRead);
        return await Listed(async query => _exportService.ToCSV(await _applicationDbService.GetStreets(query), fileName));
    }

    [HttpGet("/export/streets/excel")]
    [HttpGet("/export/streets/excel(fileName='{fileName}')")]
    public async Task<IActionResult> ExportStreetsToExcel(string? fileName = null)
    {
        await Require(Rights.StreetsRead);
        return await Listed(async query => _exportService.ToExcel(await _applicationDbService.GetStreets(query), fileName));
    }

    /// <summary>Prüft das Recht der Adresse; ohne Recht wird der Aufruf mit 403 und ohne Datei abgewiesen.</summary>
    private async Task<Access> Require(string right)
    {
        var current = await _access.CurrentAsync(HttpContext.RequestAborted);
        if (!current.Has(right)) throw new AccessDeniedException(current.DeniedText(right));
        return current;
    }

    /// <summary>
    /// Eine Liste mit den Abfrageparametern der Adresse. Ein Parameter, den die Ausgabe nicht auswerten kann, etwa auf ein
    /// Feld, das sie nicht enthält, antwortet 400 statt mit einem Serverfehler.
    /// </summary>
    private async Task<IActionResult> Listed(Func<Radzen.Query, Task<FileStreamResult>> file)
    {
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
        var query = _exportService.ExtractQuery(Request.Query);
        if (string.IsNullOrEmpty(query.OrderBy)) query.OrderBy = "Name, Id";
        try
        {
            var tours = (await _applicationDbService.GetCollectionTours(query)).ToList();
            if (current.ScopeOf(Rights.ToursExport) != Rights.AllTours) tours = tours.Where(tour => tour.Id is not null && current.Tours.Contains(tour.Id)).ToList();
            return tours.AsQueryable();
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
        var withMail = current.ScopeOf(Rights.ToursExport) == Rights.AllTours;
        if (!ExportFields.Allows(Request.Query, withMail ? ExportFields.TourFile : ExportFields.TourFileWithoutMail)) return (tour, null);
        var pickups = tour?.Registrations ?? [];
        return (tour, withMail ? pickups.AsQueryable() : pickups.Select(RegistrationExportWithoutMail.From).AsQueryable());
    }
}
