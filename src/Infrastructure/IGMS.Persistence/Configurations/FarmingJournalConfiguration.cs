using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

public class FarmingJournalConfiguration : IEntityTypeConfiguration<FarmingJournal>
{
    public void Configure(EntityTypeBuilder<FarmingJournal> builder)
    {
        builder.ToTable("FarmingJournals");
        builder.HasKey(j => j.Id);
        builder.Property(j => j.ActivityType).IsRequired().HasMaxLength(100);
        builder.Property(j => j.Notes).HasMaxLength(4000);
        builder.Property(j => j.PhotoUrl).HasMaxLength(500);

        builder.HasOne(j => j.Garden)
            .WithMany(g => g.FarmingJournals)
            .HasForeignKey(j => j.GardenId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(j => j.Parcel)
            .WithMany(p => p.FarmingJournals)
            .HasForeignKey(j => j.ParcelId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(j => new { j.GardenId, j.EntryDate });
    }
}
