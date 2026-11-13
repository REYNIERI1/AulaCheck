using AulaCheck.DatabaseTests.Infraestructura;
using AulaCheck.Domain.Entities.Academico;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.DatabaseTests;

/// <summary>
/// (g) Restricciones CHECK (SqlException 547). Se usa SQL directo (ExecuteSqlRaw / ExecuteSqlInterpolated, dentro de
/// la transacción) para saltarse las validaciones del dominio y probar la base. Casos tabulados con los límites.
/// </summary>
[Collection(BaseDePruebas.NombreColeccion)]
public sealed class RestriccionesCheckTests(AislamientoFixture fixture) : PruebaTransaccional(fixture)
{
    private int InsertarUsuarioRaw(string rol)
        => Db.Database.ExecuteSqlInterpolated(
            $"INSERT INTO seguridad.Usuarios (Email, PasswordHash, NombreCompleto, Rol) VALUES ({"qa-" + Unico() + "@demo.aulacheck.test"}, N'hash-qa', N'[QA] Raw', {rol})");

    [Theory]
    [InlineData("Admin")]
    [InlineData("Docentes")]
    [InlineData("")]
    public void Usuario_RolInvalido_SeRechaza(string rol)
    {
        SqlAssert.Falla(() => InsertarUsuarioRaw(rol), SqlAssert.Restriccion, "CK_Usuarios_Rol");
    }

    /// <summary>
    /// REGRESIÓN D-02 (Fase 2 → corregido en Fase 3). Los CHECK de enums usan comparación binaria y rechazan espacios
    /// finales, así que las variantes no canónicas ya no se aceptan.
    /// </summary>
    [Theory]
    [InlineData("docente")]
    [InlineData("DOCENTE")]
    [InlineData("Docente ")]
    [InlineData("Docente  ")]
    [InlineData(" Docente")]
    [InlineData("administrador")]
    [InlineData("Administrador ")]
    [InlineData("ESTUDIANTE")]
    public void Regresion_D02_CheckDeRolRechazaVariantesDeMayusculasYEspacios(string rol)
    {
        var sql = SqlAssert.Falla(() => InsertarUsuarioRaw(rol), SqlAssert.Restriccion, "CK_Usuarios_Rol");
        Assert.Equal(547, sql.Number);
    }

    [Theory]
    [InlineData("ingreso")]
    [InlineData("INGRESO")]
    [InlineData("Ingreso ")]
    [InlineData("salida")]
    public void Regresion_D02_CheckDeTipoEventoRechazaVariantes(string tipo)
    {
        var eventoId = Db.EventosParticipante.AsNoTracking().OrderBy(e => e.Id).Select(e => e.Id).First();

        var sql = SqlAssert.Falla(
            () => Db.Database.ExecuteSqlInterpolated($"UPDATE integracion.EventosParticipante SET TipoEvento = {tipo} WHERE Id = {eventoId}"),
            SqlAssert.Restriccion,
            "CK_EventosParticipante_TipoEvento");
        Assert.Equal(547, sql.Number);
    }

    [Theory]
    [InlineData("Ingreso")]
    [InlineData("Salida")]
    public void Regresion_D02_CheckDeTipoEventoAceptaLosValoresCanonicos(string tipo)
    {
        var eventoId = Db.EventosParticipante.AsNoTracking().OrderBy(e => e.Id).Select(e => e.Id).First();

        Assert.Equal(1, Db.Database.ExecuteSqlInterpolated($"UPDATE integracion.EventosParticipante SET TipoEvento = {tipo} WHERE Id = {eventoId}"));
    }

