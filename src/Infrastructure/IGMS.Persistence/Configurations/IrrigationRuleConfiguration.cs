using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

public sealed class IrrigationRuleConfiguration : IEntityTypeConfiguration<IrrigationRule>
{
    public void Configure(EntityTypeBuilder<IrrigationRule> builder)
    {
        builder.ToTable("IrrigationRules");
        builder.HasKey(rule => rule.Id);
        builder.Property(rule => rule.OwnerUserId).IsRequired().HasMaxLength(450);
        builder.Property(rule => rule.RuleName).IsRequired().HasMaxLength(200);
        builder.Property(rule => rule.SensorMetric).IsRequired().HasMaxLength(100);
        builder.Property(rule => rule.Operator).IsRequired().HasMaxLength(10);
        builder.Property(rule => rule.TargetActuatorTypeName).IsRequired().HasMaxLength(200);
        builder.Property(rule => rule.TargetActuator).IsRequired().HasMaxLength(200);
        builder.Property(rule => rule.ScheduleType).IsRequired().HasMaxLength(100);
        builder.Property(rule => rule.GrowthStage).HasMaxLength(40);
        builder.HasIndex(rule => new { rule.OwnerUserId, rule.IsDeleted });
    }
}
