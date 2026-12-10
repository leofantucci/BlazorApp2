using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Repositorio;

#nullable disable
namespace Repositorio.Migrations;

[DbContext(typeof(MyDBContext))]
[Migration("20261210150000_DadosFinanceirosVenda")]
public partial class DadosFinanceirosVenda : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "FormaPagamento", table: "Venda", type: "text", nullable: false, defaultValue: "Não informado");
        migrationBuilder.AddColumn<double>(name: "Desconto", table: "Venda", type: "double precision", nullable: false, defaultValue: 0d);
        migrationBuilder.AddColumn<double>(name: "Frete", table: "Venda", type: "double precision", nullable: false, defaultValue: 0d);
        migrationBuilder.AddColumn<double>(name: "ValorUnitario", table: "VendaItem", type: "double precision", nullable: true);
        migrationBuilder.Sql("UPDATE \"VendaItem\" vi SET \"ValorUnitario\" = p.\"Valor_Venda\" FROM \"Produto\" p WHERE p.\"Id\" = vi.\"ProdutoId\"");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "FormaPagamento", table: "Venda");
        migrationBuilder.DropColumn(name: "Desconto", table: "Venda");
        migrationBuilder.DropColumn(name: "Frete", table: "Venda");
        migrationBuilder.DropColumn(name: "ValorUnitario", table: "VendaItem");
    }
}
