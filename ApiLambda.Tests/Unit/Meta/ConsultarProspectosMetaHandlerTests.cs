using ApiLambda.Application.Abstracciones;
using ApiLambda.Application.Meta;
using ApiLambda.Application.Meta.ConsultarProspectosMeta;
using ApiLambda.Contracts.Meta;

namespace ApiLambda.Tests.Unit.Meta;

public sealed class ConsultarProspectosMetaHandlerTests
{
    [Fact]
    public async Task HandleAsync_ConProspectos_DevuelveUnElementoPorCampoYValorComoElClr()
    {
        var cliente = new ClienteMetaFalso
        {
            Prospectos = new ProspectosLeidosMeta("900",
            [
                new LeadMeta("L1", "120236", "2025-12-23T10:15:00+0000", "ig",
                [
                    Campo("full_name", "Ana López"),
                    Campo("phone_number", "+525511112222"),
                    Campo("intereses", "Autos", "Motos"),
                    Campo("comentarios"),
                ]),
                new LeadMeta("L2", null, null, null, []),
            ], null),
        };

        var resultado = await new ConsultarProspectosMetaHandler(cliente)
            .HandleAsync(new ConsultarProspectosMetaRequest("token-meta", "120236"), CancellationToken.None);

        var respuesta = Assert.IsType<OperacionMetaCorrecta<ProspectosMetaResponse>>(resultado).Respuesta;
        Assert.Equal("900", respuesta.FormularioId);
        Assert.Equal(2, respuesta.TotalProspectos);
        Assert.Equal(
        [
            new CampoProspectoMeta("120236", "L1", "2025-12-23T10:15:00+0000", "full_name", "Ana López", "Instagram"),
            new CampoProspectoMeta("120236", "L1", "2025-12-23T10:15:00+0000", "phone", "+525511112222", "Instagram"),
            new CampoProspectoMeta("120236", "L1", "2025-12-23T10:15:00+0000", "intereses", "Autos", "Instagram"),
            new CampoProspectoMeta("120236", "L1", "2025-12-23T10:15:00+0000", "intereses", "Motos", "Instagram"),
            new CampoProspectoMeta("120236", "L1", "2025-12-23T10:15:00+0000", "comentarios", "", "Instagram"),
        ],
        respuesta.Campos);
    }

    [Fact]
    public async Task HandleAsync_SinProspectos_DevuelveListaVacia()
    {
        var resultado = await new ConsultarProspectosMetaHandler(new ClienteMetaFalso())
            .HandleAsync(new ConsultarProspectosMetaRequest("token-meta", "120236"), CancellationToken.None);

        var respuesta = Assert.IsType<OperacionMetaCorrecta<ProspectosMetaResponse>>(resultado).Respuesta;
        Assert.Equal(0, respuesta.TotalProspectos);
        Assert.Empty(respuesta.Campos);
    }

    [Fact]
    public async Task HandleAsync_MetaRechaza_InformaElMotivoEnLugarDeUnaFilaVacia()
    {
        var cliente = new ClienteMetaFalso { Rechazar = "prospectos", MotivoRechazo = "El anuncio 120236 no usa un formulario instantáneo; no tiene prospectos." };

        var resultado = await new ConsultarProspectosMetaHandler(cliente)
            .HandleAsync(new ConsultarProspectosMetaRequest("token-meta", "120236"), CancellationToken.None);

        Assert.Equal(cliente.MotivoRechazo, Assert.IsType<OperacionMetaRechazada<ProspectosMetaResponse>>(resultado).Motivo);
    }

    [Fact]
    public async Task HandleAsync_AnuncioNoNumerico_NoContactaAMeta()
    {
        var cliente = new ClienteMetaFalso();

        var resultado = await new ConsultarProspectosMetaHandler(cliente)
            .HandleAsync(new ConsultarProspectosMetaRequest("token-meta", "anuncio"), CancellationToken.None);

        Assert.Equal(["anuncioId"], Assert.IsType<SolicitudMetaInvalida<ProspectosMetaResponse>>(resultado).Errores.Keys);
        Assert.Empty(cliente.Operaciones);
    }

    private static KeyValuePair<string, IReadOnlyList<string>> Campo(string nombre, params string[] valores) => new(nombre, valores);
}
