using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IGMS.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddParcelDeviceAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ParcelId",
                table: "Devices",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Devices_ParcelId",
                table: "Devices",
                column: "ParcelId");

            migrationBuilder.AddForeignKey(
                name: "FK_Devices_Parcels_ParcelId",
                table: "Devices",
                column: "ParcelId",
                principalTable: "Parcels",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Devices_Parcels_ParcelId",
                table: "Devices");

            migrationBuilder.DropIndex(
                name: "IX_Devices_ParcelId",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "ParcelId",
                table: "Devices");
        }
    }
}
