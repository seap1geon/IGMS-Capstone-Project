using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

/// <summary>
/// EF Core configuration for UserRefreshToken entity.
/// Configures relationship with ApplicationUser and indexes for token lookup.
/// </summary>
public class UserRefreshTokenConfiguration : IEntityTypeConfiguration<UserRefreshToken>
{
    public void Configure(EntityTypeBuilder<UserRefreshToken> builder)
    {
        builder.ToTable("UserRefreshTokens");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.Token)
            .IsRequired()
            .HasMaxLength(500);

        builder.Property(t => t.UserId)
            .IsRequired()
            .HasMaxLength(450);

        builder.Property(t => t.CreatedByIp)
            .HasMaxLength(100);

        builder.Property(t => t.RevokedByIp)
            .HasMaxLength(100);

        builder.Property(t => t.ReplacedByToken)
            .HasMaxLength(500);

        builder.Property(t => t.DeviceInfo)
            .HasMaxLength(250);

        // Index on Token for fast validation
        builder.HasIndex(t => t.Token);

        // Relationship: User has many RefreshTokens
        builder.HasOne(t => t.User)
            .WithMany(u => u.RefreshTokens)
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
