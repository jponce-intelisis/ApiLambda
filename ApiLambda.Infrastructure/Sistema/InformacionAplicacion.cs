using System.Reflection;
using ApiLambda.Application.Abstracciones;
using Microsoft.Extensions.Hosting;

namespace ApiLambda.Infrastructure.Sistema;

/// <summary>
/// Obtiene nombre y versión de los atributos del ensamblado (definidos una sola vez en
/// <c>Directory.Build.props</c>) y el entorno desde <see cref="IHostEnvironment"/>.
/// </summary>
public sealed class InformacionAplicacion : IInformacionAplicacion
{
    public InformacionAplicacion(IHostEnvironment entorno)
    {
        ArgumentNullException.ThrowIfNull(entorno);

        var ensamblado = typeof(InformacionAplicacion).Assembly;

        Nombre = ensamblado.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? "ApiLambda";
        Version = QuitarMetadatosDeCompilacion(
            ensamblado.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? ensamblado.GetName().Version?.ToString(3)
            ?? "0.0.0");
        Entorno = entorno.EnvironmentName;
    }

    public string Nombre { get; }

    public string Version { get; }

    public string Entorno { get; }

    // El SDK añade "+<commit>" a InformationalVersion; la API expone solo la versión semántica.
    private static string QuitarMetadatosDeCompilacion(string version)
    {
        var indice = version.IndexOf('+', StringComparison.Ordinal);
        return indice < 0 ? version : version[..indice];
    }
}
