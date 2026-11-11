using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AulaCheck.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase3SeguridadYRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_VinculosExternos_TipoEntidad",
                schema: "integracion",
                table: "VinculosExternos");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Usuarios_Rol",
                schema: "seguridad",
                table: "Usuarios");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Sincronizaciones_Resultado",
                schema: "integracion",
                table: "Sincronizaciones");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SesionesClase_Estado",
                schema: "academico",
                table: "SesionesClase");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Matriculas_Estado",
                schema: "academico",
                table: "Matriculas");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EventosParticipante_TipoEvento",
                schema: "integracion",
                table: "EventosParticipante");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asistencias_Estado",
                schema: "academico",
                table: "Asistencias");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AjustesAsistencia_EstadoAnterior",
                schema: "academico",
                table: "AjustesAsistencia");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AjustesAsistencia_EstadoNuevo",
                schema: "academico",
                table: "AjustesAsistencia");

            migrationBuilder.AddColumn<DateTime>(
                name: "BloqueadoHastaUtc",
                schema: "seguridad",
                table: "Usuarios",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "IntentosFallidosConsecutivos",
                schema: "seguridad",
                table: "Usuarios",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_VinculosExternos_TipoEntidad",
                schema: "integracion",
                table: "VinculosExternos",
                sql: "[TipoEntidad] COLLATE Latin1_General_100_BIN2 IN (N'Docente', N'Estudiante', N'Asignatura', N'Matricula', N'SesionClase') AND DATALENGTH([TipoEntidad]) = DATALENGTH(RTRIM([TipoEntidad]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Usuarios_IntentosFallidosConsecutivos",
                schema: "seguridad",
                table: "Usuarios",
                sql: "[IntentosFallidosConsecutivos] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Usuarios_Rol",
                schema: "seguridad",
                table: "Usuarios",
                sql: "[Rol] COLLATE Latin1_General_100_BIN2 IN (N'Docente', N'Estudiante', N'Administrador') AND DATALENGTH([Rol]) = DATALENGTH(RTRIM([Rol]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Sincronizaciones_Resultado",
                schema: "integracion",
                table: "Sincronizaciones",
                sql: "[Resultado] COLLATE Latin1_General_100_BIN2 IN (N'EnCurso', N'Exitosa', N'Fallida') AND DATALENGTH([Resultado]) = DATALENGTH(RTRIM([Resultado]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SesionesClase_Estado",
                schema: "academico",
                table: "SesionesClase",
                sql: "[Estado] COLLATE Latin1_General_100_BIN2 IN (N'Programada', N'EnCurso', N'Finalizada', N'Procesada') AND DATALENGTH([Estado]) = DATALENGTH(RTRIM([Estado]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Matriculas_Estado",
                schema: "academico",
                table: "Matriculas",
                sql: "[Estado] COLLATE Latin1_General_100_BIN2 IN (N'Activa', N'Retirada') AND DATALENGTH([Estado]) = DATALENGTH(RTRIM([Estado]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EventosParticipante_TipoEvento",
                schema: "integracion",
                table: "EventosParticipante",
                sql: "[TipoEvento] COLLATE Latin1_General_100_BIN2 IN (N'Ingreso', N'Salida') AND DATALENGTH([TipoEvento]) = DATALENGTH(RTRIM([TipoEvento]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asistencias_Estado",
                schema: "academico",
                table: "Asistencias",
                sql: "[Estado] COLLATE Latin1_General_100_BIN2 IN (N'Presente', N'Tarde', N'Ausente', N'Justificado') AND DATALENGTH([Estado]) = DATALENGTH(RTRIM([Estado]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AjustesAsistencia_EstadoAnterior",
                schema: "academico",
                table: "AjustesAsistencia",
                sql: "[EstadoAnterior] COLLATE Latin1_General_100_BIN2 IN (N'Presente', N'Tarde', N'Ausente', N'Justificado') AND DATALENGTH([EstadoAnterior]) = DATALENGTH(RTRIM([EstadoAnterior]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AjustesAsistencia_EstadoNuevo",
                schema: "academico",
                table: "AjustesAsistencia",
                sql: "[EstadoNuevo] COLLATE Latin1_General_100_BIN2 IN (N'Presente', N'Tarde', N'Ausente', N'Justificado') AND DATALENGTH([EstadoNuevo]) = DATALENGTH(RTRIM([EstadoNuevo]))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_VinculosExternos_TipoEntidad",
                schema: "integracion",
                table: "VinculosExternos");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Usuarios_IntentosFallidosConsecutivos",
                schema: "seguridad",
                table: "Usuarios");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Usuarios_Rol",
                schema: "seguridad",
                table: "Usuarios");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Sincronizaciones_Resultado",
                schema: "integracion",
                table: "Sincronizaciones");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SesionesClase_Estado",
                schema: "academico",
                table: "SesionesClase");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Matriculas_Estado",
                schema: "academico",
                table: "Matriculas");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EventosParticipante_TipoEvento",
                schema: "integracion",
                table: "EventosParticipante");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asistencias_Estado",
                schema: "academico",
                table: "Asistencias");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AjustesAsistencia_EstadoAnterior",
                schema: "academico",
                table: "AjustesAsistencia");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AjustesAsistencia_EstadoNuevo",
                schema: "academico",
                table: "AjustesAsistencia");

            migrationBuilder.DropColumn(
                name: "BloqueadoHastaUtc",
                schema: "seguridad",
                table: "Usuarios");

            migrationBuilder.DropColumn(
                name: "IntentosFallidosConsecutivos",
                schema: "seguridad",
                table: "Usuarios");

            migrationBuilder.AddCheckConstraint(
                name: "CK_VinculosExternos_TipoEntidad",
                schema: "integracion",
                table: "VinculosExternos",
                sql: "[TipoEntidad] IN (N'Docente', N'Estudiante', N'Asignatura', N'Matricula', N'SesionClase')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Usuarios_Rol",
                schema: "seguridad",
                table: "Usuarios",
                sql: "[Rol] IN (N'Docente', N'Estudiante')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Sincronizaciones_Resultado",
                schema: "integracion",
                table: "Sincronizaciones",
                sql: "[Resultado] IN (N'EnCurso', N'Exitosa', N'Fallida')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SesionesClase_Estado",
                schema: "academico",
                table: "SesionesClase",
                sql: "[Estado] IN (N'Programada', N'EnCurso', N'Finalizada', N'Procesada')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Matriculas_Estado",
                schema: "academico",
                table: "Matriculas",
                sql: "[Estado] IN (N'Activa', N'Retirada')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EventosParticipante_TipoEvento",
                schema: "integracion",
                table: "EventosParticipante",
                sql: "[TipoEvento] IN (N'Ingreso', N'Salida')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asistencias_Estado",
                schema: "academico",
                table: "Asistencias",
                sql: "[Estado] IN (N'Presente', N'Tarde', N'Ausente', N'Justificado')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AjustesAsistencia_EstadoAnterior",
                schema: "academico",
                table: "AjustesAsistencia",
                sql: "[EstadoAnterior] IN (N'Presente', N'Tarde', N'Ausente', N'Justificado')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AjustesAsistencia_EstadoNuevo",
                schema: "academico",
                table: "AjustesAsistencia",
                sql: "[EstadoNuevo] IN (N'Presente', N'Tarde', N'Ausente', N'Justificado')");
        }
    }
}
