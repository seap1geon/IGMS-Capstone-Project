using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IGMS.Persistence.Migrations
{
    /// <summary>
    /// Bỏ chế độ quản lý tưới ở lô. Quy tắc tưới gắn vào thiết bị như trước:
    /// thiết bị dùng quy tắc mẫu "Sâm NL" là tự động theo giai đoạn, dùng quy tắc tùy chỉnh là thủ công.
    /// Lô chỉ giữ loại lô và ngày trồng để xác định giai đoạn sinh trưởng.
    /// </summary>
    public partial class MoveIrrigationModeToDevice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "IrrigationMode", table: "Parcels");
            migrationBuilder.DropColumn(name: "IrrigationModeOwnerUserId", table: "Parcels");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IrrigationMode",
                table: "Parcels",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Manual");

            migrationBuilder.AddColumn<string>(
                name: "IrrigationModeOwnerUserId",
                table: "Parcels",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);
        }
    }
}
