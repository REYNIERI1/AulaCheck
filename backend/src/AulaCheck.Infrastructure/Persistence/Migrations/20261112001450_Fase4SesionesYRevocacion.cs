using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AulaCheck.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase4SesionesYRevocacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SelloSeguridad",
                schema: "seguridad",
                table: "Usuarios",
                type: "uniqueidentifier",
                nullable: false,
                defaultValueSql: "NEWID()");

            migrationBuilder.CreateTable(
                name: "TokensRevocados",
                schema: "seguridad",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Jti = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    ExpiraEnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RevocadoEnUtc = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TokensRevocados", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TokensRevocados_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalSchema: "seguridad",
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TokensRevocados_ExpiraEnUtc",
                schema: "seguridad",
                table: "TokensRevocados",
                column: "ExpiraEnUtc");

            migrationBuilder.CreateIndex(
                name: "IX_TokensRevocados_UsuarioId_ExpiraEnUtc",
                schema: "seguridad",
                table: "TokensRevocados",
                columns: new[] { "UsuarioId", "ExpiraEnUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_TokensRevocados_Jti",
                schema: "seguridad",
                table: "TokensRevocados",
                column: "Jti",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TokensRevocados",
                schema: "seguridad");

            migrationBuilder.DropColumn(
                name: "SelloSeguridad",
                schema: "seguridad",
                table: "Usuarios");
        }
    }
}
