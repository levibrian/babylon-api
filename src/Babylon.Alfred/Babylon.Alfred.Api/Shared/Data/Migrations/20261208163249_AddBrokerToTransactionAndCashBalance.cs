using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Babylon.Alfred.Api.Shared.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBrokerToTransactionAndCashBalance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_cash_balances",
                table: "cash_balances");

            // Nullable first (data-model.md migration rules), backfilled below, then tightened to NOT NULL.
            migrationBuilder.AddColumn<string>(
                name: "Broker",
                table: "transactions",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Broker",
                table: "cash_balances",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.Sql("UPDATE transactions SET \"Broker\" = 'Trade Republic' WHERE \"Broker\" IS NULL;");
            migrationBuilder.Sql("UPDATE cash_balances SET \"Broker\" = 'Trade Republic' WHERE \"Broker\" IS NULL;");

            migrationBuilder.AlterColumn<string>(
                name: "Broker",
                table: "transactions",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Broker",
                table: "cash_balances",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50,
                oldNullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_cash_balances",
                table: "cash_balances",
                columns: new[] { "UserId", "Broker" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_cash_balances",
                table: "cash_balances");

            migrationBuilder.DropColumn(
                name: "Broker",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "Broker",
                table: "cash_balances");

            migrationBuilder.AddPrimaryKey(
                name: "PK_cash_balances",
                table: "cash_balances",
                column: "UserId");
        }
    }
}
