using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Repositorio;

#nullable disable
namespace Repositorio.Migrations;

[DbContext(typeof(MyDBContext))]
[Migration("20261211090000_EmpresasEUsuariosEmpresa")]
public partial class EmpresasEUsuariosEmpresa : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Empresa",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false).Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                CNPJ = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                CPF = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                Nome_Fantasia = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Email = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                Telefone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Endereco = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                Tipo = table.Column<int>(type: "integer", nullable: false),
                DataCadastro = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Ativo = table.Column<bool>(type: "boolean", nullable: false)
            }, constraints: table => table.PrimaryKey("PK_Empresa", x => x.Id));

        migrationBuilder.CreateTable(
            name: "UsuarioEmpresa",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false).Annotation("Npgsql:ValueGenerationStrategy", Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                UsuarioId = table.Column<int>(type: "integer", nullable: false),
                EmpresaId = table.Column<int>(type: "integer", nullable: false),
                Papel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Ativo = table.Column<bool>(type: "boolean", nullable: false),
                DataVinculo = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            }, constraints: table =>
            {
                table.PrimaryKey("PK_UsuarioEmpresa", x => x.Id);
                table.ForeignKey("FK_UsuarioEmpresa_Empresa_EmpresaId", x => x.EmpresaId, "Empresa", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_UsuarioEmpresa_Usuario_UsuarioId", x => x.UsuarioId, "Usuario", "Id", onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(name: "IX_Empresa_Nome", table: "Empresa", column: "Nome");
        migrationBuilder.CreateIndex(name: "IX_UsuarioEmpresa_EmpresaId", table: "UsuarioEmpresa", column: "EmpresaId");
        migrationBuilder.CreateIndex(name: "IX_UsuarioEmpresa_UsuarioId_EmpresaId", table: "UsuarioEmpresa", columns: new[] { "UsuarioId", "EmpresaId" }, unique: true);

        // A empresa inicial preserva os dados e os acessos existentes.
        migrationBuilder.Sql("""
            INSERT INTO "Empresa" ("Nome", "CNPJ", "CPF", "Nome_Fantasia", "Email", "Telefone", "Endereco", "Tipo", "DataCadastro", "Ativo")
            VALUES ('Infinity Soluções', '', '', 'Infinity Soluções', '', '', '', 2, CURRENT_TIMESTAMP, TRUE);
            INSERT INTO "UsuarioEmpresa" ("UsuarioId", "EmpresaId", "Papel", "Ativo", "DataVinculo")
            SELECT u."Id", e."Id", CASE WHEN lower(u."Role") IN ('admin','gerente') THEN lower(u."Role") ELSE 'funcionario' END, TRUE, CURRENT_TIMESTAMP
            FROM "Usuario" u CROSS JOIN "Empresa" e
            WHERE e."Nome" = 'Infinity Soluções' AND u."TipoUsuario" = 'Interno'
            ON CONFLICT DO NOTHING;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "UsuarioEmpresa");
        migrationBuilder.DropTable(name: "Empresa");
    }
}
