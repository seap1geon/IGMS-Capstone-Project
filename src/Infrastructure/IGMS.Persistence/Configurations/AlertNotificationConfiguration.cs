using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

public sealed class AlertNotificationConfiguration : IEntityTypeConfiguration<AlertNotification>
{
    public void Configure(EntityTypeBuilder<AlertNotification> builder)
    {
        builder.HasKey(notification => new { notification.UserId, notification.AlertLogId });
        builder.HasIndex(notification => new { notification.UserId, notification.ReadAt });
        builder.HasOne(notification => notification.User).WithMany()
            .HasForeignKey(notification => notification.UserId);
        builder.HasOne(notification => notification.Alert).WithMany()
            .HasForeignKey(notification => notification.AlertLogId);
    }
}
