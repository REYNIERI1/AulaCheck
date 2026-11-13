using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.DatabaseTests.Infraestructura;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.DatabaseTests;

/// <summary>
/// Fase 6 contra AulaCheckDB (transacción con rollback): estructura de la migración <c>Fase6SesionesYAuditoria</c>,
/// valores por defecto, índice único filtrado <c>UX_SesionesClase_Asignatura_Inicio</c> (2601), CHECK y FK de
/// <c>academico.AuditoriaSesiones</c> y de los parámetros predeterminados, y el repositorio de sesiones (bordes de
/// los conflictos, transiciones condicionales y filtros). Solo filas [QA] creadas dentro de la transacción; los datos
/// demo se leen, nunca se modifican.
/// </summary>
[Collection(BaseDePruebas.NombreColeccion)]
public sealed class SesionesFase6Tests(AislamientoFixture fixture) : PruebaTransaccional(fixture)
{
    private static readonly int[] TruncadoONulo = [2628, 8152];

    /// <summary>Día base, lejano y propio de estas pruebas (no choca con las sesiones demo de 2026).</summary>
    private static readonly DateTime Dia = new(2031, 5, 5, 0, 0, 0, DateTimeKind.Utc);

    private static readonly System.Reflection.Assembly Infra = typeof(AulaCheckDbContext).Assembly;

    private ISesionesClaseRepository Repo()
        => (ISesionesClaseRepository)Activator.CreateInstance(Infra.GetType("AulaCheck.Infrastructure.Repositories.SesionesClaseRepository", throwOnError: true)!, Db)!;

    private int DocenteId(int indice) => Db.Docentes.AsNoTracking().OrderBy(d => d.Id).Select(d => d.Id).Skip(indice).First();

    private Asignatura NuevaAsignatura(int docenteId)
    {
        var a = new Asignatura("QA-" + Unico(), "[QA] Sesiones F6", "QA", "2031-I", docenteId);
        Db.Asignaturas.Add(a);
        Db.SaveChanges();
        return a;
    }

    private SesionClase NuevaSesion(int asignaturaId, double desdeHoras, double hastaHoras, EstadoSesion estado = EstadoSesion.Programada, Guid? serie = null)
    {
        var s = new SesionClase(asignaturaId, "[QA] F6 " + Unico(), Dia.AddHours(desdeHoras), Dia.AddHours(hastaHoras), 10, 75m, false, serie);
        Db.SesionesClase.Add(s);
        Db.SaveChanges();
        if (estado != EstadoSesion.Programada)
        {
            Db.Database.ExecuteSqlInterpolated($"UPDATE academico.SesionesClase SET Estado = {estado.ToString()} WHERE Id = {s.Id}");
        }

        Db.ChangeTracker.Clear();
        return s;
    }

    private int InsertarSesionRaw(int asignaturaId, DateTime inicio, string estado)
        => Db.Database.ExecuteSqlInterpolated(
            $"""
            INSERT INTO academico.SesionesClase (AsignaturaId, Titulo, InicioProgramadoUtc, FinProgramadoUtc, Estado, ToleranciaMinutos, PorcentajeMinimo)
            VALUES ({asignaturaId}, N'[QA] Raw', {inicio}, {inicio.AddMinutes(60)}, {estado}, 10, 75)
            """);

    private int InsertarAuditoriaRaw(int sesionId, string accion, int usuarioId, string? detalle = null)
        => Db.Database.ExecuteSqlInterpolated(
            $"INSERT INTO academico.AuditoriaSesiones (SesionClaseId, Accion, UsuarioId, FechaUtc, Detalle) VALUES ({sesionId}, {accion}, {usuarioId}, {Dia}, {detalle})");

    private static SqlException PrimeraSqlException(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
        {
            if (e is SqlException sql)
            {
                return sql;
            }
        }

        throw new InvalidOperationException("No se encontró una SqlException en la cadena: " + ex);
    }

    private int UsuarioDemoId() =>Db.Usuarios.AsNoTracking().OrderBy(u => u.Id).Select(u => u.Id).First();

    // =====================================================================================================
    // Estructura y valores por defecto
    // =====================================================================================================

