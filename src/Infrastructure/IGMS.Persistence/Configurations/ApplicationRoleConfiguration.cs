using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

/// <summary>
/// EF Core configuration for ApplicationRole entity.
/// Seeds the three predefined system roles.
/// </summary>
public class ApplicationRoleConfiguration : IEntityTypeConfiguration<ApplicationRole>
{
    public void Configure(EntityTypeBuilder<ApplicationRole> builder)
    {
        builder.Property(r => r.Description)
            .HasMaxLength(500);

        // Seed default roles
        builder.HasData(
            new ApplicationRole
            {
                Id = "role-system-admin",
                Name = "SystemAdmin",
                NormalizedName = "SYSTEMADMIN",
                Description = "Full system administrator with unrestricted access."
            },
            new ApplicationRole
            {
                Id = "role-farm-manager",
                Name = "FarmManager",
                NormalizedName = "FARMMANAGER",
                Description = "Garden owner/manager who configures devices and threshold rules."
            },
            new ApplicationRole
            {
                Id = "role-farmer",
                Name = "Farmer",
                NormalizedName = "FARMER",
                Description = "Field worker who views dashboards and logs farming journals."
            }
        );
    }
}
