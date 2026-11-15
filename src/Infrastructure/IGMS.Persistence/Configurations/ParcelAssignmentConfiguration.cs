using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

public sealed class ParcelAssignmentConfiguration : IEntityTypeConfiguration<ParcelAssignment>
{
    public void Configure(EntityTypeBuilder<ParcelAssignment> builder)
    {
        builder.HasOne(a => a.Parcel).WithMany(p => p.Assignments).HasForeignKey(a => a.ParcelId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(a => a.Farmer).WithMany().HasForeignKey(a => a.FarmerId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(a => a.AssignedByUserId).HasMaxLength(450);
        builder.Property(a => a.EndedByUserId).HasMaxLength(450);
        builder.Property(a => a.EndedAt).IsConcurrencyToken();
        builder.HasIndex(a => a.ParcelId).IsUnique().HasFilter("[EndedAt] IS NULL");
        builder.HasIndex(a => new { a.FarmerId, a.EndedAt });
    }
}
