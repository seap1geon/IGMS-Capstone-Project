using IGMS.Domain.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace IGMS.Persistence;

/// <summary>
/// EF Core database context for the IGMS system, targeting SQL Server.
/// Inherits from IdentityDbContext to support ASP.NET Core Identity tables.
/// </summary>
public class IGMSDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, string>
{
    public IGMSDbContext(DbContextOptions<IGMSDbContext> options, IConfiguration? configuration = null) : base(options)
    {
        ParcelAccessEnabled = configuration?.GetValue<bool>("ParcelAssignments:EnforceAccess") ?? false;
    }

    public bool ParcelAccessEnabled { get; }
    public DbSet<ParcelAssignment> ParcelAssignments => Set<ParcelAssignment>();
    public DbSet<GardenManagerAssignment> GardenManagerAssignments => Set<GardenManagerAssignment>();

    public DbSet<AdminAuditLog> AdminAuditLogs => Set<AdminAuditLog>();
    public DbSet<Garden> Gardens => Set<Garden>();
    public DbSet<ParcelClimateProfile> ParcelClimateProfiles => Set<ParcelClimateProfile>();
    public DbSet<Parcel> Parcels => Set<Parcel>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<IrrigationRule> IrrigationRules => Set<IrrigationRule>();
    public DbSet<IrrigationGuardSetting> IrrigationGuardSettings => Set<IrrigationGuardSetting>();
    public DbSet<IrrigationHold> IrrigationHolds => Set<IrrigationHold>();
    public DbSet<ParcelDiseaseRecord> ParcelDiseaseRecords => Set<ParcelDiseaseRecord>();
    public DbSet<TelemetryLog> TelemetryLogs => Set<TelemetryLog>();
    public DbSet<AlertLog> AlertLogs => Set<AlertLog>();
    public DbSet<AlertNotification> AlertNotifications => Set<AlertNotification>();
    public DbSet<StaffNotification> StaffNotifications => Set<StaffNotification>();
    public DbSet<IrrigationCommandLog> IrrigationCommandLogs => Set<IrrigationCommandLog>();
    public DbSet<FarmingJournal> FarmingJournals => Set<FarmingJournal>();
    public DbSet<UserRefreshToken> UserRefreshTokens => Set<UserRefreshToken>();
    public DbSet<PushDevice> PushDevices => Set<PushDevice>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Apply all entity configurations from this assembly
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IGMSDbContext).Assembly);
    }
}

