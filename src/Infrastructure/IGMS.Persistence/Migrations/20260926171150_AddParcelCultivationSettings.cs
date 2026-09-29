using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IGMS.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddParcelCultivationSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CultivationStatus",
                table: "Parcels",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "Growing");

            migrationBuilder.AddColumn<double>(
                name: "IrrigationThreshold",
                table: "Parcels",
                type: "float(5)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 65.0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CultivationStatus",
                table: "Parcels");

            migrationBuilder.DropColumn(
                name: "IrrigationThreshold",
                table: "Parcels");
        }
    }
}
