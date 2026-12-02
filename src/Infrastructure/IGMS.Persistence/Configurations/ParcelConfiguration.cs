using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

public class ParcelConfiguration : IEntityTypeConfiguration<Parcel>
{
    public void Configure(EntityTypeBuilder<Parcel> builder)
    {
        builder.ToTable("Parcels");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Name).IsRequired().HasMaxLength(200);
        builder.Property(p => p.PlantCount);
        builder.Property(p => p.SoilType).HasMaxLength(100);
        builder.Property(p => p.Description).HasMaxLength(1000);
        builder.Property(p => p.IrrigationThreshold).HasPrecision(5, 2).HasDefaultValue(65d);
        builder.Property(p => p.CultivationStatus).IsRequired().HasMaxLength(50).HasDefaultValue("Growing");
        builder.Property(p => p.ParcelType).IsRequired().HasMaxLength(20).HasDefaultValue("Main");

        builder.HasOne(p => p.Garden)
            .WithMany(g => g.Parcels)
            .HasForeignKey(p => p.GardenId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
