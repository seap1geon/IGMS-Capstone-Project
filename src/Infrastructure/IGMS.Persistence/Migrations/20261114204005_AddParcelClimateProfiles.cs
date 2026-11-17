using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IGMS.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddParcelClimateProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AirHumidityMeasured",
                table: "TelemetryLogs",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AirTemperatureMeasured",
                table: "TelemetryLogs",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "ClimateProfileId",
                table: "TelemetryLogs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ClimateProfileId",
                table: "AlertLogs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RecoveredAt",
                table: "AlertLogs",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ParcelClimateProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ParcelId = table.Column<int>(type: "int", nullable: false),
                    GrowthStage = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    SourceUrl = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    RecordedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Approved = table.Column<bool>(type: "bit", nullable: false),
                    EffectiveAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HighTemperatureC = table.Column<double>(type: "float", nullable: false),
                    CriticalTemperatureC = table.Column<double>(type: "float", nullable: false),
                    LowHumidityRh = table.Column<double>(type: "float", nullable: false),
                    CriticalHumidityRh = table.Column<double>(type: "float", nullable: false),
                    SustainMinutes = table.Column<int>(type: "int", nullable: false),
                    RecoveryMinutes = table.Column<int>(type: "int", nullable: false),
                    MaxSampleGapSeconds = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParcelClimateProfiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ParcelClimateProfiles_Parcels_ParcelId",
                        column: x => x.ParcelId,
                        principalTable: "Parcels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TelemetryLogs_ClimateProfileId_DeviceId_Timestamp",
                table: "TelemetryLogs",
                columns: new[] { "ClimateProfileId", "DeviceId", "Timestamp" },
                filter: "[ClimateProfileId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AlertLogs_ClimateProfileId_DeviceId_AlertType",
                table: "AlertLogs",
                columns: new[] { "ClimateProfileId", "DeviceId", "AlertType" },
                unique: true,
                filter: "[ClimateProfileId] IS NOT NULL AND [RecoveredAt] IS NULL AND [IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_ParcelClimateProfiles_ParcelId_EffectiveAt",
                table: "ParcelClimateProfiles",
                columns: new[] { "ParcelId", "EffectiveAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ParcelClimateProfiles");

            migrationBuilder.DropIndex(
                name: "IX_TelemetryLogs_ClimateProfileId_DeviceId_Timestamp",
                table: "TelemetryLogs");

            migrationBuilder.DropIndex(
                name: "IX_AlertLogs_ClimateProfileId_DeviceId_AlertType",
                table: "AlertLogs");

            migrationBuilder.DropColumn(
                name: "AirHumidityMeasured",
                table: "TelemetryLogs");

            migrationBuilder.DropColumn(
                name: "AirTemperatureMeasured",
                table: "TelemetryLogs");

            migrationBuilder.DropColumn(
                name: "ClimateProfileId",
                table: "TelemetryLogs");

            migrationBuilder.DropColumn(
                name: "ClimateProfileId",
                table: "AlertLogs");

            migrationBuilder.DropColumn(
                name: "RecoveredAt",
                table: "AlertLogs");
        }
    }
}