    [Fact]
    public void IndiceUnicoFiltrado_ExisteConSusColumnasYFiltro()
    {
        var filtro = Db.Database.SqlQueryRaw<string>(
                "SELECT i.filter_definition AS [Value] FROM sys.indexes i WHERE i.name = 'UX_SesionesClase_Asignatura_Inicio' " +
                "AND i.object_id = OBJECT_ID(N'academico.SesionesClase') AND i.is_unique = 1 AND i.has_filter = 1")
            .AsEnumerable().Single();
        Assert.Equal("([Estado]<>N'Cancelada')", filtro);

        var columnas = Db.Database.SqlQueryRaw<string>(
                "SELECT c.name AS [Value] FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id " +
                "JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id " +
                "WHERE i.name = 'UX_SesionesClase_Asignatura_Inicio' ORDER BY ic.key_ordinal")
            .ToList();
        Assert.Equal(["AsignaturaId", "InicioProgramadoUtc"], columnas);
    }

    [Theory]
    [InlineData("IX_SesionesClase_SerieId", "academico.SesionesClase")]
    [InlineData("IX_AuditoriaSesiones_SesionClaseId_FechaUtc", "academico.AuditoriaSesiones")]
    [InlineData("IX_AuditoriaSesiones_FechaUtc", "academico.AuditoriaSesiones")]
    [InlineData("IX_AuditoriaSesiones_UsuarioId_FechaUtc", "academico.AuditoriaSesiones")]
    public void IndicesDeLaFase6_Existen(string indice, string tabla)
    {
        Assert.Equal(1, Db.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM sys.indexes WHERE name = {indice} AND object_id = OBJECT_ID({tabla})").AsEnumerable().Single());
    }

    [Fact]
    public void ColumnasNuevas_TiposYNulabilidad()
    {
        var columnas = Db.Database.SqlQueryRaw<string>(
                """
                SELECT OBJECT_NAME(c.object_id) + '.' + c.name + '|' + t.name + '|' + CAST(c.max_length AS varchar(10)) + '|' + CAST(c.is_nullable AS varchar(1)) AS [Value]
                FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
                WHERE (c.object_id = OBJECT_ID(N'academico.Asignaturas') AND c.name IN ('ToleranciaMinutosPredeterminada', 'PorcentajeMinimoPredeterminado'))
                   OR (c.object_id = OBJECT_ID(N'academico.SesionesClase') AND c.name IN ('ParametrosPersonalizados', 'SerieId'))
                   OR c.object_id = OBJECT_ID(N'academico.AuditoriaSesiones')
                """)
            .AsEnumerable().Order(StringComparer.Ordinal).ToList();

        Assert.Equal(
            [
                "Asignaturas.PorcentajeMinimoPredeterminado|decimal|5|0",
                "Asignaturas.ToleranciaMinutosPredeterminada|int|4|0",
                "AuditoriaSesiones.Accion|nvarchar|60|0", // Fase 7: nvarchar(30) por ParticipanteVinculado
                "AuditoriaSesiones.Detalle|nvarchar|8000|1",
                "AuditoriaSesiones.FechaUtc|datetime2|8|0",
                "AuditoriaSesiones.Id|bigint|8|0",
                "AuditoriaSesiones.SesionClaseId|int|4|0",
                "AuditoriaSesiones.UsuarioId|int|4|0",
                "SesionesClase.ParametrosPersonalizados|bit|1|0",
                "SesionesClase.SerieId|uniqueidentifier|16|1",
            ],
            columnas);
    }

    [Fact]
    public void DatosExistentes_RecibieronLosPredeterminados_YLasSesionesDemoNoCambiaron()
    {
        // Todas las asignaturas existentes (siembra e importadas por CanvasSimulator) tienen 10 / 75.
        Assert.All(
            Db.Asignaturas.AsNoTracking().Where(a => !a.Codigo.StartsWith("QA-")).Select(a => new { a.ToleranciaMinutosPredeterminada, a.PorcentajeMinimoPredeterminado }).ToList(),
            a => Assert.Equal((10, 75m), (a.ToleranciaMinutosPredeterminada, a.PorcentajeMinimoPredeterminado)));

        var demo = Db.SesionesClase.AsNoTracking().Where(s => s.Titulo.StartsWith("[DEMO]")).OrderBy(s => s.Id).ToList();
        Assert.Equal([EstadoSesion.Finalizada, EstadoSesion.Programada], demo.Select(s => s.Estado));
        Assert.All(demo, s =>
        {
            Assert.False(s.ParametrosPersonalizados);
            Assert.Null(s.SerieId);
            Assert.Equal(10, s.ToleranciaMinutos);
            Assert.Equal(75m, s.PorcentajeMinimo);
        });
    }

    [Fact]
    public void InsertSinColumnasNuevas_UsaLosDefaultsDeLaBase()
    {
        var a = NuevaAsignatura(DocenteId(0));
        Db.Database.ExecuteSqlInterpolated($"INSERT INTO academico.Asignaturas (Codigo, Nombre, Seccion, Periodo, DocenteId, Activa) VALUES ({"QA-" + Unico()}, N'[QA] Raw', N'QA', N'2031-I', {a.DocenteId}, 1)");
        Assert.Equal(1, InsertarSesionRaw(a.Id, Dia.AddHours(8), "Programada"));

        var fila = Db.Database.SqlQueryRaw<string>(
                "SELECT TOP 1 CAST(ToleranciaMinutosPredeterminada AS varchar(5)) + '|' + CAST(PorcentajeMinimoPredeterminado AS varchar(10)) AS [Value] FROM academico.Asignaturas WHERE Nombre = N'[QA] Raw'")
            .AsEnumerable().Single();
        Assert.Equal("10|75.00", fila);
        var sesion = Db.SesionesClase.AsNoTracking().Single(s => s.AsignaturaId == a.Id);
        Assert.False(sesion.ParametrosPersonalizados);
        Assert.Null(sesion.SerieId);
    }

    // =====================================================================================================
    // Índice único filtrado (2601)
    // =====================================================================================================

    [Theory]
    [InlineData("Programada", "Programada", true)]
    [InlineData("Programada", "EnCurso", true)]
    [InlineData("Finalizada", "Programada", true)]
    [InlineData("Procesada", "Programada", true)]
    [InlineData("Cancelada", "Programada", false)] // una cancelada no bloquea
    [InlineData("Programada", "Cancelada", false)]
    [InlineData("Cancelada", "Cancelada", false)] // varias canceladas con el mismo inicio
    public void IndiceFiltrado_MismaAsignaturaYMismoInicio(string primero, string segundo, bool rechaza)
    {
        var a = NuevaAsignatura(DocenteId(0));
        var inicio = Dia.AddHours(10);
        Assert.Equal(1, InsertarSesionRaw(a.Id, inicio, primero));

        if (rechaza)
        {
            var ex = SqlAssert.Falla(() => InsertarSesionRaw(a.Id, inicio, segundo), SqlAssert.Duplicado, "UX_SesionesClase_Asignatura_Inicio");
            Assert.Equal(2601, ex.Number);
        }
        else
        {
            Assert.Equal(1, InsertarSesionRaw(a.Id, inicio, segundo));
        }
    }

    [Fact]
    public void IndiceFiltrado_OtraAsignaturaConElMismoInicio_SeAcepta_YReactivarUnaCanceladaQueChoca_Es2601()
    {
        var a = NuevaAsignatura(DocenteId(0));
        var b = NuevaAsignatura(DocenteId(0));
        var inicio = Dia.AddHours(12);
        Assert.Equal(1, InsertarSesionRaw(a.Id, inicio, "Programada"));
        Assert.Equal(1, InsertarSesionRaw(b.Id, inicio, "Programada"));

        Assert.Equal(1, InsertarSesionRaw(a.Id, inicio, "Cancelada"));
        var cancelada = Db.SesionesClase.AsNoTracking().Single(s => s.AsignaturaId == a.Id && s.Estado == EstadoSesion.Cancelada).Id;
        SqlAssert.Falla(
            () => Db.Database.ExecuteSqlInterpolated($"UPDATE academico.SesionesClase SET Estado = N'Programada' WHERE Id = {cancelada}"),
            SqlAssert.Duplicado,
            "UX_SesionesClase_Asignatura_Inicio");
    }

    [Fact]
    public void IndiceFiltrado_PorEf_DbUpdateExceptionCon2601()
    {
        var a = NuevaAsignatura(DocenteId(0));
        NuevaSesion(a.Id, 14, 15);

        Db.SesionesClase.Add(new SesionClase(a.Id, "[QA] Duplicada", Dia.AddHours(14), Dia.AddHours(14.5)));
        var ex = SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_SesionesClase_Asignatura_Inicio");
        Assert.Equal(2601, ex.Number);
    }

    /// <summary>
    /// Las escrituras sobre SesionesClase exigen <c>QUOTED_IDENTIFIER ON</c> por el índice filtrado (error 1934 si no).
    /// SqlClient y EF Core lo activan por defecto; esta prueba documenta el requisito para los scripts manuales.
    /// </summary>
    [Fact]
    public void IndiceFiltrado_ConQuotedIdentifierOff_ElInsertFalla1934()
    {
        var a = NuevaAsignatura(DocenteId(0));
        Db.Database.ExecuteSqlRaw("SET QUOTED_IDENTIFIER OFF;");
        try
        {
            var ex = SqlAssert.Falla(() => InsertarSesionRaw(a.Id, Dia.AddHours(16), "Programada"), [1934], "QUOTED_IDENTIFIER");
            Assert.Equal(1934, ex.Number);
        }
        finally
        {
            Db.Database.ExecuteSqlRaw("SET QUOTED_IDENTIFIER ON;");
        }
    }

    // =====================================================================================================
    // CHECK y FK
    // =====================================================================================================

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(60, true)]
    [InlineData(61, false)]
    public void Asignatura_ToleranciaPredeterminada_Check(int valor, bool aceptada)
    {
        var a = NuevaAsignatura(DocenteId(0));
        void Accion() => Db.Database.ExecuteSqlInterpolated($"UPDATE academico.Asignaturas SET ToleranciaMinutosPredeterminada = {valor} WHERE Id = {a.Id}");
        if (aceptada)
        {
            Accion();
        }
        else
        {
            SqlAssert.Falla(Accion, SqlAssert.Restriccion, "CK_Asignaturas_ToleranciaMinutosPredeterminada");
        }
    }

