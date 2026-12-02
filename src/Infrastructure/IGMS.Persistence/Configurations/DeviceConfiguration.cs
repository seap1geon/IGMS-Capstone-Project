using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

public class DeviceConfiguration : IEntityTypeConfiguration<Device>
{
    public void Configure(EntityTypeBuilder<Device> builder)
    {
        builder.ToTable("Devices");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.DeviceCode).IsRequired().HasMaxLength(100);
        builder.Property(d => d.DeviceType).HasMaxLength(100);
        builder.Property(d => d.Status).IsRequired().HasMaxLength(50);
        builder.Property(d => d.FirmwareVersion).HasMaxLength(50);
        builder.Property(d => d.Description).HasMaxLength(1000);
        builder.Property(d => d.HardwareSwitchMode).HasMaxLength(20);
        builder.Property(d => d.HardwareLightStatus).HasMaxLength(20);
        builder.Property(d => d.HardwarePumpStatus).HasMaxLength(20);
        builder.Property(d => d.LightThresholdLow).HasDefaultValue(200.0);
        builder.Property(d => d.LightThresholdHigh).HasDefaultValue(500.0);
        builder.Property(d => d.IsAutoLightEnabled).HasDefaultValue(true);

        builder.HasOne(d => d.Garden)
            .WithMany(g => g.Devices)
            .HasForeignKey(d => d.GardenId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.Parcel)
            .WithMany(p => p.Devices)
            .HasForeignKey(d => d.ParcelId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(d => d.IrrigationRule)
            .WithMany(r => r.Devices)
            .HasForeignKey(d => d.IrrigationRuleId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(d => d.DeviceCode).IsUnique();
    }
}
