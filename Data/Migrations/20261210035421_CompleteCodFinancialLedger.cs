using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class CompleteCodFinancialLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CodCollected",
                table: "ThanhToan",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CodExpected",
                table: "ThanhToan",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CodJourneyId",
                table: "ThanhToan",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CodRevision",
                table: "ThanhToan",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "ThanhToan",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.CreateTable(
                name: "ChungTuCOD",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Fingerprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ConfirmedBy = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConfirmedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Responsible = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    Plan = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Proof = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    AllowShiftClose = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChungTuCOD", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChungTuCOD_NhanVien_ConfirmedBy",
                        column: x => x.ConfirmedBy,
                        principalTable: "NhanVien",
                        principalColumn: "MaNhanVien",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChungTuCOD_NhanVien_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "NhanVien",
                        principalColumn: "MaNhanVien",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PhanBoCOD",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DocumentId = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PaymentId = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Actual = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Revision = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhanBoCOD", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PhanBoCOD_ChungTuCOD_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "ChungTuCOD",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhanBoCOD_ThanhToan_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "ThanhToan",
                        principalColumn: "MaThanhToan",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ThanhToan_CodJourneyId",
                table: "ThanhToan",
                column: "CodJourneyId");

            migrationBuilder.CreateIndex(
                name: "IX_ChungTuCOD_ConfirmedBy",
                table: "ChungTuCOD",
                column: "ConfirmedBy");

            migrationBuilder.CreateIndex(
                name: "IX_ChungTuCOD_CreatedBy",
                table: "ChungTuCOD",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_ChungTuCOD_RequestId",
                table: "ChungTuCOD",
                column: "RequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PhanBoCOD_DocumentId_PaymentId",
                table: "PhanBoCOD",
                columns: new[] { "DocumentId", "PaymentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PhanBoCOD_PaymentId",
                table: "PhanBoCOD",
                column: "PaymentId");

            migrationBuilder.AddForeignKey(
                name: "FK_ThanhToan_HanhTrinhDonHang_CodJourneyId",
                table: "ThanhToan",
                column: "CodJourneyId",
                principalTable: "HanhTrinhDonHang",
                principalColumn: "MaHanhTrinh",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("THROW 51000, N'COD evidence and payment history must be preserved; restore a verified backup or use a forward migration.', 1;");
        }
    }
}