    [Theory]
    [InlineData("-0.01", false)]
    [InlineData("0", true)]
    [InlineData("100", true)]
    [InlineData("100.01", false)]
    public void Asignatura_PorcentajePredeterminado_Check(string texto, bool aceptado)
    {
        var valor = decimal.Parse(texto, System.Globalization.CultureInfo.InvariantCulture);
        var a = NuevaAsignatura(DocenteId(0));
        void Accion() => Db.Database.ExecuteSqlInterpolated($"UPDATE academico.Asignaturas SET PorcentajeMinimoPredeterminado = {valor} WHERE Id = {a.Id}");
        if (aceptado)
        {
            Accion();
        }
        else
        {
            SqlAssert.Falla(Accion, SqlAssert.Restriccion, "CK_Asignaturas_PorcentajeMinimoPredeterminado");
        }
    }

    [Theory]
    [InlineData("Creada")]
    [InlineData("Modificada")]
    [InlineData("Iniciada")]
    [InlineData("Finalizada")]
    [InlineData("Cancelada")]
    public void Auditoria_AccionesCanonicas_SeAceptan(string accion)
    {
        var s = NuevaSesion(NuevaAsignatura(DocenteId(0)).Id, 9, 10);
        Assert.Equal(1, InsertarAuditoriaRaw(s.Id, accion, UsuarioDemoId(), "{}"));
    }

