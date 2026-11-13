using AulaCheck.DatabaseTests.Infraestructura;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AulaCheck.DatabaseTests;

/// <summary>(a) Estructura: esquemas, tablas, migración aplicada y sin migraciones pendientes. Solo lectura.</summary>
[Collection(BaseDePruebas.NombreColeccion)]
public sealed class EstructuraTests(AislamientoFixture fixture) : PruebaTransaccional(fixture)
{
    [Fact]
    public void EstaConectadoAAulaCheckDB()
    {
        var nombre = Db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").AsEnumerable().Single();
        Assert.Equal("AulaCheckDB", nombre);
    }

    [Theory]
    [InlineData("seguridad")]
    [InlineData("academico")]
    [InlineData("integracion")]
    public void ExisteElEsquema(string esquema)
    {
        var existe = Db.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM sys.schemas WHERE name = {esquema}")
            .AsEnumerable().Single();
        Assert.Equal(1, existe);
    }

    [Fact]
    public void ExistenLas16TablasEnSusEsquemas()
    {
        var tablas = Db.Database
            .SqlQueryRaw<string>(
                "SELECT s.name + '.' + t.name AS [Value] FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id " +
                "WHERE s.name IN ('seguridad', 'academico', 'integracion')")
            .ToList();

        Assert.Equal(16, tablas.Count); // Fase 4: + TokensRevocados; Fase 6: + AuditoriaSesiones; Fase 7: + VinculosParticipante
        Assert.Equal(BaseDePruebas.Tablas.Order(StringComparer.Ordinal), tablas.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void LasMigracionesInicialFase3Fase4YFase6EstanAplicadas()
    {
        var aplicadas = Db.Database.GetAppliedMigrations().ToList();

        Assert.Equal(6, aplicadas.Count);
        Assert.EndsWith("_InicialAulaCheck", aplicadas[0], StringComparison.Ordinal);
        Assert.EndsWith("_Fase3SeguridadYRoles", aplicadas[1], StringComparison.Ordinal);
        Assert.EndsWith("_Fase4SesionesYRevocacion", aplicadas[2], StringComparison.Ordinal);
        Assert.EndsWith("_Fase6SesionesYAuditoria", aplicadas[3], StringComparison.Ordinal);
        Assert.EndsWith("_Fase7IngestaZoom", aplicadas[4], StringComparison.Ordinal);
        Assert.EndsWith("_Fase8AuditoriaAsistencia", aplicadas[5], StringComparison.Ordinal);

        var enHistorial = Db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM dbo.__EFMigrationsHistory WHERE MigrationId LIKE '%[_]InicialAulaCheck'")
            .AsEnumerable().Single();
        Assert.Equal(1, enHistorial);
    }

    [Fact]
    public void NoHayMigracionesPendientes()
    {
        Assert.Empty(Db.Database.GetPendingMigrations());
    }

    [Fact]
    public void ElModeloNoTieneCambiosSinMigrar()
    {
        Assert.False(Db.Database.HasPendingModelChanges(), "El modelo de EF difiere del snapshot de migraciones.");
    }

    [Fact]
    public void ElIndiceUnicoDeEstudiantesUsuarioIdEstaFiltrado()
    {
        var filtro = Db.Database
            .SqlQueryRaw<string>(
                "SELECT i.filter_definition AS [Value] FROM sys.indexes i " +
                "WHERE i.name = 'UX_Estudiantes_UsuarioId' AND i.is_unique = 1 AND i.has_filter = 1")
            .AsEnumerable().Single();
        Assert.Contains("[UsuarioId] IS NOT NULL", filtro, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("FK_Participaciones_SesionesClase_SesionClaseId", "CASCADE")]
    [InlineData("FK_AjustesAsistencia_Asistencias_AsistenciaId", "CASCADE")]
    [InlineData("FK_EventosParticipante_ReunionesVirtuales_ReunionVirtualId", "CASCADE")]
    [InlineData("FK_Matriculas_Estudiantes_EstudianteId", "NO_ACTION")]
    [InlineData("FK_Matriculas_Asignaturas_AsignaturaId", "NO_ACTION")]
    [InlineData("FK_SesionesClase_Asignaturas_AsignaturaId", "NO_ACTION")]
    [InlineData("FK_Asistencias_SesionesClase_SesionClaseId", "NO_ACTION")]
    [InlineData("FK_ReunionesVirtuales_SesionesClase_SesionClaseId", "NO_ACTION")]
    [InlineData("FK_EventosParticipante_Estudiantes_EstudianteId", "NO_ACTION")]
    [InlineData("FK_TokensRevocados_Usuarios_UsuarioId", "NO_ACTION")]
    [InlineData("FK_AuditoriaSesiones_SesionesClase_SesionClaseId", "NO_ACTION")] // Fase 6
    [InlineData("FK_AuditoriaSesiones_Usuarios_UsuarioId", "NO_ACTION")] // Fase 6
    [InlineData("FK_VinculosParticipante_ReunionesVirtuales_ReunionVirtualId", "NO_ACTION")] // Fase 7
    [InlineData("FK_VinculosParticipante_Estudiantes_EstudianteId", "NO_ACTION")] // Fase 7
    [InlineData("FK_VinculosParticipante_Usuarios_UsuarioId", "NO_ACTION")] // Fase 7
    public void LaAccionDeBorradoDeLaFkEsLaPrevista(string fk, string accion)
    {
        var real = Db.Database
            .SqlQuery<string>($"SELECT delete_referential_action_desc AS [Value] FROM sys.foreign_keys WHERE name = {fk}")
            .AsEnumerable().Single();
        Assert.Equal(accion, real);
    }

    [Fact]
    public void SoloHayTresFksEnCascada()
    {
        var cascadas = Db.Database
            .SqlQueryRaw<string>("SELECT name AS [Value] FROM sys.foreign_keys WHERE delete_referential_action_desc = 'CASCADE'")
            .ToList();
        Assert.Equal(3, cascadas.Count);
    }
}
