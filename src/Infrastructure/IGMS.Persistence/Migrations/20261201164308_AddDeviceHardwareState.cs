using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IGMS.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDeviceHardwareState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "HardwareLightStatus",
                table: "Devices",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HardwarePumpStatus",
                table: "Devices",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "HardwareStateUpdatedAt",
                table: "Devices",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HardwareSwitchMode",
                table: "Devices",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HardwareLightStatus",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "HardwarePumpStatus",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "HardwareStateUpdatedAt",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "HardwareSwitchMode",
                table: "Devices");
        }
    }
}
