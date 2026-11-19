using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IGMS.Persistence.Migrations
{
    /// <summary>
    /// FarmManager ↔ Garden becomes many-to-many with history (GardenManagerAssignments).
    /// Existing access is preserved: gardens created by a FarmManager get a "Created" assignment and
    /// a FarmManager's AssignedGardenId becomes an "Admin" assignment. AssignedGardenId is then cleared for
    /// FarmManagers, because it now only means "the garden a Farmer belongs to".
    /// </summary>
    public partial class AddGardenManagerAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GardenManagerAssignments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GardenId = table.Column<int>(type: "int", nullable: false),
                    ManagerUserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    AssignedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EndedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GardenManagerAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GardenManagerAssignments_AspNetUsers_ManagerUserId",
                        column: x => x.ManagerUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GardenManagerAssignments_Gardens_GardenId",
                        column: x => x.GardenId,
                        principalTable: "Gardens",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GardenManagerAssignments_GardenId_ManagerUserId",
                table: "GardenManagerAssignments",
                columns: new[] { "GardenId", "ManagerUserId" },
                unique: true,
                filter: "[EndedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_GardenManagerAssignments_ManagerUserId_EndedAt",
                table: "GardenManagerAssignments",
                columns: new[] { "ManagerUserId", "EndedAt" });

            // Gardens created by a FarmManager.
            migrationBuilder.Sql(@"
INSERT INTO [GardenManagerAssignments] ([GardenId], [ManagerUserId], [Source], [AssignedByUserId], [StartedAt])
SELECT g.[Id], u.[Id], N'Created', u.[Id], g.[CreatedAt]
FROM [Gardens] g
JOIN [AspNetUsers] u ON u.[Id] = g.[CreatedBy]
WHERE g.[IsDeleted] = 0
  AND EXISTS (SELECT 1 FROM [AspNetUserRoles] ur JOIN [AspNetRoles] r ON r.[Id] = ur.[RoleId]
              WHERE ur.[UserId] = u.[Id] AND r.[Name] = N'FarmManager');");

            // Gardens assigned to a FarmManager through AssignedGardenId.
            migrationBuilder.Sql(@"
INSERT INTO [GardenManagerAssignments] ([GardenId], [ManagerUserId], [Source], [AssignedByUserId], [StartedAt])
SELECT u.[AssignedGardenId], u.[Id], N'Admin', N'migration', SYSUTCDATETIME()
FROM [AspNetUsers] u
JOIN [Gardens] g ON g.[Id] = u.[AssignedGardenId] AND g.[IsDeleted] = 0
WHERE EXISTS (SELECT 1 FROM [AspNetUserRoles] ur JOIN [AspNetRoles] r ON r.[Id] = ur.[RoleId]
              WHERE ur.[UserId] = u.[Id] AND r.[Name] = N'FarmManager')
  AND NOT EXISTS (SELECT 1 FROM [GardenManagerAssignments] a
                  WHERE a.[GardenId] = u.[AssignedGardenId] AND a.[ManagerUserId] = u.[Id] AND a.[EndedAt] IS NULL);");

            migrationBuilder.Sql(@"
UPDATE u SET u.[AssignedGardenId] = NULL
FROM [AspNetUsers] u
WHERE EXISTS (SELECT 1 FROM [AspNetUserRoles] ur JOIN [AspNetRoles] r ON r.[Id] = ur.[RoleId]
              WHERE ur.[UserId] = u.[Id] AND r.[Name] = N'FarmManager');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Restore one admin-assigned garden per FarmManager before dropping the table.
            migrationBuilder.Sql(@"
UPDATE u SET u.[AssignedGardenId] = a.[GardenId]
FROM [AspNetUsers] u
CROSS APPLY (SELECT TOP 1 x.[GardenId] FROM [GardenManagerAssignments] x
             WHERE x.[ManagerUserId] = u.[Id] AND x.[EndedAt] IS NULL AND x.[Source] = N'Admin'
             ORDER BY x.[StartedAt]) a
WHERE u.[AssignedGardenId] IS NULL;");

            migrationBuilder.DropTable(
                name: "GardenManagerAssignments");
        }
    }
}