    [Theory]
    [InlineData("activa", "CK_Matriculas_Estado", "UPDATE academico.Matriculas SET Estado = {0} WHERE Id = (SELECT MIN(Id) FROM academico.Matriculas)")]
    [InlineData("Finalizada ", "CK_SesionesClase_Estado", "UPDATE academico.SesionesClase SET Estado = {0} WHERE Id = (SELECT MIN(Id) FROM academico.SesionesClase)")]
    [InlineData("ESTUDIANTE", "CK_VinculosExternos_TipoEntidad", "UPDATE integracion.VinculosExternos SET TipoEntidad = {0} WHERE Id = (SELECT MIN(Id) FROM integracion.VinculosExternos WHERE TipoEntidad = N'Estudiante')")]
    public void Regresion_D02_OtrosCheckDeEnumsRechazanVariantes(string valor, string restriccion, string sentencia)
    {
        SqlAssert.Falla(() => Db.Database.ExecuteSqlRaw(sentencia, valor), SqlAssert.Restriccion, restriccion);
    }

    [Theory]
    [InlineData("Docente")]
    [InlineData("Estudiante")]
    [InlineData("Administrador")]
    public void Usuario_RolValido_SeAcepta(string rol)
    {
        Assert.Equal(1, InsertarUsuarioRaw(rol));
    }

    /// <summary>REGRESIÓN D-02: existen exactamente 12 CHECK de enums (9 + CK_AuditoriaSesiones_Accion de la Fase 6 + Resultado y Anomalia de EventosParticipante de la Fase 7), todos binarios, habilitados y confiables.</summary>
    [Fact]
    public void Regresion_D02_HayDoceCheckDeEnumsBinariosYConfiables()
    {
        var esperados = new[]
        {
            "CK_AjustesAsistencia_EstadoAnterior",
            "CK_AjustesAsistencia_EstadoNuevo",
            "CK_Asistencias_Estado",
            "CK_AuditoriaSesiones_Accion",
            "CK_EventosParticipante_Anomalia",
            "CK_EventosParticipante_Resultado",
            "CK_EventosParticipante_TipoEvento",
            "CK_Matriculas_Estado",
            "CK_SesionesClase_Estado",
            "CK_Sincronizaciones_Resultado",
            "CK_Usuarios_Rol",
            "CK_VinculosExternos_TipoEntidad",
        };

        var binarios = Db.Database.SqlQueryRaw<string>(
                "SELECT name + '|' + CAST(is_disabled AS varchar(1)) + CAST(is_not_trusted AS varchar(1)) + '|' + " +
                "CASE WHEN definition LIKE '%datalength(rtrim(%' THEN 'rtrim' ELSE 'sin-rtrim' END AS [Value] " +
                "FROM sys.check_constraints WHERE definition LIKE '%Latin1_General_100_BIN2%'")
            .AsEnumerable().Order(StringComparer.Ordinal).ToList();

        Assert.Equal(esperados.Select(n => n + "|00|rtrim"), binarios);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(10, true)]
    [InlineData(60, true)]
    [InlineData(61, false)]
    public void Sesion_ToleranciaMinutos_Limites(int tolerancia, bool aceptada)
    {
        var sesion = CrearSesionDePrueba();
        void Accion() => Db.Database.ExecuteSqlInterpolated(
            $"UPDATE academico.SesionesClase SET ToleranciaMinutos = {tolerancia} WHERE Id = {sesion.Id}");

        if (aceptada)
        {
            Accion();
        }
        else
        {
            SqlAssert.Falla(Accion, SqlAssert.Restriccion, "CK_SesionesClase_ToleranciaMinutos");
        }
    }

    [Theory]
    [InlineData("-0.01", false)]
    [InlineData("0", true)]
    [InlineData("75", true)]
    [InlineData("100", true)]
    [InlineData("100.01", false)]
    [InlineData("101", false)]
    public void Sesion_PorcentajeMinimo_Limites(string porcentaje, bool aceptado)
    {
        var sesion = CrearSesionDePrueba();
        var valor = decimal.Parse(porcentaje, System.Globalization.CultureInfo.InvariantCulture);
        void Accion() => Db.Database.ExecuteSqlInterpolated(
            $"UPDATE academico.SesionesClase SET PorcentajeMinimo = {valor} WHERE Id = {sesion.Id}");

        if (aceptado)
        {
            Accion();
        }
        else
        {
            SqlAssert.Falla(Accion, SqlAssert.Restriccion, "CK_SesionesClase_PorcentajeMinimo");
        }
    }

