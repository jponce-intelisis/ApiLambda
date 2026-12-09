using ApiLambda.Infrastructure.Sistema;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace ApiLambda.Tests.Unit.Sistema;

public sealed class InformacionAplicacionTests
{
    [Fact]
    public void Constructor_LeeNombreYVersionDelEnsambladoYEntornoDelHost()
    {
        var informacion = new InformacionAplicacion(new EntornoFalso { EnvironmentName = "Staging" });

        Assert.Equal("ApiLambda", informacion.Nombre);
        Assert.Equal("1.1.1", informacion.Version);
        Assert.Equal("Staging", informacion.Entorno);
    }

    private sealed class EntornoFalso : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;

        public string ApplicationName { get; set; } = "ApiLambda.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
