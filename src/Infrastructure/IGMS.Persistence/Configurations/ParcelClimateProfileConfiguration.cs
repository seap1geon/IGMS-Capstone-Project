using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

public sealed class ParcelClimateProfileConfiguration : IEntityTypeConfiguration<ParcelClimateProfile>
{
    public void Configure(EntityTypeBuilder<ParcelClimateProfile> builder)
    {
        builder.HasOne(p => p.Parcel).WithMany().HasForeignKey(p => p.ParcelId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(p => p.GrowthStage).HasMaxLength(120);
        builder.Property(p => p.SourceUrl).HasMaxLength(1000);
        builder.Property(p => p.RecordedByUserId).HasMaxLength(450);
        builder.HasIndex(p => new { p.ParcelId, p.EffectiveAt });
    }
}
