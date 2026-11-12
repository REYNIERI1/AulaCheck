namespace AulaCheck.Api.Contracts;

/// <summary>Elemento de <c>GET /api/usuarios</c>. Nunca incluye el hash de la contraseña.</summary>
public sealed record UsuarioResponse(
    int Id,
    string Email,
    string NombreCompleto,
    string Rol,
    bool Activo,
    DateTime? UltimoAccesoUtc)
{
    /// <summary>Representación segura para logs: correo y nombre enmascarados (criterio D-B1).</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Id = ").Append(DatosEnmascarados.Numero(Id))
            .Append(", Email = ").Append(DatosEnmascarados.Email(Email))
            .Append(", NombreCompleto = ").Append(DatosEnmascarados.Texto(NombreCompleto))
            .Append(", Rol = ").Append(Rol)
            .Append(", Activo = ").Append(Activo ? "True" : "False")
            .Append(", UltimoAccesoUtc = ").Append(DatosEnmascarados.Fecha(UltimoAccesoUtc));
        return true;
    }
}

/// <summary>Elemento de <c>GET /api/docentes/me/asignaturas</c>. <c>EstudiantesMatriculados</c> cuenta solo matrículas activas.</summary>
public sealed record AsignaturaDocenteResponse(
    int Id,
    string Codigo,
    string Nombre,
    string Seccion,
    string Periodo,
    int EstudiantesMatriculados);

/// <summary>Elemento de <c>GET /api/estudiantes/me/matriculas</c>. <c>Estado</c>: <c>Activa</c> o <c>Retirada</c>.</summary>
public sealed record MatriculaEstudianteResponse(
    int AsignaturaId,
    string Codigo,
    string Nombre,
    string Seccion,
    string Periodo,
    string Estado);