    [Theory]
    [InlineData("creada")]
    [InlineData("CREADA")]
    [InlineData("Creada ")]
    [InlineData(" Creada")]
    [InlineData("Borrada")]
    [InlineData("Procesada")]
    public void Auditoria_AccionInvalida_CheckBinario(string accion)
    {
        var s = NuevaSesion(NuevaAsignatura(DocenteId(0)).Id, 9, 10);
        var ex = SqlAssert.Falla(() => InsertarAuditoriaRaw(s.Id, accion, UsuarioDemoId()), SqlAssert.Restriccion, "CK_AuditoriaSesiones_Accion");
        Assert.Equal(547, ex.Number);
    }

    [Fact]
    public void Auditoria_FkSesionYUsuario_YBorradosNoAction()
    {
        var s = NuevaSesion(NuevaAsignatura(DocenteId(0)).Id, 9, 10);
        var usuario = new Usuario($"qa-{Unico()}@qa.aulacheck.test", "hash-qa", "[QA] Auditor", RolUsuario.Docente, Dia);
        Db.Usuarios.Add(usuario);
        Db.SaveChanges();

        SqlAssert.Falla(() => InsertarAuditoriaRaw(int.MaxValue, "Creada", usuario.Id), SqlAssert.Restriccion, "FK_AuditoriaSesiones_SesionesClase_SesionClaseId");
        SqlAssert.Falla(() => InsertarAuditoriaRaw(s.Id, "Creada", int.MaxValue), SqlAssert.Restriccion, "FK_AuditoriaSesiones_Usuarios_UsuarioId");

        Assert.Equal(1, InsertarAuditoriaRaw(s.Id, "Creada", usuario.Id, "{\"titulo\":\"x\"}"));
        SqlAssert.Falla(() => Db.Database.ExecuteSqlInterpolated($"DELETE FROM academico.SesionesClase WHERE Id = {s.Id}"), SqlAssert.Restriccion, "FK_AuditoriaSesiones_SesionesClase_SesionClaseId");
        SqlAssert.Falla(() => Db.Database.ExecuteSqlInterpolated($"DELETE FROM seguridad.Usuarios WHERE Id = {usuario.Id}"), SqlAssert.Restriccion, "FK_AuditoriaSesiones_Usuarios_UsuarioId");
    }

