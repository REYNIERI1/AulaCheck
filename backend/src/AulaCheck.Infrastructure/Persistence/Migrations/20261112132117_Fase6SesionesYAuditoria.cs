using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AulaCheck.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase6SesionesYAuditoria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SesionesClase_Estado",
                schema: "academico",
                table: "SesionesClase");

            migrationBuilder.AddColumn<bool>(
                name: "ParametrosPersonalizados",
                schema: "academico",
                table: "SesionesClase",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "SerieId",
                schema: "academico",
                table: "SesionesClase",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PorcentajeMinimoPredeterminado",
                schema: "academico",
                table: "Asignaturas",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 75m);

            migrationBuilder.AddColumn<int>(
                name: "ToleranciaMinutosPredeterminada",
                schema: "academico",
                table: "Asignaturas",
                type: "int",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.CreateTable(
                name: "AuditoriaSesiones",
                schema: "academico",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SesionClaseId = table.Column<int>(type: "int", nullable: false),
                    Accion = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    FechaUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Detalle = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditoriaSesiones", x => x.Id);
                    table.CheckConstraint("CK_AuditoriaSesiones_Accion", "[Accion] COLLATE Latin1_General_100_BIN2 IN (N'Creada', N'Modificada', N'Iniciada', N'Finalizada', N'Cancelada') AND DATALENGTH([Accion]) = DATALENGTH(RTRIM([Accion]))");
                    table.ForeignKey(
                        name: "FK_AuditoriaSesiones_SesionesClase_SesionClaseId",
                        column: x => x.SesionClaseId,
                        principalSchema: "academico",
                        principalTable: "SesionesClase",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AuditoriaSesiones_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalSchema: "seguridad",
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SesionesClase_SerieId",
                schema: "academico",
                table: "SesionesClase",
                column: "SerieId");

            migrationBuilder.CreateIndex(
                name: "UX_SesionesClase_Asignatura_Inicio",
                schema: "academico",
                table: "SesionesClase",
                columns: new[] { "AsignaturaId", "InicioProgramadoUtc" },
                unique: true,
                filter: "[Estado] <> N'Cancelada'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SesionesClase_Estado",
                schema: "academico",
                table: "SesionesClase",
                sql: "[Estado] COLLATE Latin1_General_100_BIN2 IN (N'Programada', N'EnCurso', N'Finalizada', N'Procesada', N'Cancelada') AND DATALENGTH([Estado]) = DATALENGTH(RTRIM([Estado]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asignaturas_PorcentajeMinimoPredeterminado",
                schema: "academico",
                table: "Asignaturas",
                sql: "[PorcentajeMinimoPredeterminado] BETWEEN 0 AND 100");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asignaturas_ToleranciaMinutosPredeterminada",
                schema: "academico",
                table: "Asignaturas",
                sql: "[ToleranciaMinutosPredeterminada] BETWEEN 0 AND 60");

            migrationBuilder.CreateIndex(
                name: "IX_AuditoriaSesiones_FechaUtc",
                schema: "academico",
                table: "AuditoriaSesiones",
                column: "FechaUtc");

            migrationBuilder.CreateIndex(
                name: "IX_AuditoriaSesiones_SesionClaseId_FechaUtc",
                schema: "academico",
                table: "AuditoriaSesiones",
                columns: new[] { "SesionClaseId", "FechaUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditoriaSesiones_UsuarioId_FechaUtc",
                schema: "academico",
                table: "AuditoriaSesiones",
                columns: new[] { "UsuarioId", "FechaUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuditoriaSesiones",
                schema: "academico");

            migrationBuilder.DropIndex(
                name: "IX_SesionesClase_SerieId",
                schema: "academico",
                table: "SesionesClase");

            migrationBuilder.DropIndex(
                name: "UX_SesionesClase_Asignatura_Inicio",
                schema: "academico",
                table: "SesionesClase");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SesionesClase_Estado",
                schema: "academico",
                table: "SesionesClase");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asignaturas_PorcentajeMinimoPredeterminado",
                schema: "academico",
                table: "Asignaturas");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asignaturas_ToleranciaMinutosPredeterminada",
                schema: "academico",
                table: "Asignaturas");

            migrationBuilder.DropColumn(
                name: "ParametrosPersonalizados",
                schema: "academico",
                table: "SesionesClase");

            migrationBuilder.DropColumn(
                name: "SerieId",
                schema: "academico",
                table: "SesionesClase");

            migrationBuilder.DropColumn(
                name: "PorcentajeMinimoPredeterminado",
                schema: "academico",
                table: "Asignaturas");

            migrationBuilder.DropColumn(
                name: "ToleranciaMinutosPredeterminada",
                schema: "academico",
                table: "Asignaturas");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SesionesClase_Estado",
                schema: "academico",
                table: "SesionesClase",
                sql: "[Estado] COLLATE Latin1_General_100_BIN2 IN (N'Programada', N'EnCurso', N'Finalizada', N'Procesada') AND DATALENGTH([Estado]) = DATALENGTH(RTRIM([Estado]))");
        }
    }
}
