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
    public DbSet<FlyerResult> FlyerResults => Set<FlyerResult>();
    public DbSet<FlyerRoute> FlyerRoutes => Set<FlyerRoute>();
    public DbSet<CampaignTask> CampaignTasks => Set<CampaignTask>();
    public DbSet<TaskAttachment> TaskAttachments => Set<TaskAttachment>();

    public DbSet<CollectionTourEntity> CollectionTours { get; set; }

    public DbSet<RegistrationPointEntity> RegistrationPoints { get; set; }

    public DbSet<DispatchEntry> DispatchEntries => Set<DispatchEntry>();
    public DbSet<RunAssignment> RunAssignments => Set<RunAssignment>();
    public DbSet<PickupChange> PickupChanges => Set<PickupChange>();
    public DbSet<SeasonPlan> SeasonPlans => Set<SeasonPlan>();

    public DbSet<SeasonReportEntity> SeasonReports { get; set; }

    public DbSet<PayPalImportEntity> PayPalImports { get; set; }
    public DbSet<PayPalInquiry> PayPalInquiries => Set<PayPalInquiry>();

    public DbSet<TourCoverEntity> TourCovers { get; set; }

    public DbSet<TourPassEntity> TourPasses { get; set; }

    public DbSet<RegistrationPart> RegistrationParts => Set<RegistrationPart>();
    public DbSet<RegistrationEntity> Registrations { get; set; }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<FlyerResult>().HasKey(r => new { r.Year, r.TourId });
        builder.Entity<FlyerRoute>().HasKey(r => new { r.Year, r.TourId });
        builder.Entity<CampaignTask>().HasIndex(t => new { t.Year, t.Position });
        builder.Entity<TaskAttachment>().HasOne<CampaignTask>().WithMany()
            .HasForeignKey(f => f.TaskId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<RegistrationPart>().HasOne(p => p.Registration).WithMany()
            .HasForeignKey(p => p.RegistrationId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<RegistrationPart>().HasOne(p => p.RegistrationPoint).WithMany()
            .HasForeignKey(p => p.RegistrationPointId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<PayPalImportEntity>().HasOne(x => x.Registration).WithMany()
            .HasForeignKey(x => x.RegistrationId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<RegistrationEntity>().HasOne(r => r.Assignment).WithOne()
            .HasForeignKey<RunAssignment>(a => a.RegistrationId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<RunAssignment>().HasOne(a => a.Tour).WithMany()
            .HasForeignKey(a => a.TourId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<DispatchEntry>().HasIndex(e => new { e.Year, e.TourId, e.Id });
        builder.Entity<DispatchEntry>().HasIndex(e => e.ReplyTo).IsUnique();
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