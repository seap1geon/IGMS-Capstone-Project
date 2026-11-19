using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

public sealed class GardenManagerAssignmentConfiguration : IEntityTypeConfiguration<GardenManagerAssignment>
{
    public void Configure(EntityTypeBuilder<GardenManagerAssignment> builder)
    {
        builder.HasOne(a => a.Garden).WithMany(g => g.ManagerAssignments).HasForeignKey(a => a.GardenId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(a => a.Manager).WithMany().HasForeignKey(a => a.ManagerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(a => a.Source).HasMaxLength(20).IsRequired();
        builder.Property(a => a.AssignedByUserId).HasMaxLength(450);
        builder.Property(a => a.EndedByUserId).HasMaxLength(450);
        builder.Property(a => a.EndedAt).IsConcurrencyToken();
        // One active assignment per manager and garden; ended rows stay as history.
        builder.HasIndex(a => new { a.GardenId, a.ManagerUserId }).IsUnique().HasFilter("[EndedAt] IS NULL");
        builder.HasIndex(a => new { a.ManagerUserId, a.EndedAt });
    }
}
