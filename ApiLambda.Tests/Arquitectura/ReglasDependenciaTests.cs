using System.Reflection;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Sistema;
using ApiLambda.Infrastructure.Sistema;

namespace ApiLambda.Tests.Arquitectura;

/// <summary>
/// Verifica el grafo de dependencias documentado en docs/DECISIONES_ARQUITECTONICAS.md.
/// </summary>
public sealed class ReglasDependenciaTests
{
    private static readonly Assembly Contracts = typeof(EstadoSistemaResponse).Assembly;
    private static readonly Assembly Application = typeof(IInformacionAplicacion).Assembly;
    private static readonly Assembly Infrastructure = typeof(InformacionAplicacion).Assembly;

    [Fact]
    public void Contracts_NoDependeDeOtrosProyectosNiDeAspNetCore()
    {
        var referencias = Referencias(Contracts);

        Assert.DoesNotContain(referencias, r => r.StartsWith("ApiLambda.", StringComparison.Ordinal));
        Assert.DoesNotContain(referencias, r => r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Application_SoloDependeDeContracts()
    {
        var referencias = Referencias(Application);

        Assert.Equal(
            ["ApiLambda.Contracts"],
            referencias.Where(r => r.StartsWith("ApiLambda.", StringComparison.Ordinal)).ToArray());
        Assert.DoesNotContain(referencias, r => r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        Assert.DoesNotContain(referencias, r => r.StartsWith("Npgsql", StringComparison.Ordinal));
    }

    [Fact]
    public void Infrastructure_NoDependeDeApi()
    {
        var referencias = Referencias(Infrastructure);

        Assert.DoesNotContain("ApiLambda.Api", referencias);
        Assert.DoesNotContain(referencias, r => r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    private static string[] Referencias(Assembly ensamblado) =>
        [.. ensamblado.GetReferencedAssemblies().Select(r => r.Name ?? string.Empty)];
}
