using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Repositorio.Migrations;

[DbContext(typeof(MyDBContext))]
[Migration("20261128010000_AumentarLimiteQrCodePix")]
public partial class AumentarLimiteQrCodePix : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "PixQrCodeBase64", table: "Pagamento",
            type: "character varying(100000)", maxLength: 100000, nullable: true,
            oldClrType: typeof(string), oldType: "character varying(12000)",
            oldMaxLength: 12000, oldNullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "PixQrCodeBase64", table: "Pagamento",
            type: "character varying(12000)", maxLength: 12000, nullable: true,
            oldClrType: typeof(string), oldType: "character varying(100000)",
            oldMaxLength: 100000, oldNullable: true);
    }
}
