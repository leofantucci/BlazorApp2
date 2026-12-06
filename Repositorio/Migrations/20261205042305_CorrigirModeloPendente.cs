using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Repositorio.Migrations
{
    public partial class CorrigirModeloPendente : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ConfiguracaoLoja já existe no banco.
            // Não recriar a tabela nem perder os dados.
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Não excluir ConfiguracaoLoja ao reverter esta migration.
        }
    }
}
