using AulaCheck.DatabaseTests.Infraestructura;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.DatabaseTests;

/// <summary>
/// Fase 7 contra AulaCheckDB (transacción con rollback): migración <c>Fase7IngestaZoom</c> (columnas, CHECK, índices,
/// FK y datos existentes), unicidad de los vínculos y de la clave de idempotencia y la acción
/// <c>ParticipanteVinculado</c> de la auditoría. Solo filas [QA] dentro de la transacción.
/// </summary>
[Collection(BaseDePruebas.NombreColeccion)]
public sealed class ZoomFase7Tests(AislamientoFixture fixture) : PruebaTransaccional(fixture)
{

    private long PrimerEventoId() => Db.Database.SqlQueryRaw<long>("SELECT MIN(Id) AS [Value] FROM integracion.EventosParticipante").AsEnumerable().Single();

    private (int SesionId, int ReunionId, int EstudianteId, int UsuarioId) Preparar()
    {
        var sesion = CrearSesionDePrueba();
        var reunion = CrearReunionDePrueba(sesion.Id);
        var u = Unico();
        var e = new Estudiante("QA-" + u, "[QA] Zoom " + u, $"qa-{u}@qa.aulacheck.test");
        Db.Estudiantes.Add(e);
        var usuario = new Usuario($"qa-{u}@qa.aulacheck.test", "hash-qa", "[QA] Docente", RolUsuario.Docente, Base);
        Db.Usuarios.Add(usuario);
        Db.SaveChanges();
        return (sesion.Id, reunion.Id, e.Id, usuario.Id);
    }

    [Fact]
    public void DatosExistentes_LosEventosDemoQuedanAceptadosYSinAnomalia_YLasParticipacionesIntactas()
    {
        Assert.Equal(26, Db.EventosParticipante.AsNoTracking().Count(e => e.ReunionVirtualId == 1));
        Assert.All(Db.EventosParticipante.AsNoTracking().Where(e => e.ReunionVirtualId == 1).ToList(), e =>
        {
            Assert.Equal(ResultadoEvento.Aceptado, e.Resultado);
            Assert.Null(e.Anomalia);
        });
        Assert.Equal(2, Db.EventosParticipante.AsNoTracking().Count(e => e.ReunionVirtualId == 1 && e.EstudianteId == null));
        Assert.Equal(12, Db.Participaciones.AsNoTracking().Count(p => p.SesionClaseId == 1));
        Assert.Equal(0, Db.VinculosParticipante.AsNoTracking().Count());
    }

    [Theory]
    [InlineData("Aceptado", true)]
    [InlineData("Rechazado", true)]
    [InlineData("aceptado", false)]
    [InlineData("Aceptado ", false)]
    [InlineData("Duplicado", false)]
    public void Evento_Resultado_CheckBinario(string valor, bool aceptado)
    {
        var id = PrimerEventoId();
        void Accion() => Db.Database.ExecuteSqlInterpolated($"UPDATE integracion.EventosParticipante SET Resultado = {valor} WHERE Id = {id}");
        if (aceptado)
        {
            Accion();
        }
        else
        {
            SqlAssert.Falla(Accion, SqlAssert.Restriccion, "CK_EventosParticipante_Resultado");
        }
    }

    [Theory]
    [InlineData("INGRESO_REPETIDO", true)]
    [InlineData("SALIDA_SIN_ENTRADA", true)]
    [InlineData("AJUSTADO_AL_INICIO", true)]
    [InlineData("AJUSTADO_AL_FIN", true)]
    [InlineData("EVENTO_TARDIO", true)]
    [InlineData("EVENTO_FUTURO", true)]
    [InlineData("FUERA_DE_HORARIO", true)]
    [InlineData("ASISTENCIA_PROCESADA", true)]
    [InlineData(null, true)]
    [InlineData("evento_tardio", false)]
    [InlineData("EVENTO_TARDIO ", false)]
    [InlineData("DUPLICADO", false)]
    [InlineData("", false)]
    public void Evento_Anomalia_CheckBinario(string? valor, bool aceptado)
    {
        var id = PrimerEventoId();
        void Accion() => Db.Database.ExecuteSqlInterpolated($"UPDATE integracion.EventosParticipante SET Anomalia = {valor} WHERE Id = {id}");
        if (aceptado)
        {
            Accion();
        }
        else
        {
            SqlAssert.Falla(Accion, SqlAssert.Restriccion, "CK_EventosParticipante_Anomalia");
        }
    }

