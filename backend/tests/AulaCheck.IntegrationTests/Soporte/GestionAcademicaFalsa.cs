using AulaCheck.Domain.Enums;
using AulaCheck.Pruebas.Compartido;

namespace AulaCheck.IntegrationTests.Soporte;

/// <summary>
/// Datos iniciales de la gestión académica EN MEMORIA de <see cref="FakeApiFactory"/> (Fase 4, parte B). Coinciden con
/// <see cref="DatosFalsos"/>: el usuario Docente (Id 2) tiene el perfil 501.
/// </summary>
public static class GestionAcademicaFalsa
{
    /// <summary>Perfil del docente falso (usuario <see cref="DatosFalsos.DocenteId"/>).</summary>
    public const int DocentePropioId = 501;

    /// <summary>Otro docente, sin usuario en <see cref="DatosFalsos"/>.</summary>
    public const int DocenteAjenoId = 502;

    /// <summary>Asignatura del docente 501 con una matrícula activa (QA-0001).</summary>
    public const int AsignaturaPropiaId = 1001;

    /// <summary>Asignatura del docente 502.</summary>
    public const int AsignaturaAjenaId = 1002;

    /// <summary>Asignatura del docente 501 sin matrículas, pero con sesiones de clase.</summary>
    public const int AsignaturaConSesionesId = 1003;

    /// <summary>Estudiante activo matriculado en <see cref="AsignaturaPropiaId"/>.</summary>
    public const int EstudianteMatriculadoId = 5001;

    /// <summary>Estudiante activo sin matrículas.</summary>
    public const int EstudianteLibreId = 5002;

    public static AcademicoEnMemoria Sembrar(AcademicoEnMemoria a)
    {
        a.AgregarDocente(DocentePropioId, DatosFalsos.DocenteId, "QA-D01", "[QA] Usuario 2", "docente@qa.aulacheck.test", "Informática");
        a.AgregarDocente(DocenteAjenoId, 90, "QA-D02", "[QA] Docente ajeno", "ajeno@qa.aulacheck.test");
        var propia = a.AgregarAsignatura("QA-PM1", "[QA] Programación Móvil", "QA", "2026-III", DocentePropioId);
        var ajena = a.AgregarAsignatura("QA-RED", "[QA] Redes", "QA", "2026-III", DocenteAjenoId);
        var conSesiones = a.AgregarAsignatura("QA-SES", "[QA] Con sesiones", "QA", "2026-III", DocentePropioId);
        var e1 = a.AgregarEstudiante("QA-0001", "[QA] Estudiante uno", "uno@qa.aulacheck.test");
        var e2 = a.AgregarEstudiante("QA-0002", "[QA] Estudiante dos", "dos@qa.aulacheck.test");
        a.AgregarMatricula(propia.Id, e1.Id, EstadoMatricula.Activa);
        a.AsignaturasConSesiones.Add(conSesiones.Id);

        if (propia.Id != AsignaturaPropiaId || ajena.Id != AsignaturaAjenaId || conSesiones.Id != AsignaturaConSesionesId
            || e1.Id != EstudianteMatriculadoId || e2.Id != EstudianteLibreId)
        {
            throw new InvalidOperationException("Los Ids de la siembra en memoria no son los esperados.");
        }

        return a;
    }
}
