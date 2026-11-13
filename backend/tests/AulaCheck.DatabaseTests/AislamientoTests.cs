using AulaCheck.DatabaseTests.Infraestructura;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;

namespace AulaCheck.DatabaseTests;

/// <summary>
/// (j) Aislamiento. Además de estas pruebas:
/// - cada prueba compara, tras su rollback, los conteos con los iniciales (<see cref="PruebaTransaccional"/>);
/// - el fixture de la colección compara los conteos antes y después de toda la colección (<see cref="AislamientoFixture"/>).
/// </summary>
[Collection(BaseDePruebas.NombreColeccion)]
public sealed class AislamientoTests(AislamientoFixture fixture) : PruebaTransaccional(fixture)
{
    private readonly AislamientoFixture _fixture = fixture;

    [Fact]
    public void LosConteosInicialesSonLosDeLosDatosDemo()
    {
        // Fase 5: dos estados válidos. Con 2026-III sincronizado se suman exactamente los datos importados (1 asignatura,
        // 5 estudiantes, 11 matrículas y sus 17 vínculos CanvasSimulator, verificados por Detectar) y la bitácora tiene al
        // menos una ejecución (crece con cada sincronización real, así que se comprueba aparte).
        var sincronizado = DatosCanvasImportados.Detectar(Db) == EstadoDatosDemo.Sincronizado2026III;
        var esperados = new Dictionary<string, long>
        {
            ["seguridad.Usuarios"] = 11,
            ["academico.Docentes"] = 2,
            ["academico.Estudiantes"] = sincronizado ? 15 : 10,
            ["academico.Asignaturas"] = sincronizado ? 4 : 3,
            ["academico.Matriculas"] = sincronizado ? 33 : 22,
            ["academico.SesionesClase"] = 2,
            ["academico.Participaciones"] = 12,
            ["academico.Asistencias"] = 0,
            ["academico.AjustesAsistencia"] = 0,
            ["integracion.VinculosExternos"] = sincronizado ? 30 : 13,
            ["integracion.ReunionesVirtuales"] = 1,
            ["integracion.EventosParticipante"] = 26,
            ["seguridad.TokensRevocados"] = 0,
            ["academico.AuditoriaSesiones"] = 0, // Fase 6: la tabla nace vacía y las pruebas nunca dejan filas
            ["integracion.VinculosParticipante"] = 0, // Fase 7
        };

        var bitacoras = _fixture.ConteosIniciales["integracion.Sincronizaciones"];
        Assert.True(sincronizado ? bitacoras >= 1 : bitacoras == 0, $"integracion.Sincronizaciones: {bitacoras} filas (sincronizado: {sincronizado})");
        Assert.Equal(bitacoras, Db.Sincronizaciones.LongCount(s => s.Proveedor == DatosCanvasImportados.Proveedor && s.Resultado != ResultadoSincronizacion.EnCurso));

        Assert.Equal(16, _fixture.ConteosIniciales.Count); // Fase 6: + academico.AuditoriaSesiones; Fase 7: + integracion.VinculosParticipante
        foreach (var (tabla, filas) in esperados)
        {
            Assert.True(filas == _fixture.ConteosIniciales[tabla], $"{tabla}: esperado {filas}, real {_fixture.ConteosIniciales[tabla]}");
        }
    }

    [Fact]
    public void LoInsertadoEsVisibleDentroDeLaTransaccionPeroNoFuera()
    {
        Db.Usuarios.Add(new Usuario($"qa-{Unico()}@demo.aulacheck.test", "hash-qa", "[QA] Temporal", RolUsuario.Docente, Base));
        Db.SaveChanges();

        // Dentro de la transacción se ve la fila nueva.
        Assert.Equal(_fixture.ConteosIniciales["seguridad.Usuarios"] + 1, Db.Usuarios.LongCount());

        // Tras el rollback (en Dispose) la base vuelve a 11 usuarios; Dispose lo verifica y falla si no.
    }

    [Fact]
    public void ElRollbackDeshaceUnaTransaccionIndependiente()
    {
        using (var otro = BaseDePruebas.CrearContexto())
        using (var tx = otro.Database.BeginTransaction())
        {
            otro.Usuarios.Add(new Usuario($"qa-{Unico()}@demo.aulacheck.test", "hash-qa", "[QA] Temporal", RolUsuario.Estudiante, Base));
            otro.SaveChanges();
            tx.Rollback();
        }

        using var verificacion = BaseDePruebas.CrearContexto();
        Assert.Equal(_fixture.ConteosIniciales["seguridad.Usuarios"], verificacion.Usuarios.LongCount());
    }
}
