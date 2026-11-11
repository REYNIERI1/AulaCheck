namespace AulaCheck.Domain.Enums;

/// <summary>Rol de un usuario dentro de AulaCheck.</summary>
public enum RolUsuario
{
    /// <summary>Docente: imparte cursos y gestiona las sesiones y la asistencia.</summary>
    Docente = 1,

    /// <summary>Estudiante: está inscrito en cursos y consulta su asistencia.</summary>
    Estudiante = 2,

    /// <summary>Administrador: gestiona usuarios y la configuración del sistema.</summary>
    Administrador = 3,
}
