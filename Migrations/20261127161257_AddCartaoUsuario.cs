using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ApiTCC.Migrations
{
    /// <inheritdoc />
    public partial class AddCartaoUsuario : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TB_CARTOES_USUARIO",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CpfUsuario = table.Column<string>(type: "nchar(11)", fixedLength: true, maxLength: 11, nullable: false),
                    Bandeira = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Tipo = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    UltimosDigitos = table.Column<string>(type: "nchar(4)", fixedLength: true, maxLength: 4, nullable: false),
                    NomeTitular = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Validade = table.Column<string>(type: "nchar(5)", fixedLength: true, maxLength: 5, nullable: false),
                    DataCriacao = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    Ativo = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_CARTOES_USUARIO", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TB_CARTOES_USUARIO_TB_USUARIOS_CpfUsuario",
                        column: x => x.CpfUsuario,
                        principalTable: "TB_USUARIOS",
                        principalColumn: "Cpf",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TB_CARTOES_USUARIO_CpfUsuario",
                table: "TB_CARTOES_USUARIO",
                column: "CpfUsuario");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TB_CARTOES_USUARIO");
        }
    }
}
