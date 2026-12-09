using ApiLambda.Application.Abstracciones;

namespace ApiLambda.Tests.Unit.Meta;

/// <summary>
/// <see cref="IClienteMeta"/> en memoria: registra cada llamada en orden y puede rechazar una operación.
/// </summary>
internal sealed class ClienteMetaFalso : IClienteMeta
{
    /// <summary>Operación que se rechaza con <see cref="MotivoRechazo"/> (por ejemplo "conjunto").</summary>
    public string? Rechazar { get; init; }

    public string MotivoRechazo { get; init; } = "Meta rechazó la operación.";

    public string EstatusEfectivo { get; init; } = "PAUSED";

    public ProspectosLeidosMeta Prospectos { get; init; } = new("900", [], null);

    public List<string> Operaciones { get; } = [];

    public List<string> Tokens { get; } = [];

    public FormularioMeta? Formulario { get; private set; }

    public CampanaMeta? Campana { get; private set; }

    public ConjuntoAnunciosMeta? Conjunto { get; private set; }

    public CreativoMeta? Creativo { get; private set; }

    public AnuncioMeta? Anuncio { get; private set; }

    public string? NombreImagen { get; private set; }

    public Task<RespuestaMeta> CrearFormularioAsync(string tokenAcceso, FormularioMeta formulario, CancellationToken cancellationToken)
    {
        Formulario = formulario;
        return Responder("formulario", tokenAcceso, "100");
    }

    public Task<RespuestaMeta> CrearCampanaAsync(string tokenAcceso, CampanaMeta campana, CancellationToken cancellationToken)
    {
        Campana = campana;
        return Responder("campana", tokenAcceso, "200");
    }

    public Task<RespuestaMeta> CrearConjuntoAsync(string tokenAcceso, ConjuntoAnunciosMeta conjunto, CancellationToken cancellationToken)
    {
        Conjunto = conjunto;
        return Responder("conjunto", tokenAcceso, "300");
    }

    public Task<RespuestaMeta> SubirImagenAsync(string tokenAcceso, string cuentaPublicitariaId, string nombreArchivo, byte[] contenido, CancellationToken cancellationToken)
    {
        NombreImagen = nombreArchivo;
        return Responder("imagen", tokenAcceso, "hash-imagen");
    }

    public Task<RespuestaMeta> CrearCreativoAsync(string tokenAcceso, CreativoMeta creativo, CancellationToken cancellationToken)
    {
        Creativo = creativo;
        return Responder("creativo", tokenAcceso, "400");
    }

    public Task<RespuestaMeta> CrearAnuncioAsync(string tokenAcceso, AnuncioMeta anuncio, CancellationToken cancellationToken)
    {
        Anuncio = anuncio;
        return Responder("anuncio", tokenAcceso, "500");
    }

    public Task<RespuestaMeta> ObtenerEstatusAsync(string tokenAcceso, string objetoId, CancellationToken cancellationToken) =>
        Responder("estatus", tokenAcceso, EstatusEfectivo);

    public Task<RespuestaMeta> ActualizarEstatusAsync(string tokenAcceso, string objetoId, string estatus, CancellationToken cancellationToken) =>
        Responder("actualizar", tokenAcceso, estatus);

    public Task<ProspectosLeidosMeta> ObtenerProspectosAsync(string tokenAcceso, string anuncioId, CancellationToken cancellationToken)
    {
        Operaciones.Add("prospectos");
        Tokens.Add(tokenAcceso);
        return Task.FromResult(Rechazar == "prospectos" ? new ProspectosLeidosMeta(null, [], MotivoRechazo) : Prospectos);
    }

    private Task<RespuestaMeta> Responder(string operacion, string token, string valor)
    {
        Operaciones.Add(operacion);
        Tokens.Add(token);
        return Task.FromResult(Rechazar == operacion ? RespuestaMeta.Rechazada(MotivoRechazo) : RespuestaMeta.Correcta(valor));
    }
}
