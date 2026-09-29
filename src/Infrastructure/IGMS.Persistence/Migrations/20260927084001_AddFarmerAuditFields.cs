using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IGMS.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFarmerAuditFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_IrrigationCommandLogs_GardenId",
                table: "IrrigationCommandLogs");

            migrationBuilder.AddColumn<string>(
                name: "CommandSource",
                table: "IrrigationCommandLogs",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Manual");

            migrationBuilder.AddColumn<string>(
                name: "FailureReason",
                table: "IrrigationCommandLogs",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestedByUserId",
                table: "IrrigationCommandLogs",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AcknowledgedByUserId",
                table: "AlertLogs",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_IrrigationCommandLogs_GardenId_DeviceId_CommandSentAt",
                table: "IrrigationCommandLogs",
                columns: new[] { "GardenId", "DeviceId", "CommandSentAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AlertLogs_GardenId_IsAcknowledged_TriggeredAt",
                table: "AlertLogs",
                columns: new[] { "GardenId", "IsAcknowledged", "TriggeredAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_IrrigationCommandLogs_GardenId_DeviceId_CommandSentAt",
                table: "IrrigationCommandLogs");

            migrationBuilder.DropIndex(
                name: "IX_AlertLogs_GardenId_IsAcknowledged_TriggeredAt",
                table: "AlertLogs");

            migrationBuilder.DropColumn(
                name: "CommandSource",
                table: "IrrigationCommandLogs");

            migrationBuilder.DropColumn(
                name: "FailureReason",
                table: "IrrigationCommandLogs");

            migrationBuilder.DropColumn(
                name: "RequestedByUserId",
                table: "IrrigationCommandLogs");

            migrationBuilder.DropColumn(
                name: "AcknowledgedByUserId",
                table: "AlertLogs");

            migrationBuilder.CreateIndex(
                name: "IX_IrrigationCommandLogs_GardenId",
                table: "IrrigationCommandLogs",
                column: "GardenId");
        }
    }
}
