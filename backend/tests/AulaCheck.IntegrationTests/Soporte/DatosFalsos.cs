using System.Reflection;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Common;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Security;

namespace AulaCheck.IntegrationTests.Soporte;

/// <summary>
/// Repositorio y consultas EN MEMORIA (sin base de datos) para las pruebas de la API. Usa el hash real
/// (PasswordHasherService) para que los logs se puedan revisar contra un PasswordHash auténtico.
/// </summary>
public sealed class DatosFalsos : IUsuarioRepository, IPerfilesAcademicos, IConsultasUsuarios, IConsultasAcademicas
{
    /// <summary>Contraseña de todos los usuarios falsos (no es la contraseña demo).</summary>
    public const string Password = "Qa.Fake-Clave-2026!";

    public const int AdminId = 1;
    public const int DocenteId = 2;
    public const int EstudianteId = 3;
    public const int InactivoId = 4;
    public const int DocenteSinFichaId = 5;
    public const int EstudianteSinFichaId = 6;

    private static readonly PropertyInfo IdProperty = typeof(Entity<int>).GetProperty(nameof(Entity.Id))!;
    private static readonly Lazy<string> HashLazy = new(() => new PasswordHasherService().Hash(Password));

    private readonly Lock _lock = new();
    private readonly List<Usuario> _usuarios = [];
    private readonly Dictionary<int, PerfilDocente> _docentes = [];
    private readonly Dictionary<int, PerfilEstudiante> _estudiantes = [];
    private int _siguienteId = 100;

    public DatosFalsos()
    {
        Agregar(AdminId, "admin@qa.aulacheck.test", RolUsuario.Administrador);
        Agregar(DocenteId, "docente@qa.aulacheck.test", RolUsuario.Docente);
        Agregar(EstudianteId, "estudiante@qa.aulacheck.test", RolUsuario.Estudiante);
        Agregar(InactivoId, "inactivo@qa.aulacheck.test", RolUsuario.Estudiante, activo: false);
        Agregar(DocenteSinFichaId, "docente-sin-ficha@qa.aulacheck.test", RolUsuario.Docente);
        Agregar(EstudianteSinFichaId, "estudiante-sin-ficha@qa.aulacheck.test", RolUsuario.Estudiante);
        _docentes[DocenteId] = new PerfilDocente(501, "QA-D01", null);
        _estudiantes[EstudianteId] = new PerfilEstudiante(701, "QA-0001", "estudiante@qa.aulacheck.test");
    }

    /// <summary>PasswordHash (real, PBKDF2) de todos los usuarios falsos.</summary>
    public static string PasswordHash => HashLazy.Value;

    public static readonly AsignaturaDocente AsignaturaFalsa = new(11, "QA-PM1", "[QA] Programación Móvil", "QA", "2026-III", 3);
    public static readonly MatriculaEstudiante MatriculaFalsa = new(11, "QA-PM1", "[QA] Programación Móvil", "QA", "2026-III", "Activa");

    /// <summary>Agrega un usuario nuevo con un Id libre (para pruebas que lo modifican, como el bloqueo).</summary>
    public Usuario AgregarNuevo(RolUsuario rol, bool activo = true)
    {
        lock (_lock)
        {
            var id = ++_siguienteId;
            return Agregar(id, $"qa-{Guid.NewGuid():N}@qa.aulacheck.test", rol, activo);
        }
    }

    public Usuario Buscar(int id)
    {
        lock (_lock)
        {
            return _usuarios.Single(u => u.Id == id);
        }
    }

    private Usuario Agregar(int id, string email, RolUsuario rol, bool activo = true)
    {
        var usuario = new Usuario(email, PasswordHash, $"[QA] Usuario {id}", rol, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        IdProperty.SetValue(usuario, id);
        if (!activo)
        {
            usuario.Desactivar();
        }

        lock (_lock)
        {
            _usuarios.Add(usuario);
        }

        return usuario;
    }

    public Task<Usuario?> ObtenerPorEmailAsync(string emailNormalizado, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            return Task.FromResult(_usuarios.SingleOrDefault(u => u.Email == emailNormalizado));
        }
    }

    public Task<Usuario?> ObtenerPorIdAsync(int id, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            return Task.FromResult(_usuarios.SingleOrDefault(u => u.Id == id));
        }
    }

    public Task GuardarCambiosAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<PerfilDocente?> ObtenerDocentePorUsuarioIdAsync(int usuarioId, CancellationToken cancellationToken = default)
        => Task.FromResult(_docentes.GetValueOrDefault(usuarioId));

    public Task<PerfilEstudiante?> ObtenerEstudiantePorUsuarioIdAsync(int usuarioId, CancellationToken cancellationToken = default)
        => Task.FromResult(_estudiantes.GetValueOrDefault(usuarioId));

    public Task<IReadOnlyList<UsuarioResumen>> ListarAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            IReadOnlyList<UsuarioResumen> lista = _usuarios
                .OrderBy(u => u.Id)
                .Select(u => new UsuarioResumen(u.Id, u.Email, u.NombreCompleto, u.Rol.ToString(), u.Activo, u.UltimoAccesoUtc))
                .ToList();
            return Task.FromResult(lista);
        }
    }

    public Task<IReadOnlyList<AsignaturaDocente>> ListarAsignaturasDelDocenteAsync(int usuarioId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<AsignaturaDocente> lista = _docentes.ContainsKey(usuarioId) ? [AsignaturaFalsa] : [];
        return Task.FromResult(lista);
    }

    public Task<IReadOnlyList<MatriculaEstudiante>> ListarMatriculasDelEstudianteAsync(int usuarioId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<MatriculaEstudiante> lista = _estudiantes.ContainsKey(usuarioId) ? [MatriculaFalsa] : [];
        return Task.FromResult(lista);
    }
}
