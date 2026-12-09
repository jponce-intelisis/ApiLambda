namespace ApiLambda.Application.Abstracciones;

/// <summary>
/// Metadatos del proceso en ejecución. La implementación vive en Infrastructure
/// para que Application no dependa del host ni de la reflexión de ensamblados.
/// </summary>
public interface IInformacionAplicacion
{
    string Nombre { get; }

    string Version { get; }

    string Entorno { get; }
}
