using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Repositorio;

#nullable disable
namespace Repositorio.Migrations;

[DbContext(typeof(MyDBContext))]
[Migration("20261204210000_ConfiguracaoFreteLoja")]
public partial class ConfiguracaoFreteLoja : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ConfiguracaoLoja",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false),
                FreteFixo = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                AtualizadoEmUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_ConfiguracaoLoja", x => x.Id));
    }
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "ConfiguracaoLoja");
}
