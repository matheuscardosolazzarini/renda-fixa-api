using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FixedIncome.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class F18AssetOwner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // RN-26: investimento sem dono não pode existir. A trava impede que algo seja gravado entre a
            // conferência e a mudança; ela vale até o fim da transação da migration.
            migrationBuilder.Sql("LOCK TABLE fixed_income_asset, position IN ACCESS EXCLUSIVE MODE;");

            // Falha em vez de apagar ou inventar um dono: quem decide o que fazer com os dados é a pessoa.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM fixed_income_asset) OR EXISTS (SELECT 1 FROM position) THEN
                        RAISE EXCEPTION 'Ainda há investimentos ou depósitos sem dono. Apague-os antes de migrar (docs/EXECUCAO.md). Nada foi alterado.';
                    END IF;
                END $$;
                """);

            // Sem o defaultValue que o EF gera: é a segunda trava. Sem ele o PostgreSQL recusa a coluna
            // se houver linha, em vez de dar a ela um dono vazio.
            migrationBuilder.AddColumn<Guid>(
                name: "owner_id",
                table: "fixed_income_asset",
                type: "uuid",
                nullable: false);

            migrationBuilder.CreateIndex(
                name: "IX_fixed_income_asset_owner_id",
                table: "fixed_income_asset",
                column: "owner_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_fixed_income_asset_owner_id",
                table: "fixed_income_asset");

            migrationBuilder.DropColumn(
                name: "owner_id",
                table: "fixed_income_asset");
        }
    }
}
