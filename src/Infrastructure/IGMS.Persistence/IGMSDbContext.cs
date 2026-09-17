using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace IGMS.Persistence;

/// <summary>
/// EF Core database context for the IGMS system, targeting SQL Server.
/// </summary>
public class IGMSDbContext : DbContext
{
    public IGMSDbContext(DbContextOptions<IGMSDbContext> options) : base(options)
    {
    }

    public DbSet<Garden> Gardens => Set<Garden>();
    public DbSet<Parcel> Parcels => Set<Parcel>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<TelemetryLog> TelemetryLogs => Set<TelemetryLog>();
    public DbSet<AlertLog> AlertLogs => Set<AlertLog>();
    public DbSet<IrrigationCommandLog> IrrigationCommandLogs => Set<IrrigationCommandLog>();
    public DbSet<FarmingJournal> FarmingJournals => Set<FarmingJournal>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Apply all entity configurations from this assembly
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IGMSDbContext).Assembly);
    }
}
