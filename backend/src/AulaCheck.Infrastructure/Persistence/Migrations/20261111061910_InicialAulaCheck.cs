using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AulaCheck.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InicialAulaCheck : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "academico");

            migrationBuilder.EnsureSchema(
                name: "integracion");

            migrationBuilder.EnsureSchema(
                name: "seguridad");

            migrationBuilder.CreateTable(
                name: "Sincronizaciones",
                schema: "integracion",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Proveedor = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Tipo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    InicioUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FinUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Resultado = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Detalle = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sincronizaciones", x => x.Id);
                    table.CheckConstraint("CK_Sincronizaciones_Resultado", "[Resultado] IN (N'EnCurso', N'Exitosa', N'Fallida')");
                });

            migrationBuilder.CreateTable(
                name: "Usuarios",
                schema: "seguridad",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    NombreCompleto = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Rol = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    CreadoEnUtc = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UltimoAccesoUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Usuarios", x => x.Id);
                    table.CheckConstraint("CK_Usuarios_Rol", "[Rol] IN (N'Docente', N'Estudiante')");
                });

            migrationBuilder.CreateTable(
                name: "VinculosExternos",
                schema: "integracion",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Proveedor = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    TipoEntidad = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    EntidadId = table.Column<int>(type: "int", nullable: false),
                    IdExterno = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VinculosExternos", x => x.Id);
                    table.CheckConstraint("CK_VinculosExternos_TipoEntidad", "[TipoEntidad] IN (N'Docente', N'Estudiante', N'Asignatura', N'Matricula', N'SesionClase')");
                });

            migrationBuilder.CreateTable(
                name: "Docentes",
                schema: "academico",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    CodigoEmpleado = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Departamento = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Docentes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Docentes_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalSchema: "seguridad",
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Estudiantes",
                schema: "academico",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<int>(type: "int", nullable: true),
                    NumeroCuenta = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    NombreCompleto = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    EmailInstitucional = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Estudiantes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Estudiantes_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalSchema: "seguridad",
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Asignaturas",
                schema: "academico",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Codigo = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Nombre = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Seccion = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Periodo = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    DocenteId = table.Column<int>(type: "int", nullable: false),
                    Activa = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Asignaturas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Asignaturas_Docentes_DocenteId",
                        column: x => x.DocenteId,
                        principalSchema: "academico",
                        principalTable: "Docentes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Matriculas",
                schema: "academico",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AsignaturaId = table.Column<int>(type: "int", nullable: false),
                    EstudianteId = table.Column<int>(type: "int", nullable: false),
                    Estado = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    FechaMatriculaUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Matriculas", x => x.Id);
                    table.CheckConstraint("CK_Matriculas_Estado", "[Estado] IN (N'Activa', N'Retirada')");
                    table.ForeignKey(
                        name: "FK_Matriculas_Asignaturas_AsignaturaId",
                        column: x => x.AsignaturaId,
                        principalSchema: "academico",
                        principalTable: "Asignaturas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Matriculas_Estudiantes_EstudianteId",
                        column: x => x.EstudianteId,
                        principalSchema: "academico",
                        principalTable: "Estudiantes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SesionesClase",
                schema: "academico",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AsignaturaId = table.Column<int>(type: "int", nullable: false),
                    Titulo = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    InicioProgramadoUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FinProgramadoUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    InicioRealUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FinRealUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Estado = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ToleranciaMinutos = table.Column<int>(type: "int", nullable: false, defaultValue: 10),
                    PorcentajeMinimo = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false, defaultValue: 75m)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SesionesClase", x => x.Id);
                    table.CheckConstraint("CK_SesionesClase_Estado", "[Estado] IN (N'Programada', N'EnCurso', N'Finalizada', N'Procesada')");
                    table.CheckConstraint("CK_SesionesClase_FinProgramado", "[FinProgramadoUtc] > [InicioProgramadoUtc]");
                    table.CheckConstraint("CK_SesionesClase_FinReal", "[FinRealUtc] IS NULL OR [InicioRealUtc] IS NULL OR [FinRealUtc] >= [InicioRealUtc]");
                    table.CheckConstraint("CK_SesionesClase_PorcentajeMinimo", "[PorcentajeMinimo] BETWEEN 0 AND 100");
                    table.CheckConstraint("CK_SesionesClase_ToleranciaMinutos", "[ToleranciaMinutos] BETWEEN 0 AND 60");
                    table.ForeignKey(
                        name: "FK_SesionesClase_Asignaturas_AsignaturaId",
                        column: x => x.AsignaturaId,
                        principalSchema: "academico",
                        principalTable: "Asignaturas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Asistencias",
                schema: "academico",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SesionClaseId = table.Column<int>(type: "int", nullable: false),
                    EstudianteId = table.Column<int>(type: "int", nullable: false),
                    Estado = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PrimeraEntradaUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UltimaSalidaUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MinutosConectado = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: false),
                    PorcentajeConexion = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    NumeroReconexiones = table.Column<int>(type: "int", nullable: false),
                    EsAjusteManual = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    Observacion = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CalculadoEnUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Asistencias", x => x.Id);
                    table.CheckConstraint("CK_Asistencias_Estado", "[Estado] IN (N'Presente', N'Tarde', N'Ausente', N'Justificado')");
                    table.CheckConstraint("CK_Asistencias_MinutosConectado", "[MinutosConectado] >= 0");
                    table.CheckConstraint("CK_Asistencias_NumeroReconexiones", "[NumeroReconexiones] >= 0");
                    table.CheckConstraint("CK_Asistencias_PorcentajeConexion", "[PorcentajeConexion] BETWEEN 0 AND 100");
                    table.ForeignKey(
                        name: "FK_Asistencias_Estudiantes_EstudianteId",
                        column: x => x.EstudianteId,
                        principalSchema: "academico",
                        principalTable: "Estudiantes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Asistencias_SesionesClase_SesionClaseId",
                        column: x => x.SesionClaseId,
                        principalSchema: "academico",
                        principalTable: "SesionesClase",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Participaciones",
                schema: "academico",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SesionClaseId = table.Column<int>(type: "int", nullable: false),
                    EstudianteId = table.Column<int>(type: "int", nullable: false),
                    EntradaUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SalidaUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Participaciones", x => x.Id);
                    table.CheckConstraint("CK_Participaciones_SalidaUtc", "[SalidaUtc] IS NULL OR [SalidaUtc] >= [EntradaUtc]");
                    table.ForeignKey(
                        name: "FK_Participaciones_Estudiantes_EstudianteId",
                        column: x => x.EstudianteId,
                        principalSchema: "academico",
                        principalTable: "Estudiantes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Participaciones_SesionesClase_SesionClaseId",
                        column: x => x.SesionClaseId,
                        principalSchema: "academico",
                        principalTable: "SesionesClase",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReunionesVirtuales",
                schema: "integracion",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SesionClaseId = table.Column<int>(type: "int", nullable: false),
                    Proveedor = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    IdReunionExterna = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreadaEnUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReunionesVirtuales", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReunionesVirtuales_SesionesClase_SesionClaseId",
                        column: x => x.SesionClaseId,
                        principalSchema: "academico",
                        principalTable: "SesionesClase",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AjustesAsistencia",
                schema: "academico",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AsistenciaId = table.Column<int>(type: "int", nullable: false),
                    EstadoAnterior = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    EstadoNuevo = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Motivo = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    FechaUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AjustesAsistencia", x => x.Id);
                    table.CheckConstraint("CK_AjustesAsistencia_EstadoAnterior", "[EstadoAnterior] IN (N'Presente', N'Tarde', N'Ausente', N'Justificado')");
                    table.CheckConstraint("CK_AjustesAsistencia_EstadoNuevo", "[EstadoNuevo] IN (N'Presente', N'Tarde', N'Ausente', N'Justificado')");
                    table.ForeignKey(
                        name: "FK_AjustesAsistencia_Asistencias_AsistenciaId",
                        column: x => x.AsistenciaId,
                        principalSchema: "academico",
                        principalTable: "Asistencias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AjustesAsistencia_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalSchema: "seguridad",
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EventosParticipante",
                schema: "integracion",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReunionVirtualId = table.Column<int>(type: "int", nullable: false),
                    IdParticipanteExterno = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    NombreMostrado = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    TipoEvento = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    OcurridoEnUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RecibidoEnUtc = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    ClaveIdempotencia = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    EstudianteId = table.Column<int>(type: "int", nullable: true),
                    ProcesadoEnUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventosParticipante", x => x.Id);
                    table.CheckConstraint("CK_EventosParticipante_TipoEvento", "[TipoEvento] IN (N'Ingreso', N'Salida')");
                    table.ForeignKey(
                        name: "FK_EventosParticipante_Estudiantes_EstudianteId",
                        column: x => x.EstudianteId,
                        principalSchema: "academico",
                        principalTable: "Estudiantes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EventosParticipante_ReunionesVirtuales_ReunionVirtualId",
                        column: x => x.ReunionVirtualId,
                        principalSchema: "integracion",
                        principalTable: "ReunionesVirtuales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AjustesAsistencia_AsistenciaId",
                schema: "academico",
                table: "AjustesAsistencia",
                column: "AsistenciaId");

            migrationBuilder.CreateIndex(
                name: "IX_AjustesAsistencia_UsuarioId",
                schema: "academico",
                table: "AjustesAsistencia",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Asignaturas_DocenteId",
                schema: "academico",
                table: "Asignaturas",
                column: "DocenteId");

            migrationBuilder.CreateIndex(
                name: "UX_Asignaturas_Codigo_Seccion_Periodo",
                schema: "academico",
                table: "Asignaturas",
                columns: new[] { "Codigo", "Seccion", "Periodo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Asistencias_EstudianteId",
                schema: "academico",
                table: "Asistencias",
                column: "EstudianteId");

            migrationBuilder.CreateIndex(
                name: "UX_Asistencias_SesionClaseId_EstudianteId",
                schema: "academico",
                table: "Asistencias",
                columns: new[] { "SesionClaseId", "EstudianteId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Docentes_CodigoEmpleado",
                schema: "academico",
                table: "Docentes",
                column: "CodigoEmpleado",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Docentes_UsuarioId",
                schema: "academico",
                table: "Docentes",
                column: "UsuarioId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Estudiantes_EmailInstitucional",
                schema: "academico",
                table: "Estudiantes",
                column: "EmailInstitucional",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Estudiantes_NumeroCuenta",
                schema: "academico",
                table: "Estudiantes",
                column: "NumeroCuenta",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Estudiantes_UsuarioId",
                schema: "academico",
                table: "Estudiantes",
                column: "UsuarioId",
                unique: true,
                filter: "[UsuarioId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EventosParticipante_EstudianteId",
                schema: "integracion",
                table: "EventosParticipante",
                column: "EstudianteId");

            migrationBuilder.CreateIndex(
                name: "IX_EventosParticipante_ReunionVirtualId_OcurridoEnUtc",
                schema: "integracion",
                table: "EventosParticipante",
                columns: new[] { "ReunionVirtualId", "OcurridoEnUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_EventosParticipante_ClaveIdempotencia",
                schema: "integracion",
                table: "EventosParticipante",
                column: "ClaveIdempotencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Matriculas_EstudianteId",
                schema: "academico",
                table: "Matriculas",
                column: "EstudianteId");

            migrationBuilder.CreateIndex(
                name: "UX_Matriculas_AsignaturaId_EstudianteId",
                schema: "academico",
                table: "Matriculas",
                columns: new[] { "AsignaturaId", "EstudianteId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Participaciones_EstudianteId",
                schema: "academico",
                table: "Participaciones",
                column: "EstudianteId");

            migrationBuilder.CreateIndex(
                name: "UX_Participaciones_SesionClaseId_EstudianteId_EntradaUtc",
                schema: "academico",
                table: "Participaciones",
                columns: new[] { "SesionClaseId", "EstudianteId", "EntradaUtc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_ReunionesVirtuales_Proveedor_IdReunionExterna",
                schema: "integracion",
                table: "ReunionesVirtuales",
                columns: new[] { "Proveedor", "IdReunionExterna" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_ReunionesVirtuales_SesionClaseId",
                schema: "integracion",
                table: "ReunionesVirtuales",
                column: "SesionClaseId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SesionesClase_AsignaturaId_InicioProgramadoUtc",
                schema: "academico",
                table: "SesionesClase",
                columns: new[] { "AsignaturaId", "InicioProgramadoUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_Usuarios_Email",
                schema: "seguridad",
                table: "Usuarios",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_VinculosExternos_Proveedor_TipoEntidad_EntidadId",
                schema: "integracion",
                table: "VinculosExternos",
                columns: new[] { "Proveedor", "TipoEntidad", "EntidadId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_VinculosExternos_Proveedor_TipoEntidad_IdExterno",
                schema: "integracion",
                table: "VinculosExternos",
                columns: new[] { "Proveedor", "TipoEntidad", "IdExterno" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AjustesAsistencia",
                schema: "academico");

            migrationBuilder.DropTable(
                name: "EventosParticipante",
                schema: "integracion");

            migrationBuilder.DropTable(
                name: "Matriculas",
                schema: "academico");

            migrationBuilder.DropTable(
                name: "Participaciones",
                schema: "academico");

            migrationBuilder.DropTable(
                name: "Sincronizaciones",
                schema: "integracion");

            migrationBuilder.DropTable(
                name: "VinculosExternos",
                schema: "integracion");

            migrationBuilder.DropTable(
                name: "Asistencias",
                schema: "academico");

            migrationBuilder.DropTable(
                name: "ReunionesVirtuales",
                schema: "integracion");

            migrationBuilder.DropTable(
                name: "Estudiantes",
                schema: "academico");

            migrationBuilder.DropTable(
                name: "SesionesClase",
                schema: "academico");

            migrationBuilder.DropTable(
                name: "Asignaturas",
                schema: "academico");

            migrationBuilder.DropTable(
                name: "Docentes",
                schema: "academico");

            migrationBuilder.DropTable(
                name: "Usuarios",
                schema: "seguridad");
        }
    }
}
