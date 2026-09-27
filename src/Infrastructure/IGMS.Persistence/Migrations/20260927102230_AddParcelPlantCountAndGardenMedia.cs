using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IGMS.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddParcelPlantCountAndGardenMedia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PlantCount",
                table: "Parcels",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MediaPath",
                table: "Gardens",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PlantCount",
                table: "Parcels");

            migrationBuilder.DropColumn(
                name: "MediaPath",
                table: "Gardens");
        }
    }
}
