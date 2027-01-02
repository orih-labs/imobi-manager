using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ImobiManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class NotificationLogPessoaId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_notification_logs_MensalidadeId_Type_Date",
                table: "notification_logs");

            migrationBuilder.AddColumn<int>(
                name: "PessoaId",
                table: "notification_logs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_notification_logs_MensalidadeId_PessoaId_Type_Date",
                table: "notification_logs",
                columns: new[] { "MensalidadeId", "PessoaId", "Type", "Date" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_notification_logs_MensalidadeId_PessoaId_Type_Date",
                table: "notification_logs");

            migrationBuilder.DropColumn(
                name: "PessoaId",
                table: "notification_logs");

            migrationBuilder.Sql("""
                DELETE FROM notification_logs a
                USING notification_logs b
                WHERE a."Id" > b."Id"
                  AND a."MensalidadeId" = b."MensalidadeId"
                  AND a."Type" = b."Type"
                  AND a."Date" = b."Date";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_notification_logs_MensalidadeId_Type_Date",
                table: "notification_logs",
                columns: new[] { "MensalidadeId", "Type", "Date" },
                unique: true);
        }
    }
}
