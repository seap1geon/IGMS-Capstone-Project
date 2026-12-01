using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

public sealed class PushDeviceConfiguration : IEntityTypeConfiguration<PushDevice>
{
    public void Configure(EntityTypeBuilder<PushDevice> builder)
    {
        builder.ToTable("PushDevices");
        builder.HasKey(device => device.Id);

        builder.Property(device => device.InstallationId).HasMaxLength(100).IsRequired();
        builder.Property(device => device.UserId).HasMaxLength(450).IsRequired();
        builder.Property(device => device.Platform).HasMaxLength(16).IsRequired();
        builder.Property(device => device.PushToken).HasMaxLength(4000).IsRequired();
        builder.Property(device => device.CreatedAt).IsRequired();
        builder.Property(device => device.UpdatedAt).IsRequired();
        builder.Property(device => device.IsActive).HasDefaultValue(true).IsRequired();

        builder.HasIndex(device => device.InstallationId).IsUnique();
        builder.HasIndex(device => new { device.UserId, device.IsActive });
        builder.HasOne(device => device.User)
            .WithMany()
            .HasForeignKey(device => device.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
