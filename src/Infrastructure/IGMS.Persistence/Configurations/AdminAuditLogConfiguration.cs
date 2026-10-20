using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace IGMS.Persistence.Configurations;
public class AdminAuditLogConfiguration : IEntityTypeConfiguration<AdminAuditLog>
{
    public void Configure(EntityTypeBuilder<AdminAuditLog> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Action).HasMaxLength(30).IsRequired();
        b.Property(x => x.Actor).HasMaxLength(256).IsRequired();
        b.Property(x => x.Description).HasMaxLength(2000).IsRequired();
        b.Property(x => x.IpAddress).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.Timestamp);
        b.HasIndex(x => new { x.Action, x.Timestamp });
    }
}