    [Theory]
    [InlineData(-30)]
    [InlineData(0)]
    public void Sesion_FinProgramadoNoPosteriorAlInicio_SeRechaza(int minutosRespectoAlInicio)
    {
        var sesion = CrearSesionDePrueba();

        SqlAssert.Falla(
            () => Db.Database.ExecuteSqlInterpolated(
                $"UPDATE academico.SesionesClase SET FinProgramadoUtc = DATEADD(minute, {minutosRespectoAlInicio}, InicioProgramadoUtc) WHERE Id = {sesion.Id}"),
            SqlAssert.Restriccion,
            "CK_SesionesClase_FinProgramado");
    }

    [Fact]
    public void Sesion_FinRealAnteriorAlInicioReal_SeRechaza()
    {
        var sesion = CrearSesionDePrueba();

        SqlAssert.Falla(
            () => Db.Database.ExecuteSqlInterpolated(
                $"UPDATE academico.SesionesClase SET InicioRealUtc = {Base}, FinRealUtc = {Base.AddMinutes(-1)} WHERE Id = {sesion.Id}"),
            SqlAssert.Restriccion,
            "CK_SesionesClase_FinReal");
    }

    [Fact]
    public void Sesion_EstadoInvalido_SeRechaza()
    {
        // Fase 6: 'Cancelada' pasó a ser válido; se usan valores que siguen fuera del dominio.
        var sesion = CrearSesionDePrueba();

        foreach (var invalido in new[] { "Suspendida", "cancelada", "Cancelada ", "Anulada" })
        {
            SqlAssert.Falla(
                () => Db.Database.ExecuteSqlInterpolated($"UPDATE academico.SesionesClase SET Estado = {invalido} WHERE Id = {sesion.Id}"),
                SqlAssert.Restriccion,
                "CK_SesionesClase_Estado");
        }
    }

