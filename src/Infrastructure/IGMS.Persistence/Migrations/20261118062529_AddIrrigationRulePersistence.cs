using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IGMS.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIrrigationRulePersistence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "IrrigationRuleId",
                table: "Devices",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "IrrigationRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OwnerUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    RuleName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SensorMetric = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Operator = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    ThresholdValue = table.Column<double>(type: "float", nullable: false),
                    ActuatorTypeId = table.Column<int>(type: "int", nullable: false),
                    TargetActuatorTypeName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TargetActuator = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    RelayId = table.Column<int>(type: "int", nullable: false),
                    ScheduleType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DryThreshold = table.Column<double>(type: "float", nullable: false),
                    WetThreshold = table.Column<double>(type: "float", nullable: false),
                    PumpDurationSeconds = table.Column<int>(type: "int", nullable: false),
                    CooldownSeconds = table.Column<int>(type: "int", nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    IsSynced = table.Column<bool>(type: "bit", nullable: false),
                    LastSyncedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastTriggered = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IrrigationRules", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Devices_IrrigationRuleId",
                table: "Devices",
                column: "IrrigationRuleId");

            migrationBuilder.CreateIndex(
                name: "IX_IrrigationRules_OwnerUserId_IsDeleted",
                table: "IrrigationRules",
                columns: new[] { "OwnerUserId", "IsDeleted" });

            migrationBuilder.AddForeignKey(
                name: "FK_Devices_IrrigationRules_IrrigationRuleId",
                table: "Devices",
                column: "IrrigationRuleId",
                principalTable: "IrrigationRules",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Devices_IrrigationRules_IrrigationRuleId",
                table: "Devices");

            migrationBuilder.DropTable(
                name: "IrrigationRules");

            migrationBuilder.DropIndex(
                name: "IX_Devices_IrrigationRuleId",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "IrrigationRuleId",
                table: "Devices");
        }
    }
}