    [Fact]
    public void Evento_InsertSinResultado_UsaElDefaultAceptado_YLaClaveEsUnicaGlobalmente()
    {
        var (_, reunion, _, _) = Preparar();
        var clave = "QA-CLAVE:" + Unico();
        Assert.Equal(1, Db.Database.ExecuteSqlInterpolated(
            $"INSERT INTO integracion.EventosParticipante (ReunionVirtualId, IdParticipanteExterno, NombreMostrado, TipoEvento, OcurridoEnUtc, ClaveIdempotencia) VALUES ({reunion}, N'P', N'[QA] P', N'Ingreso', {Base}, {clave})"));
        Assert.Equal("Aceptado", Db.Database.SqlQuery<string>($"SELECT Resultado AS [Value] FROM integracion.EventosParticipante WHERE ClaveIdempotencia = {clave}").AsEnumerable().Single());

        // La misma clave en OTRA reunión también se rechaza: la unicidad es global (base del defecto D7-1).
        var otra = CrearReunionDePrueba(CrearSesionDePruebaEn(Base.AddDays(1)).Id);
        SqlAssert.Falla(
            () => Db.Database.ExecuteSqlInterpolated(
                $"INSERT INTO integracion.EventosParticipante (ReunionVirtualId, IdParticipanteExterno, NombreMostrado, TipoEvento, OcurridoEnUtc, ClaveIdempotencia) VALUES ({otra.Id}, N'Q', N'[QA] Q', N'Ingreso', {Base}, {clave})"),
            SqlAssert.Duplicado,
            "UX_EventosParticipante_ClaveIdempotencia");
    }

    private SesionClase CrearSesionDePruebaEn(DateTime inicio)
    {
        var s = new SesionClase(AsignaturaId(), "[QA] Zoom " + Unico(), inicio, inicio.AddMinutes(90));
        Db.SesionesClase.Add(s);
        Db.SaveChanges();
        return s;
    }

    [Fact]
    public void Vinculo_UnicoPorReunionYParticipante_FksNoAction()
    {
        var (_, reunion, estudiante, usuario) = Preparar();
        Db.VinculosParticipante.Add(new VinculoParticipante(reunion, "SIM-P-0101", estudiante, usuario, Base));
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        Db.VinculosParticipante.Add(new VinculoParticipante(reunion, "SIM-P-0101", estudiante, usuario, Base));
        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_VinculosParticipante_Reunion_Participante");
        Db.ChangeTracker.Clear();

        // Otro participante de la misma reunión, mismo estudiante: permitido (varios dispositivos).
        Db.VinculosParticipante.Add(new VinculoParticipante(reunion, "SIM-P-0102", estudiante, usuario, Base));
        Db.SaveChanges();

        SqlAssert.Falla(() => Db.Database.ExecuteSqlInterpolated($"DELETE FROM academico.Estudiantes WHERE Id = {estudiante}"), SqlAssert.Restriccion, "FK_VinculosParticipante_Estudiantes_EstudianteId");
        SqlAssert.Falla(() => Db.Database.ExecuteSqlInterpolated($"DELETE FROM seguridad.Usuarios WHERE Id = {usuario}"), SqlAssert.Restriccion, "FK_VinculosParticipante_Usuarios_UsuarioId");
        SqlAssert.Falla(() => Db.Database.ExecuteSqlInterpolated($"DELETE FROM integracion.ReunionesVirtuales WHERE Id = {reunion}"), SqlAssert.Restriccion, "FK_VinculosParticipante_ReunionesVirtuales_ReunionVirtualId");
        SqlAssert.Falla(
            () => Db.Database.ExecuteSqlInterpolated($"INSERT INTO integracion.VinculosParticipante (ReunionVirtualId, IdParticipanteExterno, EstudianteId, UsuarioId, FechaUtc) VALUES ({reunion}, N'X', {int.MaxValue}, {usuario}, {Base})"),
            SqlAssert.Restriccion,
            "FK_VinculosParticipante_Estudiantes_EstudianteId");
    }

    [Theory]
    [InlineData("ParticipanteVinculado", true)]
    [InlineData("AsistenciaProcesada", true)] // Fase 8
    [InlineData("AsistenciaRecalculada", true)] // Fase 8
    [InlineData("asistenciaprocesada", false)] // Fase 8
    [InlineData("participantevinculado", false)]
    [InlineData("ParticipanteVinculado ", false)]
    public void Auditoria_AccionParticipanteVinculado_CabeYEsCanonica(string accion, bool aceptada)
    {
        var (sesion, _, _, usuario) = Preparar();
        void Accion() => Db.Database.ExecuteSqlInterpolated(
            $"INSERT INTO academico.AuditoriaSesiones (SesionClaseId, Accion, UsuarioId, FechaUtc, Detalle) VALUES ({sesion}, {accion}, {usuario}, {Base}, N'{{}}')");
        if (aceptada)
        {
            Accion();
            Assert.InRange(accion.Length, 19, 30);
        }
        else
        {
            SqlAssert.Falla(Accion, SqlAssert.Restriccion, "CK_AuditoriaSesiones_Accion");
        }
    }

    [Fact]
    public void Indices_DeLaFase7()
    {
        foreach (var (indice, tabla) in new[]
        {
            ("IX_EventosParticipante_ReunionVirtualId_IdParticipanteExterno", "integracion.EventosParticipante"),
            ("UX_VinculosParticipante_Reunion_Participante", "integracion.VinculosParticipante"),
            ("IX_VinculosParticipante_EstudianteId", "integracion.VinculosParticipante"),
        })
        {
            Assert.Equal(1, Db.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM sys.indexes WHERE name = {indice} AND object_id = OBJECT_ID({tabla})").AsEnumerable().Single());
        }

        Assert.Equal(1, Db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM sys.indexes WHERE name = 'UX_VinculosParticipante_Reunion_Participante' AND is_unique = 1").AsEnumerable().Single());
    }
}
