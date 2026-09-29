using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

public class AlertLogConfiguration : IEntityTypeConfiguration<AlertLog>
{
    public void Configure(EntityTypeBuilder<AlertLog> builder)
    {
        builder.ToTable("AlertLogs");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.DeviceId).HasMaxLength(100);
        builder.Property(a => a.AlertType).IsRequired().HasMaxLength(100);
        builder.Property(a => a.Message).IsRequired().HasMaxLength(1000);
        builder.Property(a => a.Severity).IsRequired().HasMaxLength(50);
        builder.Property(a => a.AcknowledgedByUserId).HasMaxLength(450);

        builder.HasOne(a => a.Garden)
            .WithMany(g => g.AlertLogs)
            .HasForeignKey(a => a.GardenId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => new { a.GardenId, a.TriggeredAt });
        builder.HasIndex(a => new { a.GardenId, a.IsAcknowledged, a.TriggeredAt });
    }
}
