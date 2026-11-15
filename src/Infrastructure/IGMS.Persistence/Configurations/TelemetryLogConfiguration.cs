using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

public class TelemetryLogConfiguration : IEntityTypeConfiguration<TelemetryLog>
{
    public void Configure(EntityTypeBuilder<TelemetryLog> builder)
    {
        builder.ToTable("TelemetryLogs");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.DeviceId).IsRequired().HasMaxLength(100);
        builder.Property(t => t.SoilMoisture).HasPrecision(5, 2);
        builder.Property(t => t.AirTemp).HasPrecision(5, 2);
        builder.Property(t => t.AirHumidity).HasPrecision(5, 2);
        builder.Property(t => t.LightLux).HasPrecision(8, 2);
        builder.Property(t => t.DataSource).IsRequired().HasMaxLength(20).HasDefaultValue("Unknown");

        builder.HasOne(t => t.Garden)
            .WithMany(g => g.TelemetryLogs)
            .HasForeignKey(t => t.GardenId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(t => new { t.GardenId, t.Timestamp });
        builder.HasIndex(t => new { t.DeviceId, t.Timestamp });
        builder.HasIndex(t => new { t.ClimateProfileId, t.DeviceId, t.Timestamp })
            .HasFilter("[ClimateProfileId] IS NOT NULL");
    }
}
