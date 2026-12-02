using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IGMS.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDeviceLightThresholds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsAutoLightEnabled",
                table: "Devices",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<double>(
                name: "LightThresholdHigh",
                table: "Devices",
                type: "float",
                nullable: false,
                defaultValue: 500.0);

            migrationBuilder.AddColumn<double>(
                name: "LightThresholdLow",
                table: "Devices",
                type: "float",
                nullable: false,
                defaultValue: 200.0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsAutoLightEnabled",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "LightThresholdHigh",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "LightThresholdLow",
                table: "Devices");
        }
    }
}
