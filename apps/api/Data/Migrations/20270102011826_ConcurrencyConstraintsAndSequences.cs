using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ImobiManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ConcurrencyConstraintsAndSequences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Renovacao",
                table: "reajustes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("""
                -- Existing databases cannot distinguish historical renewals from periodic adjustments
                -- by column alone; keep the earliest row per (ContratoId, Competencia) as periodic
                -- (Renovacao = false) and mark subsequent same-month rows as Renovacao = true so every
                -- audit row is preserved and the filtered unique index applies cleanly.
                WITH ranked AS (
                    SELECT "Id",
                           ROW_NUMBER() OVER (PARTITION BY "ContratoId", "Competencia" ORDER BY "AplicadoEm", "Id") AS rn
                    FROM reajustes
                )
                UPDATE reajustes r
                SET "Renovacao" = true
                FROM ranked
                WHERE r."Id" = ranked."Id" AND ranked.rn > 1;

                DO $$
                DECLARE duplicados integer;
                BEGIN
                    SELECT count(*) INTO duplicados
                    FROM (
                        SELECT 1
                        FROM contratos
                        WHERE "Status" = 1
                        GROUP BY "ImovelId"
                        HAVING count(*) > 1
                    ) d;
                    IF duplicados > 0 THEN
                        RAISE EXCEPTION 'Cannot create unique active-contract index: % property(ies) have multiple active contracts', duplicados;
                    END IF;
                END $$;
                """);

            migrationBuilder.DropIndex(
                name: "IX_reajustes_ContratoId",
                table: "reajustes");

            migrationBuilder.DropIndex(
                name: "IX_contratos_ImovelId",
                table: "contratos");

            migrationBuilder.CreateIndex(
                name: "IX_reajustes_ContratoId_Competencia",
                table: "reajustes",
                columns: new[] { "ContratoId", "Competencia" },
                unique: true,
                filter: "\"Renovacao\" = false");

            migrationBuilder.CreateIndex(
                name: "IX_contratos_ImovelId",
                table: "contratos",
                column: "ImovelId",
                unique: true,
                filter: "\"Status\" = 1");

            migrationBuilder.Sql("""
                CREATE SEQUENCE IF NOT EXISTS imovel_codigo_seq START WITH 1 INCREMENT BY 1;
                SELECT setval(
                    'imovel_codigo_seq',
                    GREATEST(COALESCE((SELECT MAX(CAST(split_part("Codigo", '-', 2) AS bigint)) FROM imoveis WHERE "Codigo" ~ '^IM-[0-9]+$'), 0), 1),
                    EXISTS (SELECT 1 FROM imoveis WHERE "Codigo" ~ '^IM-[0-9]+$'));

                CREATE SEQUENCE IF NOT EXISTS contrato_numero_seq START WITH 1 INCREMENT BY 1;
                SELECT setval(
                    'contrato_numero_seq',
                    GREATEST(COALESCE((SELECT MAX(CAST(split_part("Numero", '-', 3) AS bigint)) FROM contratos WHERE "Numero" ~ '^CT-[0-9]+-[0-9]+$'), 0), 1),
                    EXISTS (SELECT 1 FROM contratos WHERE "Numero" ~ '^CT-[0-9]+-[0-9]+$'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP SEQUENCE IF EXISTS contrato_numero_seq;
                DROP SEQUENCE IF EXISTS imovel_codigo_seq;
                """);

            migrationBuilder.DropIndex(
                name: "IX_reajustes_ContratoId_Competencia",
                table: "reajustes");

            migrationBuilder.DropColumn(
                name: "Renovacao",
                table: "reajustes");

            migrationBuilder.DropIndex(
                name: "IX_contratos_ImovelId",
                table: "contratos");

            migrationBuilder.CreateIndex(
                name: "IX_reajustes_ContratoId",
                table: "reajustes",
                column: "ContratoId");

            migrationBuilder.CreateIndex(
                name: "IX_contratos_ImovelId",
                table: "contratos",
                column: "ImovelId");
        }
    }
}
