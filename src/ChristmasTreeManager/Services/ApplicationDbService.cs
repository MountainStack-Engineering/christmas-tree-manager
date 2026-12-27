using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using Radzen;

namespace ChristmasTreeManager.Services;

/// <summary>Gemeinsamer Einstieg für Seiten und Exporte. Die Fachdienste prüfen die Berechtigungen bei jedem Aufruf.</summary>
public sealed class ApplicationDbService(ApplicationDbContext context, AccessService access, IConfiguration? configuration = null, RunUpdates? updates = null)
{
    public void Reset() => context.ChangeTracker.Clear();
    public void ApplyQuery<T>(ref IQueryable<T> items, Query? query = null) => DataService.ApplyQuery(ref items, query);

    private readonly PickupService _pickups = new(context, access, configuration, updates);
    public Task<IQueryable<Registration>> GetRegistrations(Query? query = null) =>
        _pickups.GetRegistrations(query);
    public Task<Registration?> GetRegistrationById(string id) =>
        _pickups.GetRegistrationById(id);
    public Task<List<PickupRow>> GetPickupRows(CancellationToken cancellationToken = default) =>
        _pickups.GetPickupRows(cancellationToken);
    public Task<PickupRow?> GetPickupRowById(string id, CancellationToken cancellationToken = default) =>
        _pickups.GetPickupRowById(id, cancellationToken);
    internal Task<PickupPage> SearchAsync(PickupListCriteria criteria, int page) =>
        _pickups.SearchAsync(criteria, page);
    public Task<Registration> CreateRegistration(string user, Registration registration) =>
        _pickups.CreateRegistration(user, registration);
    public Task<Registration> UpdateRegistration(string user, string id, Registration registration) =>
        _pickups.UpdateRegistration(user, id, registration);
    public Task<Registration> DeleteRegistration(string id, PickupRow? expected = null) =>
        _pickups.DeleteRegistration(id, expected);

    private readonly DashboardService _dashboard = new(context, access, configuration);
    public Task<PickupOverview> GetPickupOverview(CancellationToken cancellationToken = default) =>
        _dashboard.GetPickupOverview(cancellationToken);

    private readonly RegistrationPointService _points = new(context, access, updates);
    public Task<IQueryable<RegistrationPointEntity>> GetRegistrationPointEntities() =>
        _points.GetRegistrationPointEntities();
    public Task<IQueryable<RegistrationPoint>> GetRegistrationPoints(Query? query = null) =>
        _points.GetRegistrationPoints(query);
    public Task<RegistrationPoint?> GetRegistrationPointById(string id) =>
        _points.GetRegistrationPointById(id);
    public Task<RegistrationPoint> CreateRegistrationPoint(string user, RegistrationPoint registrationPoint) =>
        _points.CreateRegistrationPoint(user, registrationPoint);
    public Task<RegistrationPoint> UpdateRegistrationPoint(string user, string id, RegistrationPoint registrationPoint) =>
        _points.UpdateRegistrationPoint(user, id, registrationPoint);
    public Task<RegistrationPoint> DeleteRegistrationPoint(string id, bool checkOnly = false) =>
        _points.DeleteRegistrationPoint(id, checkOnly);

