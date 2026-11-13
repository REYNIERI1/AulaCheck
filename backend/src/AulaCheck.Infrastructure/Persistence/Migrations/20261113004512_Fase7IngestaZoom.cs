using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AulaCheck.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase7IngestaZoom : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AuditoriaSesiones_Accion",
                schema: "academico",
                table: "AuditoriaSesiones");

            migrationBuilder.AddColumn<string>(
                name: "Anomalia",
                schema: "integracion",
                table: "EventosParticipante",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Resultado",
                schema: "integracion",
                table: "EventosParticipante",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Aceptado");

            migrationBuilder.AlterColumn<string>(
                name: "Accion",
                schema: "academico",
                table: "AuditoriaSesiones",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20);

            migrationBuilder.CreateTable(
                name: "VinculosParticipante",
                schema: "integracion",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReunionVirtualId = table.Column<int>(type: "int", nullable: false),
                    IdParticipanteExterno = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    EstudianteId = table.Column<int>(type: "int", nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    FechaUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VinculosParticipante", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VinculosParticipante_Estudiantes_EstudianteId",
                        column: x => x.EstudianteId,
                        principalSchema: "academico",
                        principalTable: "Estudiantes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VinculosParticipante_ReunionesVirtuales_ReunionVirtualId",
                        column: x => x.ReunionVirtualId,
                        principalSchema: "integracion",
                        principalTable: "ReunionesVirtuales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VinculosParticipante_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalSchema: "seguridad",
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EventosParticipante_ReunionVirtualId_IdParticipanteExterno",
                schema: "integracion",
                table: "EventosParticipante",
                columns: new[] { "ReunionVirtualId", "IdParticipanteExterno" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_EventosParticipante_Anomalia",
                schema: "integracion",
                table: "EventosParticipante",
                sql: "[Anomalia] COLLATE Latin1_General_100_BIN2 IN (N'INGRESO_REPETIDO', N'SALIDA_SIN_ENTRADA', N'AJUSTADO_AL_INICIO', N'AJUSTADO_AL_FIN', N'EVENTO_TARDIO', N'EVENTO_FUTURO', N'FUERA_DE_HORARIO', N'ASISTENCIA_PROCESADA') AND DATALENGTH([Anomalia]) = DATALENGTH(RTRIM([Anomalia]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EventosParticipante_Resultado",
                schema: "integracion",
                table: "EventosParticipante",
                sql: "[Resultado] COLLATE Latin1_General_100_BIN2 IN (N'Aceptado', N'Rechazado') AND DATALENGTH([Resultado]) = DATALENGTH(RTRIM([Resultado]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuditoriaSesiones_Accion",
                schema: "academico",
                table: "AuditoriaSesiones",
                sql: "[Accion] COLLATE Latin1_General_100_BIN2 IN (N'Creada', N'Modificada', N'Iniciada', N'Finalizada', N'Cancelada', N'ParticipanteVinculado') AND DATALENGTH([Accion]) = DATALENGTH(RTRIM([Accion]))");

            migrationBuilder.CreateIndex(
                name: "IX_VinculosParticipante_EstudianteId",
                schema: "integracion",
                table: "VinculosParticipante",
                column: "EstudianteId");

            migrationBuilder.CreateIndex(
                name: "IX_VinculosParticipante_UsuarioId",
                schema: "integracion",
                table: "VinculosParticipante",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "UX_VinculosParticipante_Reunion_Participante",
                schema: "integracion",
                table: "VinculosParticipante",
                columns: new[] { "ReunionVirtualId", "IdParticipanteExterno" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Guarda: revertir solo es seguro si todavía no hay datos propios de la Fase 7 (vínculos manuales,
            // eventos rechazados o con anomalía, o auditoría ParticipanteVinculado, que no cabe en nvarchar(20)).
            // Si los hay, se aborta la reversión completa (la migración se ejecuta en una transacción).
            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM [integracion].[VinculosParticipante])
                   OR EXISTS (SELECT 1 FROM [integracion].[EventosParticipante]
                              WHERE [Resultado] <> N'Aceptado' OR [Anomalia] IS NOT NULL)
                   OR EXISTS (SELECT 1 FROM [academico].[AuditoriaSesiones] WHERE [Accion] = N'ParticipanteVinculado')
                    THROW 50007, N'Reversion de Fase7IngestaZoom abortada: hay datos de la Fase 7 que se perderian.', 1;
                """);

            migrationBuilder.DropTable(
                name: "VinculosParticipante",
                schema: "integracion");

            migrationBuilder.DropIndex(
                name: "IX_EventosParticipante_ReunionVirtualId_IdParticipanteExterno",
                schema: "integracion",
                table: "EventosParticipante");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EventosParticipante_Anomalia",
                schema: "integracion",
                table: "EventosParticipante");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EventosParticipante_Resultado",
                schema: "integracion",
                table: "EventosParticipante");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AuditoriaSesiones_Accion",
                schema: "academico",
                table: "AuditoriaSesiones");

            migrationBuilder.DropColumn(
                name: "Anomalia",
                schema: "integracion",
                table: "EventosParticipante");

            migrationBuilder.DropColumn(
                name: "Resultado",
                schema: "integracion",
                table: "EventosParticipante");

            migrationBuilder.AlterColumn<string>(
                name: "Accion",
                schema: "academico",
                table: "AuditoriaSesiones",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(30)",
                oldMaxLength: 30);

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuditoriaSesiones_Accion",
                schema: "academico",
                table: "AuditoriaSesiones",
                sql: "[Accion] COLLATE Latin1_General_100_BIN2 IN (N'Creada', N'Modificada', N'Iniciada', N'Finalizada', N'Cancelada') AND DATALENGTH([Accion]) = DATALENGTH(RTRIM([Accion]))");
        }
    }
}
