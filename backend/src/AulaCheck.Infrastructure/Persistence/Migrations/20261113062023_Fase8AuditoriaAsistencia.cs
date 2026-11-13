using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AulaCheck.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase8AuditoriaAsistencia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AuditoriaSesiones_Accion",
                schema: "academico",
                table: "AuditoriaSesiones");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuditoriaSesiones_Accion",
                schema: "academico",
                table: "AuditoriaSesiones",
                sql: "[Accion] COLLATE Latin1_General_100_BIN2 IN (N'Creada', N'Modificada', N'Iniciada', N'Finalizada', N'Cancelada', N'ParticipanteVinculado', N'AsistenciaProcesada', N'AsistenciaRecalculada') AND DATALENGTH([Accion]) = DATALENGTH(RTRIM([Accion]))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Guarda: si ya hay auditoría con las acciones de la Fase 8, el CHECK anterior no podría recrearse.
            // Se aborta la reversión completa (la migración se ejecuta en una transacción).
            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM [academico].[AuditoriaSesiones]
                           WHERE [Accion] IN (N'AsistenciaProcesada', N'AsistenciaRecalculada'))
                    THROW 50008, N'Reversion de Fase8AuditoriaAsistencia abortada: hay auditoria con acciones de la Fase 8.', 1;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_AuditoriaSesiones_Accion",
                schema: "academico",
                table: "AuditoriaSesiones");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuditoriaSesiones_Accion",
                schema: "academico",
                table: "AuditoriaSesiones",
                sql: "[Accion] COLLATE Latin1_General_100_BIN2 IN (N'Creada', N'Modificada', N'Iniciada', N'Finalizada', N'Cancelada', N'ParticipanteVinculado') AND DATALENGTH([Accion]) = DATALENGTH(RTRIM([Accion]))");
        }
    }
}
