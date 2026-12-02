using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class UpdateAddressFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AddressType",
                table: "DonHang",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DistrictCode",
                table: "DonHang",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DistrictName",
                table: "DonHang",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProvinceCode",
                table: "DonHang",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProvinceName",
                table: "DonHang",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WardCode",
                table: "DonHang",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WardName",
                table: "DonHang",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AddressType",
                table: "DonHang");

            migrationBuilder.DropColumn(
                name: "DistrictCode",
                table: "DonHang");

            migrationBuilder.DropColumn(
                name: "DistrictName",
                table: "DonHang");

            migrationBuilder.DropColumn(
                name: "ProvinceCode",
                table: "DonHang");

            migrationBuilder.DropColumn(
                name: "ProvinceName",
                table: "DonHang");

            migrationBuilder.DropColumn(
                name: "WardCode",
                table: "DonHang");

            migrationBuilder.DropColumn(
                name: "WardName",
                table: "DonHang");
        }
    }
}
