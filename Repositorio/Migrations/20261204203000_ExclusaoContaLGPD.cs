using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Repositorio;

#nullable disable
namespace Repositorio.Migrations;

[DbContext(typeof(MyDBContext))]
[Migration("20261204203000_ExclusaoContaLGPD")]
public partial class ExclusaoContaLGPD : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(name: "Ativo", table: "Usuario", type: "boolean", nullable: false, defaultValue: true);
        migrationBuilder.AddColumn<DateTime>(name: "ExcluidoEm", table: "Usuario", type: "timestamp with time zone", nullable: true);
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "Ativo", table: "Usuario");
        migrationBuilder.DropColumn(name: "ExcluidoEm", table: "Usuario");
    }
}