    [Fact]
    public void Auditoria_DetalleDeMasDe4000_SeRechaza_Y4000SeAcepta()
    {
        var s = NuevaSesion(NuevaAsignatura(DocenteId(0)).Id, 9, 10);
        Assert.Equal(1, InsertarAuditoriaRaw(s.Id, "Modificada", UsuarioDemoId(), new string('x', 4000)));

        var ex = SqlAssert.Falla(() => InsertarAuditoriaRaw(s.Id, "Modificada", UsuarioDemoId(), new string('x', 4001)), TruncadoONulo, string.Empty);
        Assert.Contains(ex.Number, TruncadoONulo);
    }

    [Fact]
    public void Auditoria_PorEf_SeGuardaYSeLeeIgual()
    {
        var s = NuevaSesion(NuevaAsignatura(DocenteId(0)).Id, 9, 10);
        var a = new AuditoriaSesion(s.Id, AccionAuditoriaSesion.Cancelada, UsuarioDemoId(), Dia.AddTicks(1234567), "{\"motivo\":\"Aula sin energía\"}");
        Db.AuditoriaSesiones.Add(a);
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        var leida = Db.AuditoriaSesiones.AsNoTracking().Single(x => x.Id == a.Id);
        Assert.Equal(AccionAuditoriaSesion.Cancelada, leida.Accion);
        Assert.Equal(Dia.AddTicks(1234567), leida.FechaUtc); // datetime2(7): sin pérdida de precisión
        Assert.Equal("{\"motivo\":\"Aula sin energía\"}", leida.Detalle);
        Assert.Equal("Cancelada", Db.Database.SqlQuery<string>($"SELECT Accion AS [Value] FROM academico.AuditoriaSesiones WHERE Id = {a.Id}").AsEnumerable().Single());
    }

    // =====================================================================================================
    // Repositorio: bordes de los conflictos, transiciones condicionales y filtros
    // =====================================================================================================

