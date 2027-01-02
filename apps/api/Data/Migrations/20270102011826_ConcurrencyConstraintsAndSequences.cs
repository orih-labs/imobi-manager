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
            migrationBuilder.Sql("""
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

                    SELECT count(*) INTO duplicados
                    FROM (
                        SELECT 1
                        FROM reajustes
                        GROUP BY "ContratoId", "Competencia"
                        HAVING count(*) > 1
                    ) d;
                    IF duplicados > 0 THEN
                        RAISE EXCEPTION 'Cannot create unique reajuste competence index: % duplicate group(s)', duplicados;
                    END IF;
                END $$;
                """);

            migrationBuilder.DropIndex(
                name: "IX_reajustes_ContratoId",
                table: "reajustes");

            migrationBuilder.DropIndex(
                name: "IX_contratos_ImovelId",
                table: "contratos");

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "vistorias",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "usuarios",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "mensalidades",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "imoveis",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "documentos",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "contratos",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "cobrancas",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "IX_reajustes_ContratoId_Competencia",
                table: "reajustes",
                columns: new[] { "ContratoId", "Competencia" },
                unique: true);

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

            migrationBuilder.DropIndex(
                name: "IX_contratos_ImovelId",
                table: "contratos");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "vistorias");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "usuarios");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "mensalidades");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "imoveis");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "documentos");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "contratos");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "cobrancas");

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
