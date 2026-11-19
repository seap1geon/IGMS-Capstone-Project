using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IGMS.Persistence.Configurations;

public sealed class IrrigationGuardSettingConfiguration : IEntityTypeConfiguration<IrrigationGuardSetting>
{
    public void Configure(EntityTypeBuilder<IrrigationGuardSetting> builder)
    {
        builder.ToTable("IrrigationGuardSettings");
        builder.HasKey(setting => setting.Id);
        builder.Property(setting => setting.OwnerUserId).IsRequired().HasMaxLength(450);
        builder.Property(setting => setting.GuardType).IsRequired().HasMaxLength(30);
        builder.HasIndex(setting => new { setting.OwnerUserId, setting.GuardType }).IsUnique();
    }
}

public sealed class IrrigationHoldConfiguration : IEntityTypeConfiguration<IrrigationHold>
{
    public void Configure(EntityTypeBuilder<IrrigationHold> builder)
    {
        builder.ToTable("IrrigationHolds");
        builder.HasKey(hold => hold.Id);
        builder.Property(hold => hold.GuardType).IsRequired().HasMaxLength(30);
        builder.Property(hold => hold.Reason).IsRequired().HasMaxLength(500);
        builder.Property(hold => hold.EndReason).HasMaxLength(300);
        builder.Property(hold => hold.LastManualOverrideBy).HasMaxLength(450);
        builder.HasOne(hold => hold.Device).WithMany().HasForeignKey(hold => hold.DeviceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(hold => new { hold.DeviceId, hold.EndedAt });
        builder.HasIndex(hold => new { hold.ParcelId, hold.EndedAt });
    }
}

public sealed class ParcelDiseaseRecordConfiguration : IEntityTypeConfiguration<ParcelDiseaseRecord>
{
    public void Configure(EntityTypeBuilder<ParcelDiseaseRecord> builder)
    {
        builder.ToTable("ParcelDiseaseRecords");
        builder.HasKey(record => record.Id);
        builder.Property(record => record.DiseaseCode).IsRequired().HasMaxLength(40);
        builder.Property(record => record.Severity).IsRequired().HasMaxLength(20);
        builder.Property(record => record.Measures).HasMaxLength(1000);
        builder.Property(record => record.Status).IsRequired().HasMaxLength(20);
        builder.Property(record => record.RecordedByUserId).IsRequired().HasMaxLength(450);
        builder.Property(record => record.ResolvedByUserId).HasMaxLength(450);
        builder.Property(record => record.ResolutionNote).HasMaxLength(500);
        builder.HasOne(record => record.Parcel).WithMany().HasForeignKey(record => record.ParcelId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(record => new { record.ParcelId, record.Status });
    }
}