    [Fact]
    public async Task Repo_HorariosDelDocente_IntervalosSemiabiertos_CanceladasYOtroDocente()
    {
        var d0 = DocenteId(0);
        var d1 = DocenteId(1);
        var a = NuevaAsignatura(d0);
        var b = NuevaAsignatura(d0); // otra asignatura del mismo docente
        var c = NuevaAsignatura(d1); // otro docente
        var s1 = NuevaSesion(a.Id, 10, 11);
        var s2 = NuevaSesion(b.Id, 13, 14);
        NuevaSesion(a.Id, 11, 12, EstadoSesion.Cancelada);
        NuevaSesion(c.Id, 10, 11);
        var repo = Repo();

        async Task<int[]> Ids(double desde, double hasta, int docente, int? excluir = null)
            => (await repo.ListarHorariosDelDocenteAsync(docente, Dia.AddHours(desde), Dia.AddHours(hasta), excluir)).Select(h => h.Id).ToArray();

        Assert.Empty(await Ids(9, 10, d0)); // fin == inicio de s1: no choca
        Assert.Empty(await Ids(11, 12, d0)); // empieza cuando termina s1; la cancelada no cuenta
        Assert.Equal([s1.Id], await Ids(10.5, 10.75, d0)); // contenida
        Assert.Equal([s1.Id], await Ids(9, 10.0001, d0)); // un instante dentro
        Assert.Equal([s1.Id, s2.Id], await Ids(9, 15, d0)); // entre asignaturas del mismo docente, en orden
        Assert.Empty(await Ids(10.5, 10.75, d0, s1.Id)); // edición: se excluye la propia sesión
        Assert.Single(await Ids(10, 11, d1)); // otro docente: solo su sesión
        Assert.DoesNotContain(s1.Id, await Ids(10, 11, d1));

        var horario = Assert.Single(await repo.ListarHorariosDelDocenteAsync(d0, Dia.AddHours(10), Dia.AddHours(11), null));
        Assert.Equal(DateTimeKind.Utc, horario.InicioProgramadoUtc.Kind);
        Assert.Equal(a.Id, horario.AsignaturaId);
    }

    [Fact]
    public async Task Repo_TransicionesCondicionales_AfectanCeroFilasSiElEstadoNoEsElEsperado()
    {
        var a = NuevaAsignatura(DocenteId(0));
        var s = NuevaSesion(a.Id, 10, 11);
        var repo = Repo();

        Assert.Equal(0, await repo.FinalizarAsync(s.Id, Dia.AddHours(11)));
        Assert.Equal(1, await repo.IniciarAsync(s.Id, Dia.AddHours(10)));
        Assert.Equal(0, await repo.IniciarAsync(s.Id, Dia.AddHours(10))); // iniciar dos veces
        Assert.Equal(0, await repo.CancelarAsync(s.Id)); // cancelar en curso
        Assert.Equal(EstadoSesion.EnCurso, await repo.ObtenerEstadoAsync(s.Id));
        Assert.Equal(s.Id, await repo.ObtenerOtraSesionEnCursoAsync(a.DocenteId, int.MaxValue));
        Assert.Null(await repo.ObtenerOtraSesionEnCursoAsync(a.DocenteId, s.Id));
        Assert.Equal(1, await repo.FinalizarAsync(s.Id, Dia.AddHours(10.5)));
        Assert.Equal(0, await repo.FinalizarAsync(s.Id, Dia.AddHours(10.5)));

        var acceso = await repo.ObtenerAccesoAsync(s.Id);
        Assert.NotNull(acceso);
        Assert.Equal(EstadoSesion.Finalizada, acceso.Estado);
        Assert.Equal(Dia.AddHours(10), acceso.InicioRealUtc);
        Assert.Equal(DateTimeKind.Utc, acceso.InicioRealUtc!.Value.Kind);

        var p = NuevaSesion(a.Id, 12, 13);
        Assert.Equal(1, await repo.CancelarAsync(p.Id));
        Assert.Equal(0, await repo.CancelarAsync(p.Id));
        Assert.Equal(0, await repo.IniciarAsync(p.Id, Dia));
        Assert.Equal(0, await repo.ActualizarProgramadaAsync(p.Id, new ValoresSesionProgramada("X", Dia.AddHours(20), Dia.AddHours(21), 10, 75m, false)));
        Assert.Null(await repo.ObtenerEstadoAsync(int.MaxValue));
    }

