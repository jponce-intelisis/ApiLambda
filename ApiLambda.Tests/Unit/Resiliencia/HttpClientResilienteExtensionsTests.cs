using System.Net;
using ApiLambda.Infrastructure.Resiliencia;
using Microsoft.Extensions.DependencyInjection;

namespace ApiLambda.Tests.Unit.Resiliencia;

public sealed class HttpClientResilienteExtensionsTests
{
    [Fact]
    public async Task Get_ConFallosTransitorios_ReintentaHastaObtenerExito()
    {
        var servidor = new ServidorSimulado(HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        var cliente = CrearCliente(servidor);

        using var respuesta = await cliente.Http.GetAsync(new Uri("http://externo.test/recurso"));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(3, servidor.Llamadas);
    }

    [Fact]
    public async Task Post_ConFalloTransitorio_NoReintentaParaEvitarEfectosDuplicados()
    {
        var servidor = new ServidorSimulado(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        var cliente = CrearCliente(servidor);

        using var contenido = new StringContent("{}");
        using var respuesta = await cliente.Http.PostAsync(new Uri("http://externo.test/recurso"), contenido);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, respuesta.StatusCode);
        Assert.Equal(1, servidor.Llamadas);
    }

    private static ClientePrueba CrearCliente(ServidorSimulado servidor)
    {
        var services = new ServiceCollection();
        services.AddResilientHttpClient<ClientePrueba, ClientePrueba>(opciones => opciones.Retry.Delay = TimeSpan.Zero)
            .ConfigurePrimaryHttpMessageHandler(() => servidor);

        return services.BuildServiceProvider().GetRequiredService<ClientePrueba>();
    }

    private sealed class ClientePrueba(HttpClient http)
    {
        public HttpClient Http { get; } = http;
    }

    private sealed class ServidorSimulado(params HttpStatusCode[] respuestas) : HttpMessageHandler
    {
        private int _llamadas;

        public int Llamadas => _llamadas;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var indice = Interlocked.Increment(ref _llamadas) - 1;
            var codigo = respuestas[Math.Min(indice, respuestas.Length - 1)];
            return Task.FromResult(new HttpResponseMessage(codigo));
        }
    }
}