    [Theory]
    [InlineData("Programada")]
    [InlineData("EnCurso")]
    [InlineData("Finalizada")]
    [InlineData("Procesada")]
    [InlineData("Cancelada")]
    public void Sesion_EstadosCanonicos_SeAceptan_IncluidaCanceladaDeLaFase6(string estado)
    {
        var sesion = CrearSesionDePrueba();
        Assert.Equal(1, Db.Database.ExecuteSqlInterpolated($"UPDATE academico.SesionesClase SET Estado = {estado} WHERE Id = {sesion.Id}"));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public void Participacion_SalidaRespectoALaEntrada(int minutos, bool aceptada)
    {
        var sesion = CrearSesionDePrueba();
        var participacion = new Participacion(sesion.Id, EstudianteId("DEMO-0001"), Base);
        Db.Participaciones.Add(participacion);
        Db.SaveChanges();
        void Accion() => Db.Database.ExecuteSqlInterpolated(
            $"UPDATE academico.Participaciones SET SalidaUtc = DATEADD(minute, {minutos}, EntradaUtc) WHERE Id = {participacion.Id}");

        if (aceptada)
        {
            Accion();
        }
        else
        {
            SqlAssert.Falla(Accion, SqlAssert.Restriccion, "CK_Participaciones_SalidaUtc");
        }
    }

    [Theory]
    [InlineData("Pausa")]
    [InlineData("Ingresos")]
    public void Evento_TipoEventoInvalido_SeRechaza(string tipo)
    {
        var eventoId = Db.EventosParticipante.AsNoTracking().OrderBy(e => e.Id).Select(e => e.Id).First();

        SqlAssert.Falla(
            () => Db.Database.ExecuteSqlInterpolated($"UPDATE integracion.EventosParticipante SET TipoEvento = {tipo} WHERE Id = {eventoId}"),
            SqlAssert.Restriccion,
            "CK_EventosParticipante_TipoEvento");
    }

    [Fact]
    public void Matricula_EstadoInvalido_SeRechaza()
    {
        var matriculaId = Db.Matriculas.AsNoTracking().OrderBy(m => m.Id).Select(m => m.Id).First();

        SqlAssert.Falla(
            () => Db.Database.ExecuteSqlRaw("UPDATE academico.Matriculas SET Estado = N'Suspendida' WHERE Id = {0}", matriculaId),
            SqlAssert.Restriccion,
            "CK_Matriculas_Estado");
    }

    [Fact]
    public void VinculoExterno_TipoEntidadInvalido_SeRechaza()
    {
        var vinculoId = Db.VinculosExternos.AsNoTracking().OrderBy(v => v.Id).Select(v => v.Id).First();

        SqlAssert.Falla(
            () => Db.Database.ExecuteSqlRaw("UPDATE integracion.VinculosExternos SET TipoEntidad = N'Usuario' WHERE Id = {0}", vinculoId),
            SqlAssert.Restriccion,
            "CK_VinculosExternos_TipoEntidad");
    }

    [Fact]
    public void Sincronizacion_ResultadoInvalido_SeRechaza()
    {
        SqlAssert.Falla(
            () => Db.Database.ExecuteSqlRaw(
                "INSERT INTO integracion.Sincronizaciones (Proveedor, Tipo, InicioUtc, Resultado) VALUES (N'CanvasSimulator', N'QA', SYSUTCDATETIME(), N'Parcial')"),
            SqlAssert.Restriccion,
            "CK_Sincronizaciones_Resultado");
    }

    [Theory]
    [InlineData("Estado = N'Presente2'", "CK_Asistencias_Estado")]
    [InlineData("MinutosConectado = -0.01", "CK_Asistencias_MinutosConectado")]
    [InlineData("PorcentajeConexion = 100.01", "CK_Asistencias_PorcentajeConexion")]
    [InlineData("PorcentajeConexion = -1", "CK_Asistencias_PorcentajeConexion")]
    [InlineData("NumeroReconexiones = -1", "CK_Asistencias_NumeroReconexiones")]
    public void Asistencia_ValoresFueraDeRango_SeRechazan(string asignacion, string restriccion)
    {
        var asistencia = new Asistencia(SesionFinalizadaId(), EstudianteId("DEMO-0001"), Domain.Enums.EstadoAsistencia.Presente, Base, Base.AddMinutes(90), 89m, 98.89m, 0, Base);
        Db.Asistencias.Add(asistencia);
        Db.SaveChanges();

        // Las asignaciones provienen de los InlineData fijos de esta prueba.
#pragma warning disable EF1002
        SqlAssert.Falla(
            () => Db.Database.ExecuteSqlRaw($"UPDATE academico.Asistencias SET {asignacion} WHERE Id = {asistencia.Id}"),
            SqlAssert.Restriccion,
            restriccion);
#pragma warning restore EF1002
    }

    [Fact]
    public void AjusteAsistencia_EstadoInvalido_SeRechaza()
    {
        var docenteUsuarioId = Db.Docentes.AsNoTracking().OrderBy(d => d.Id).Select(d => d.UsuarioId).First();
        var asistencia = new Asistencia(SesionFinalizadaId(), EstudianteId("DEMO-0007"), Domain.Enums.EstadoAsistencia.Ausente, null, null, 0m, 0m, 0, Base);
        Db.Asistencias.Add(asistencia);
        Db.SaveChanges();

        SqlAssert.Falla(
            () => Db.Database.ExecuteSqlInterpolated(
                $"INSERT INTO academico.AjustesAsistencia (AsistenciaId, EstadoAnterior, EstadoNuevo, Motivo, UsuarioId, FechaUtc) VALUES ({asistencia.Id}, N'Ausente', N'Perdonado', N'[QA]', {docenteUsuarioId}, {Base})"),
            SqlAssert.Restriccion,
            "CK_AjustesAsistencia_EstadoNuevo");
    }
}
