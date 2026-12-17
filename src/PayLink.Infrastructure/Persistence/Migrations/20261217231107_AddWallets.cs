using System;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayLink.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWallets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "wallet",
                columns: table => new
                {
                    wallet_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    owner_user_id = table.Column<long>(type: "bigint", nullable: false),
                    owner_type = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    available_balance = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    held_balance = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    row_version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wallet", x => x.wallet_id);
                });

            migrationBuilder.CreateTable(
                name: "ledger_entry",
                columns: table => new
                {
                    entry_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    wallet_id = table.Column<long>(type: "bigint", nullable: false),
                    entry_type = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    direction = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    balance_bucket = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    balance_after = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    reference = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ledger_entry", x => x.entry_id);
                    table.ForeignKey(
                        name: "FK_ledger_entry_wallet_wallet_id",
                        column: x => x.wallet_id,
                        principalTable: "wallet",
                        principalColumn: "wallet_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "wallet",
                columns: new[] { "wallet_id", "available_balance", "held_balance", "owner_user_id", "owner_type" },
                values: new object[] { 1L, 0m, 0m, 0L, "System" });

            migrationBuilder.CreateIndex(
                name: "ux_ledger_entry_reference",
                table: "ledger_entry",
                columns: new[] { "wallet_id", "entry_type", "balance_bucket", "reference" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ledger_entry");

            migrationBuilder.DropTable(
                name: "wallet");
        }
    }
}