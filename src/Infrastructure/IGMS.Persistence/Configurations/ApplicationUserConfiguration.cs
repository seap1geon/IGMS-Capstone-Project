using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

/// <summary>
/// EF Core configuration for ApplicationUser entity.
/// Configures the relationship between User and Garden (AssignedGardenId).
/// </summary>
public class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.Property(u => u.InvitationTokenHash).HasMaxLength(64);
        builder.Property(u => u.FullName)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(u => u.AvatarUrl)
            .HasMaxLength(500);

        builder.Property(u => u.RefreshToken)
            .HasMaxLength(500);

        // Relationship: User belongs to an optional Garden
        builder.HasOne(u => u.AssignedGarden)
            .WithMany()
            .HasForeignKey(u => u.AssignedGardenId)
            .OnDelete(DeleteBehavior.SetNull);

        // Relationship: User has many FarmingJournals
        builder.HasMany(u => u.FarmingJournals)
            .WithOne(j => j.User)
            .HasForeignKey(j => j.UserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