    private readonly DistributionTourService _distribution = new(context, access, configuration);
    public Task<List<FlyerResult>> FlyerHistory(string? tourId = null) => _distribution.History(tourId);
    public Task<FlyerResult> SaveFlyerResult(string id, int year, long planned, int minutes, long leftOver, Guid? revision) =>
        _distribution.SaveResult(id, year, planned, minutes, leftOver, revision);
    public Task<IQueryable<DistributionTourEntity>> GetDistributionTourEntities() =>
        _distribution.GetDistributionTourEntities();
    public Task<IQueryable<DistributionTour>> GetDistributionTours(Query? query = null) =>
        _distribution.GetDistributionTours(query);
    public Task<List<DistributionTourSummary>> GetDistributionTourSummaries(CancellationToken cancellationToken = default) =>
        _distribution.GetDistributionTourSummaries(cancellationToken);
    public Task<DistributionTourDetail?> GetDistributionTourDetail(string id, CancellationToken cancellationToken = default) =>
        _distribution.GetDistributionTourDetail(id, cancellationToken);
    public Task<DistributionTourExport?> GetDistributionTourExport(string distributionTourId, CancellationToken cancellationToken = default) =>
        _distribution.GetDistributionTourExport(distributionTourId, cancellationToken);
    public Task<List<DistributionTourExport>> GetDistributionTourExports(CancellationToken cancellationToken = default) =>
        _distribution.GetDistributionTourExports(cancellationToken);
    public Task<DistributionTourPrintPreview> GetDistributionTourPrintPreview(CancellationToken cancellationToken = default) =>
        _distribution.GetDistributionTourPrintPreview(cancellationToken);
    public Task<DistributionTour?> GetDistributionTourById(string id, CancellationToken cancellationToken = default) =>
        _distribution.GetDistributionTourById(id, cancellationToken);
    public Task<DistributionTour> CreateDistributionTour(string user, DistributionTour distributionTour, CancellationToken cancellationToken = default) =>
        _distribution.CreateDistributionTour(user, distributionTour, cancellationToken);
    public Task<DistributionTour> UpdateDistributionTour(string user, string id, DistributionTour distributionTour, CancellationToken cancellationToken = default) =>
        _distribution.UpdateDistributionTour(user, id, distributionTour, cancellationToken);
    public Task<List<string>> GetDistributionTourStreetNames(string tourId, CancellationToken cancellationToken = default) =>
        _distribution.GetDistributionTourStreetNames(tourId, cancellationToken);
    public Task<DistributionTour> DeleteDistributionTour(string id, CancellationToken cancellationToken = default) =>
        _distribution.DeleteDistributionTour(id, cancellationToken);

    private readonly CollectionTourService _collection = new(context, access, configuration, updates);
    public Task<IQueryable<CollectionTourEntity>> GetCollectionTourEntities() =>
        _collection.GetCollectionTourEntities();
    public Task<IQueryable<CollectionTour>> GetCollectionTours(Query? query = null, bool forChoice = false) =>
        _collection.GetCollectionTours(query, forChoice);
    public Task<List<CollectionTourSummary>> GetCollectionTourSummaries() =>
        _collection.GetCollectionTourSummaries();
    public Task<CollectionTourDetail?> GetCollectionTourDetail(string id) =>
        _collection.GetCollectionTourDetail(id);
    public Task<CollectionTourExport?> GetCollectionTourExport(string collectionTourId, CollectionTourOutput output) =>
        _collection.GetCollectionTourExport(collectionTourId, output);
    public Task<CollectionTour?> GetCollectionTourById(string id) =>
        _collection.GetCollectionTourById(id);
    public Task<CollectionTour> CreateCollectionTour(string user, CollectionTour collectionTour) =>
        _collection.CreateCollectionTour(user, collectionTour);
    public Task<CollectionTour> UpdateCollectionTour(string user, string id, CollectionTour collectionTour) =>
        _collection.UpdateCollectionTour(user, id, collectionTour);
    public Task<List<string>> GetCollectionTourStreetNames(string tourId) =>
        _collection.GetCollectionTourStreetNames(tourId);
    public Task<CollectionTour> DeleteCollectionTour(string id) =>
        _collection.DeleteCollectionTour(id);
    public Task<IQueryable<RegistrationExport>> GetRegistrationsForCollectionTour(string collectionTourId) =>
        _collection.GetRegistrationsForCollectionTour(collectionTourId);
    internal Task<SavedCover> LoadCover(string? id) =>
        _collection.LoadCover(id);
    internal Task SaveCover(string? id, Guid revision, TourCover? text) =>
        _collection.SaveCover(id, revision, text);

    private readonly StreetService _streets = new(context, access, updates);
    public Task<IQueryable<StreetEntity>> GetStreetEntities() =>
        _streets.GetStreetEntities();
    public Task<IQueryable<Street>> GetStreets(Query? query = null) =>
        _streets.GetStreets(query);
    public Task<Street?> GetStreetById(string id) =>
        _streets.GetStreetById(id);
    public Task<Street> CreateStreet(string user, Street street) =>
        _streets.CreateStreet(user, street);
    public Task<Street> UpdateStreet(string user, string id, Street street) =>
        _streets.UpdateStreet(user, id, street);
    public Task<Street> DeleteStreet(string id, bool checkOnly = false) =>
        _streets.DeleteStreet(id, checkOnly);
}
