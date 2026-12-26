using ChristmasTreeManager.Data.Application;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Infrastructure;

public partial class ApplicationDbContext : DbContext
{
    public ApplicationDbContext()
    {
    }

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
    {
    }

    public DbSet<StreetEntity> Streets { get; set; }

    public DbSet<DistributionTourEntity> DistributionTours { get; set; }

    public DbSet<CollectionTourEntity> CollectionTours { get; set; }

    public DbSet<RegistrationPointEntity> RegistrationPoints { get; set; }

    public DbSet<PickupChange> PickupChanges => Set<PickupChange>();
    public DbSet<SeasonPlan> SeasonPlans => Set<SeasonPlan>();

    public DbSet<SeasonReportEntity> SeasonReports { get; set; }

    public DbSet<PayPalImportEntity> PayPalImports { get; set; }

    public DbSet<TourCoverEntity> TourCovers { get; set; }

    public DbSet<TourPassEntity> TourPasses { get; set; }

    public DbSet<RegistrationEntity> Registrations { get; set; }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<PayPalImportEntity>().HasOne(x => x.Registration).WithMany()
            .HasForeignKey(x => x.RegistrationId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<PickupChange>().HasIndex(c => new { c.Year, c.AtUtc });
        builder.Entity<RegistrationEntity>().HasIndex(r => new { r.RegistrationDate, r.CreatedAt });
        var covers = builder.Entity<TourCoverEntity>();
        covers.HasOne(x => x.CollectionTour).WithMany().HasForeignKey(x => x.CollectionTourId).OnDelete(DeleteBehavior.Cascade);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Conventions.Add(_ => new BlankTriggerAddingConvention());
    }
}