    [Fact]
    public async Task Repo_ActualizarProgramada_ContraElIndiceUnico_LanzaConflictoConcurrente()
    {
        var a = NuevaAsignatura(DocenteId(0));
        var s1 = NuevaSesion(a.Id, 10, 11);
        var s2 = NuevaSesion(a.Id, 12, 13);

        var ex = await Assert.ThrowsAsync<ConflictoConcurrenteException>(() =>
            Repo().ActualizarProgramadaAsync(s2.Id, new ValoresSesionProgramada("[QA] Movida", Dia.AddHours(10), Dia.AddHours(10.5), 10, 75m, false)));
        Assert.Equal(2601, PrimeraSqlException(ex).Number);
        Assert.DoesNotContain("2031", ex.Message, StringComparison.Ordinal); // el mensaje no incluye los valores
        Assert.NotEqual(s1.Id, s2.Id);
    }

    [Fact]
    public async Task Repo_Listar_FiltrosYAlcances()
    {
        var d0 = DocenteId(0);
        var a = NuevaAsignatura(d0);
        var b = NuevaAsignatura(DocenteId(1));
        var serie = Guid.NewGuid();
        var s1 = NuevaSesion(a.Id, 10, 11, serie: serie);
        var s2 = NuevaSesion(a.Id, 34, 35, serie: serie);
        var s3 = NuevaSesion(a.Id, 58, 59, EstadoSesion.Cancelada);
        var s4 = NuevaSesion(b.Id, 10, 11);
        var repo = Repo();

        async Task<int[]> Ids(int? asignatura = null, EstadoSesion? estado = null, double? desde = null, double? hasta = null, Guid? serieId = null, int? docente = null, int? estudiante = null)
            => (await repo.ListarAsync(new FiltroSesiones(1, 100, asignatura, estado, desde is null ? null : Dia.AddHours(desde.Value), hasta is null ? null : Dia.AddHours(hasta.Value), serieId, docente, estudiante)))
                .Items.Where(i => i.Id == s1.Id || i.Id == s2.Id || i.Id == s3.Id || i.Id == s4.Id).Select(i => i.Id).ToArray();

        Assert.Equal([s1.Id, s2.Id, s3.Id], await Ids(asignatura: a.Id));
        Assert.Equal([s3.Id], await Ids(asignatura: a.Id, estado: EstadoSesion.Cancelada));
        Assert.Equal([s1.Id, s4.Id, s2.Id], await Ids(desde: 10, hasta: 58)); // desde ≤ inicio < hasta; orden por inicio e Id
        Assert.Equal([s2.Id], await Ids(desde: 10.0001, hasta: 58));
        Assert.Empty(await Ids(desde: 58.0001, hasta: 10)); // desde > hasta: vacío
        Assert.Equal([s1.Id, s2.Id], await Ids(serieId: serie));
        Assert.Equal([s4.Id], await Ids(docente: DocenteId(1), asignatura: b.Id));
        Assert.Empty(await Ids(docente: d0, asignatura: b.Id));

        // Estudiante: solo con matrícula Activa.
        var e = new Estudiante("QA-" + Unico(), "[QA] Alcance", $"qa-{Unico()}@qa.aulacheck.test");
        Db.Estudiantes.Add(e);
        Db.SaveChanges();
        var m = new Matricula(a.Id, e.Id, Dia);
        Db.Matriculas.Add(m);
        Db.SaveChanges();
        Assert.Equal([s1.Id, s2.Id, s3.Id], await Ids(estudiante: e.Id));
        Assert.True(await repo.TieneMatriculaActivaAsync(e.Id, a.Id));
        Assert.False(await repo.TieneMatriculaActivaAsync(e.Id, b.Id));

        m.Retirar();
        Db.SaveChanges();
        Assert.Empty(await Ids(estudiante: e.Id));
        Assert.False(await repo.TieneMatriculaActivaAsync(e.Id, a.Id));

        var detalle = (await repo.ListarPorSerieAsync(serie)).Select(d => d.Id).ToArray();
        Assert.Equal([s1.Id, s2.Id], detalle);
        var dto = await repo.ObtenerDetalleAsync(s1.Id);
        Assert.NotNull(dto);
        Assert.Equal(serie, dto.SerieId);
        Assert.Equal(DateTimeKind.Utc, dto.InicioProgramadoUtc.Kind);
        Assert.Equal(a.Codigo, dto.Asignatura.Codigo);
    }
}
