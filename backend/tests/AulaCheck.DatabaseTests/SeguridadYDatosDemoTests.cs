using AulaCheck.DatabaseTests.Infraestructura;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence.Seed;
using AulaCheck.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.DatabaseTests;

/// <summary>(h) Hash de contraseñas e (i) identificación de los datos demo. Solo lectura.</summary>
[Collection(BaseDePruebas.NombreColeccion)]
public sealed class SeguridadYDatosDemoTests(AislamientoFixture fixture) : PruebaTransaccional(fixture)
{
    private static readonly string[] ProveedoresSimulados = ["CanvasSimulator", "ZoomSimulator"];

    [Fact]
    public void NingunPasswordHashEsLaContrasenaDemoEnTextoPlano()
    {
        var hashes = Db.Usuarios.AsNoTracking().Select(u => u.PasswordHash).ToList();

        Assert.Equal(11, hashes.Count);
        Assert.All(hashes, h =>
        {
            Assert.NotEqual(DemoDataSeeder.DemoPassword, h);
            Assert.DoesNotContain(DemoDataSeeder.DemoPassword, h, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void TodosLosHashesTienenFormatoIdentityV3()
    {
        var hashes = Db.Usuarios.AsNoTracking().Select(u => u.PasswordHash).ToList();

        Assert.All(hashes, h =>
        {
            var bytes = Convert.FromBase64String(h);
            Assert.Equal(0x01, bytes[0]); // marcador de formato V3
            var prf = LeerUInt32(bytes, 1);
            var iteraciones = LeerUInt32(bytes, 5);
            var longitudSal = (int)LeerUInt32(bytes, 9);
            Assert.Equal(2u, prf); // KeyDerivationPrf.HMACSHA512
            Assert.True(iteraciones >= 100_000, $"Iteraciones insuficientes: {iteraciones}");
            Assert.True(longitudSal >= 16, $"Sal demasiado corta: {longitudSal}");
            Assert.Equal(13 + longitudSal + 32, bytes.Length); // cabecera + sal + subclave de 256 bits
        });
    }

    [Fact]
    public void CadaUsuarioTieneUnHashDistinto_SalAleatoria()
    {
        var hashes = Db.Usuarios.AsNoTracking().Select(u => u.PasswordHash).ToList();

        Assert.Equal(hashes.Count, hashes.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Verify_ConLaContrasenaDemo_DaTrueYConOtraDaFalse()
    {
        var hasher = new PasswordHasherService();
        var hash = Db.Usuarios.AsNoTracking()
            .Where(u => u.Email == "docente01@demo.aulacheck.test")
            .Select(u => u.PasswordHash)
            .Single();

        Assert.True(hasher.Verify(hash, DemoDataSeeder.DemoPassword));
        Assert.False(hasher.Verify(hash, "OtraContrasena.2026!"));
        Assert.False(hasher.Verify(hash, DemoDataSeeder.DemoPassword.ToUpperInvariant()));
        Assert.False(hasher.Verify(hash, string.Empty));
    }

    [Fact]
    public void Verify_TodosLosUsuariosDemoAceptanLaContrasenaDemo()
    {
        var hasher = new PasswordHasherService();
        var hashes = Db.Usuarios.AsNoTracking().Select(u => u.PasswordHash).ToList();

        Assert.All(hashes, h => Assert.True(hasher.Verify(h, DemoDataSeeder.DemoPassword)));
    }

    [Fact]
    public void Usuarios_SonDemoIdentificados()
    {
        var usuarios = Db.Usuarios.AsNoTracking().ToList();

        Assert.Equal(11, usuarios.Count);
        Assert.Equal(2, usuarios.Count(u => u.Rol == RolUsuario.Docente));
        Assert.Equal(8, usuarios.Count(u => u.Rol == RolUsuario.Estudiante));
        Assert.Equal(1, usuarios.Count(u => u.Rol == RolUsuario.Administrador));
        Assert.Equal("admin@demo.aulacheck.test", usuarios.Single(u => u.Rol == RolUsuario.Administrador).Email);
        Assert.DoesNotContain(usuarios, u => u.Email.EndsWith("@qa.aulacheck.test", StringComparison.Ordinal) || u.NombreCompleto.StartsWith("[QA]", StringComparison.Ordinal));
        Assert.All(usuarios, u =>
        {
            Assert.StartsWith(DemoDataSeeder.PrefijoDemo, u.NombreCompleto, StringComparison.Ordinal);
            Assert.EndsWith(DemoDataSeeder.DominioDemo, u.Email, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Estudiantes_SonDemoIdentificados()
    {
        // Fase 5: se admiten dos estados, sembrado puro o con 2026-III sincronizado desde el simulador de Canvas.
        var estado = DatosCanvasImportados.Detectar(Db);
        var estudiantes = Db.Estudiantes.AsNoTracking().ToList();
        var sembrados = estudiantes.Where(e => DatosCanvasImportados.CuentasSembradas.Contains(e.NumeroCuenta)).ToList();
        var importados = estudiantes.Except(sembrados).ToList();

        // Siembra: los 10 de siempre, 2 sin usuario.
        Assert.Equal(10, sembrados.Count);
        Assert.Equal(2, sembrados.Count(e => e.UsuarioId == null));

        // Importados por la sincronización: ninguno o los 5 de 2026-III, sin usuario y vinculados a CanvasSimulator
        // (Detectar ya verificó el vínculo de cada uno).
        Assert.Equal(estado == EstadoDatosDemo.Sembrado ? 0 : 5, importados.Count);
        Assert.All(importados, e => Assert.Null(e.UsuarioId));
        Assert.Equal(sembrados.Count + importados.Count, estudiantes.Count);
        Assert.All(estudiantes, e =>
        {
            Assert.StartsWith(DemoDataSeeder.PrefijoDemo, e.NombreCompleto, StringComparison.Ordinal);
            Assert.EndsWith(DemoDataSeeder.DominioDemo, e.EmailInstitucional, StringComparison.Ordinal);
            Assert.StartsWith("DEMO-", e.NumeroCuenta, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void DocentesYAsignaturas_SonDemoIdentificados()
    {
        Assert.All(Db.Docentes.AsNoTracking().ToList(), d => Assert.StartsWith("DEMO-D", d.CodigoEmpleado, StringComparison.Ordinal));
        Assert.All(Db.Asignaturas.AsNoTracking().ToList(), a =>
        {
            Assert.StartsWith("DEMO-", a.Codigo, StringComparison.Ordinal);
            Assert.StartsWith(DemoDataSeeder.PrefijoDemo, a.Nombre, StringComparison.Ordinal);
            Assert.Equal("DEMO", a.Seccion);
            Assert.Equal("2026-III", a.Periodo);
        });
    }

    [Fact]
    public void EventosDeParticipanteNoIdentificado_TienenEstudianteIdNull()
    {
        var sinEstudiante = Db.EventosParticipante.AsNoTracking().Where(e => e.EstudianteId == null).ToList();

        Assert.Equal(2, sinEstudiante.Count);
        Assert.All(sinEstudiante, e =>
        {
            Assert.Equal("SIM-P-9001", e.IdParticipanteExterno);
            Assert.Null(e.Email);
            Assert.Null(e.ProcesadoEnUtc);
        });
        Assert.Equal(24, Db.EventosParticipante.Count(e => e.EstudianteId != null && e.ProcesadoEnUtc != null));
    }

    [Fact]
    public void EventosDemo_ClaveIdempotenciaDeterminista()
    {
        var eventos = Db.EventosParticipante.AsNoTracking().ToList();

        Assert.All(eventos, e => Assert.Equal(
            $"ZoomSimulator:SIM-ZOOM-DEMO-PM1-S01:{e.IdParticipanteExterno}:{e.TipoEvento}:{e.OcurridoEnUtc:yyyyMMdd'T'HHmmss'Z'}",
            e.ClaveIdempotencia));
    }

    [Fact]
    public void Proveedores_SoloSonSimuladores()
    {
        var proveedores = Db.VinculosExternos.AsNoTracking().Select(v => v.Proveedor)
            .Concat(Db.ReunionesVirtuales.AsNoTracking().Select(r => r.Proveedor))
            .Concat(Db.Sincronizaciones.AsNoTracking().Select(s => s.Proveedor))
            .Distinct()
            .ToList();

        Assert.NotEmpty(proveedores);
        Assert.All(proveedores, p => Assert.Contains(p, ProveedoresSimulados));
        Assert.All(Db.VinculosExternos.AsNoTracking().ToList(), v => Assert.StartsWith("SIM-", v.IdExterno, StringComparison.Ordinal));
        Assert.All(Db.ReunionesVirtuales.AsNoTracking().ToList(), r => Assert.StartsWith("SIM-", r.IdReunionExterna, StringComparison.Ordinal));
    }

    private static uint LeerUInt32(byte[] buffer, int offset)
        => ((uint)buffer[offset] << 24) | ((uint)buffer[offset + 1] << 16) | ((uint)buffer[offset + 2] << 8) | buffer[offset + 3];
}
