using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Repositorio.Migrations;

[DbContext(typeof(MyDBContext))]
[Migration("20261204010000_RegistrarAceiteTermosLGPD")]
public partial class RegistrarAceiteTermosLGPD : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(name: "AceiteTermosEmUtc", table: "Cliente", type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<string>(name: "VersaoTermosAceita", table: "Cliente", type: "character varying(30)", maxLength: 30, nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "AceiteTermosEmUtc", table: "VendaComercial", type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<string>(name: "VersaoTermosAceita", table: "VendaComercial", type: "character varying(30)", maxLength: 30, nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "AceiteTermosEmUtc", table: "Cliente");
        migrationBuilder.DropColumn(name: "VersaoTermosAceita", table: "Cliente");
        migrationBuilder.DropColumn(name: "AceiteTermosEmUtc", table: "VendaComercial");
        migrationBuilder.DropColumn(name: "VersaoTermosAceita", table: "VendaComercial");
    }
}
