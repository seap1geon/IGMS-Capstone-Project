using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IGMS.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddParcelFarmerAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ParcelId",
                table: "TelemetryLogs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ParcelId",
                table: "IrrigationCommandLogs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ParcelId",
                table: "AlertLogs",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ParcelAssignments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ParcelId = table.Column<int>(type: "int", nullable: false),
                    FarmerId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    AssignedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EndedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParcelAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ParcelAssignments_AspNetUsers_FarmerId",
                        column: x => x.FarmerId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ParcelAssignments_Parcels_ParcelId",
                        column: x => x.ParcelId,
                        principalTable: "Parcels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ParcelAssignments_FarmerId_EndedAt",
                table: "ParcelAssignments",
                columns: new[] { "FarmerId", "EndedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ParcelAssignments_ParcelId",
                table: "ParcelAssignments",
                column: "ParcelId",
                unique: true,
                filter: "[EndedAt] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ParcelAssignments");

            migrationBuilder.DropColumn(
                name: "ParcelId",
                table: "TelemetryLogs");

            migrationBuilder.DropColumn(
                name: "ParcelId",
                table: "IrrigationCommandLogs");

            migrationBuilder.DropColumn(
                name: "ParcelId",
                table: "AlertLogs");
        }
    }
}
