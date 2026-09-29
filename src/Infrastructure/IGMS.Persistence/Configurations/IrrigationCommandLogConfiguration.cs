using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

public class IrrigationCommandLogConfiguration : IEntityTypeConfiguration<IrrigationCommandLog>
{
    public void Configure(EntityTypeBuilder<IrrigationCommandLog> builder)
    {
        builder.ToTable("IrrigationCommandLogs");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.CommandId).IsRequired().HasMaxLength(100);
        builder.Property(c => c.DeviceId).IsRequired().HasMaxLength(100);
        builder.Property(c => c.Action).IsRequired().HasMaxLength(10);
        builder.Property(c => c.Status).IsRequired().HasMaxLength(50);
        builder.Property(c => c.CommandSource).IsRequired().HasMaxLength(20);
        builder.Property(c => c.RequestedByUserId).HasMaxLength(450);
        builder.Property(c => c.FailureReason).HasMaxLength(1000);

        builder.HasOne(c => c.Garden)
            .WithMany(g => g.IrrigationCommandLogs)
            .HasForeignKey(c => c.GardenId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => c.CommandId).IsUnique();
        builder.HasIndex(c => new { c.GardenId, c.DeviceId, c.CommandSentAt });
    }
}
