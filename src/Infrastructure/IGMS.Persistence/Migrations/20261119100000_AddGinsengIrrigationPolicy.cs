using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IGMS.Persistence.Migrations
{
    /// <summary>
    /// Chính sách tưới theo sâm Ngọc Linh:
    /// - Lô có loại lô, ngày trồng và chế độ quản lý (Manual giữ nguyên hành vi cũ, Auto đổi quy tắc theo giai đoạn).
    /// - Quy tắc có giai đoạn sinh trưởng (null = quy tắc tùy chỉnh như trước).
    /// - Điều kiện tự dừng tưới, lịch sử khóa tưới và sổ theo dõi bệnh hại của lô.
    /// Dữ liệu cũ không đổi: mọi lô hiện có mặc định Manual, mọi quy tắc hiện có là quy tắc tùy chỉnh.
    /// </summary>
    public partial class AddGinsengIrrigationPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ParcelType",
                table: "Parcels",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Main");

            migrationBuilder.AddColumn<DateTime>(
                name: "PlantedOn",
                table: "Parcels",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IrrigationMode",
                table: "Parcels",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Manual");

            migrationBuilder.AddColumn<string>(
                name: "IrrigationModeOwnerUserId",
                table: "Parcels",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GrowthStage",
                table: "IrrigationRules",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "IrrigationGuardSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OwnerUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    GuardType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    TriggerValue = table.Column<double>(type: "float", nullable: false),
                    SecondaryValue = table.Column<double>(type: "float", nullable: true),
                    ReleaseValue = table.Column<double>(type: "float", nullable: false),
                    SustainMinutes = table.Column<int>(type: "int", nullable: false),
                    StartHour = table.Column<int>(type: "int", nullable: true),
                    EndHour = table.Column<int>(type: "int", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IrrigationGuardSettings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IrrigationGuardSettings_OwnerUserId_GuardType",
                table: "IrrigationGuardSettings",
                columns: new[] { "OwnerUserId", "GuardType" },
                unique: true);

            migrationBuilder.CreateTable(
                name: "IrrigationHolds",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DeviceId = table.Column<int>(type: "int", nullable: false),
                    GardenId = table.Column<int>(type: "int", nullable: false),
                    ParcelId = table.Column<int>(type: "int", nullable: true),
                    GuardType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EndReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ManualOverrideCount = table.Column<int>(type: "int", nullable: false),
                    LastManualOverrideAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastManualOverrideBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IrrigationHolds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IrrigationHolds_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IrrigationHolds_DeviceId_EndedAt",
                table: "IrrigationHolds",
                columns: new[] { "DeviceId", "EndedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_IrrigationHolds_ParcelId_EndedAt",
                table: "IrrigationHolds",
                columns: new[] { "ParcelId", "EndedAt" });

            migrationBuilder.CreateTable(
                name: "ParcelDiseaseRecords",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ParcelId = table.Column<int>(type: "int", nullable: false),
                    DiseaseCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    DetectedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AffectedPlants = table.Column<int>(type: "int", nullable: true),
                    Severity = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Measures = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RecordedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolvedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ResolutionNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParcelDiseaseRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ParcelDiseaseRecords_Parcels_ParcelId",
                        column: x => x.ParcelId,
                        principalTable: "Parcels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ParcelDiseaseRecords_ParcelId_Status",
                table: "ParcelDiseaseRecords",
                columns: new[] { "ParcelId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "IrrigationGuardSettings");
            migrationBuilder.DropTable(name: "IrrigationHolds");
            migrationBuilder.DropTable(name: "ParcelDiseaseRecords");

            migrationBuilder.DropColumn(name: "ParcelType", table: "Parcels");
            migrationBuilder.DropColumn(name: "PlantedOn", table: "Parcels");
            migrationBuilder.DropColumn(name: "IrrigationMode", table: "Parcels");
            migrationBuilder.DropColumn(name: "IrrigationModeOwnerUserId", table: "Parcels");
            migrationBuilder.DropColumn(name: "GrowthStage", table: "IrrigationRules");
        }
    }
}
