using ApiLambda.Application.Abstracciones;

namespace ApiLambda.Tests.Unit.Linkedin;

/// <summary>
/// <see cref="IClienteLinkedin"/> en memoria: registra cada llamada en orden y puede rechazar una operación.
/// </summary>
internal sealed class ClienteLinkedinFalso : IClienteLinkedin
{
    private readonly Lock _bloqueo = new();
    private int _imagenes;

    /// <summary>Operación que se rechaza con <see cref="MotivoRechazo"/> (por ejemplo "campana").</summary>
    public string? Rechazar { get; init; }

    public string MotivoRechazo { get; init; } = "LinkedIn rechazó la operación.";

    public int? EstadoHttpRechazo { get; init; }

    /// <summary>Estados sucesivos de cada imagen al consultarla; el último se repite.</summary>
    public IReadOnlyList<string> EstadosImagen { get; init; } = ["AVAILABLE"];

    /// <summary>Campaña que devuelve <see cref="ObtenerCampanaAsync"/>; la segunda lectura usa <see cref="CampanaReleida"/> si existe.</summary>
    public CampanaLeidaLinkedin Campana { get; set; } = CampanaDePrueba("DRAFT");

    public CampanaLeidaLinkedin? CampanaReleida { get; init; }

    public string EstadoGrupo { get; init; } = "ACTIVE";

    public IReadOnlyList<CreativeLeidoLinkedin> Creatives { get; init; } = [];

    /// <summary>URN de creatives cuyo cambio de estado se rechaza con HTTP 400 (creative en revisión).</summary>
    public IReadOnlySet<string> CreativesEnRevision { get; init; } = new HashSet<string>();

    public List<string> Operaciones { get; } = [];

    public CredencialesLinkedin? Credenciales { get; private set; }

    public string? VersionPedida { get; private set; }

    public FormularioLinkedin? Formulario { get; private set; }

    public GrupoCampanasLinkedin? Grupo { get; private set; }

    public CampanaLinkedin? CampanaCreada { get; private set; }

    public PostLinkedin? Post { get; private set; }

    public CreativeLinkedin? Creative { get; private set; }

    public List<(string Objeto, string Id, string Estado)> CambiosEstado { get; } = [];

    private int _lecturasCampana;

    private readonly Dictionary<string, int> _consultasImagen = [];

    public static CampanaLeidaLinkedin CampanaDePrueba(string estado, DateTime? fin = null, IReadOnlyList<string>? entrega = null) => new(
        Id: "929623786",
        Nombre: "camp_01012026_000000",
        Estado: estado,
        Tipo: "SPONSORED_UPDATES",
        TipoCosto: "CPC",
        Objetivo: "LEAD_GENERATION",
        GrupoUrn: "urn:li:sponsoredCampaignGroup:700",
        PresupuestoDiario: 250m,
        PresupuestoTotal: 7500m,
        Moneda: "MXN",
        InicioUtc: new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
        FinUtc: fin ?? new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc),
        EstadosEntrega: entrega ?? []);

    public Task<RespuestaLinkedin<SesionLinkedin>> IniciarSesionAsync(CredencialesLinkedin credenciales, string? version, CancellationToken cancellationToken)
    {
        Credenciales = credenciales;
        VersionPedida = version;
        return Responder("sesion", new SesionLinkedin("token-acceso", version ?? "202610"));
    }

    public Task<RespuestaLinkedin<string>> SubirImagenAsync(SesionLinkedin sesion, string organizationUrn, byte[] contenido, CancellationToken cancellationToken)
    {
        int numero;
        lock (_bloqueo)
        {
            numero = ++_imagenes;
        }

        return Responder("imagen", $"urn:li:image:I{numero}");
    }

    public Task<RespuestaLinkedin<string>> ObtenerEstadoImagenAsync(SesionLinkedin sesion, string imageUrn, CancellationToken cancellationToken)
    {
        string estado;
        lock (_bloqueo)
        {
            var consulta = _consultasImagen.GetValueOrDefault(imageUrn);
            _consultasImagen[imageUrn] = consulta + 1;
            estado = EstadosImagen[Math.Min(consulta, EstadosImagen.Count - 1)];
        }

        return Responder("estadoImagen", estado);
    }

    public Task<RespuestaLinkedin<string>> CrearFormularioAsync(SesionLinkedin sesion, FormularioLinkedin formulario, CancellationToken cancellationToken)
    {
        Formulario = formulario;
        return Responder("formulario", "urn:li:adForm:100");
    }

    public Task<RespuestaLinkedin<string>> CrearGrupoCampanasAsync(SesionLinkedin sesion, GrupoCampanasLinkedin grupo, CancellationToken cancellationToken)
    {
        Grupo = grupo;
        return Responder("grupo", "urn:li:sponsoredCampaignGroup:700");
    }

    public Task<RespuestaLinkedin<string>> CrearCampanaAsync(SesionLinkedin sesion, CampanaLinkedin campana, CancellationToken cancellationToken)
    {
        CampanaCreada = campana;
        return Responder("campana", "urn:li:sponsoredCampaign:929623786");
    }

    public Task<RespuestaLinkedin<string>> CrearPostAsync(SesionLinkedin sesion, PostLinkedin post, CancellationToken cancellationToken)
    {
        Post = post;
        return Responder("post", "urn:li:share:555");
    }

    public Task<RespuestaLinkedin<string>> CrearCreativeAsync(SesionLinkedin sesion, CreativeLinkedin creative, CancellationToken cancellationToken)
    {
        Creative = creative;
        return Responder("creative", "urn:li:sponsoredCreative:888");
    }

    public Task<RespuestaLinkedin<CampanaLeidaLinkedin>> ObtenerCampanaAsync(SesionLinkedin sesion, string cuentaId, string campanaId, CancellationToken cancellationToken)
    {
        _lecturasCampana++;
        return Responder("leerCampana", _lecturasCampana > 1 && CampanaReleida is not null ? CampanaReleida : Campana);
    }

    public Task<RespuestaLinkedin<string>> ObtenerEstadoGrupoAsync(SesionLinkedin sesion, string cuentaId, string grupoId, CancellationToken cancellationToken) =>
        Responder("leerGrupo", EstadoGrupo);

    public Task<RespuestaLinkedin<IReadOnlyList<CreativeLeidoLinkedin>>> ListarCreativesAsync(SesionLinkedin sesion, string cuentaId, string campaignUrn, CancellationToken cancellationToken) =>
        Responder("listarCreatives", Creatives);

    public Task<RespuestaLinkedin<string>> CambiarEstadoCampanaAsync(SesionLinkedin sesion, string cuentaId, string campanaId, string estado, CancellationToken cancellationToken)
    {
        CambiosEstado.Add(("campana", campanaId, estado));
        return Responder("estadoCampana", estado);
    }

    public Task<RespuestaLinkedin<string>> CambiarEstadoGrupoAsync(SesionLinkedin sesion, string cuentaId, string grupoId, string estado, CancellationToken cancellationToken)
    {
        CambiosEstado.Add(("grupo", grupoId, estado));
        return Responder("estadoGrupo", estado);
    }

    public Task<RespuestaLinkedin<string>> CambiarEstadoCreativeAsync(SesionLinkedin sesion, string cuentaId, string creativeUrn, string estado, CancellationToken cancellationToken)
    {
        CambiosEstado.Add(("creative", creativeUrn, estado));
        if (CreativesEnRevision.Contains(creativeUrn))
        {
            lock (_bloqueo)
            {
                Operaciones.Add("estadoCreative");
            }

            return Task.FromResult(RespuestaLinkedin.Rechazada<string>("Creative under review cannot be paused.", 400));
        }

        return Responder("estadoCreative", estado);
    }

    private Task<RespuestaLinkedin<T>> Responder<T>(string operacion, T valor)
        where T : class
    {
        lock (_bloqueo)
        {
            Operaciones.Add(operacion);
        }

        return Task.FromResult(Rechazar == operacion
            ? RespuestaLinkedin.Rechazada<T>(MotivoRechazo, EstadoHttpRechazo)
            : RespuestaLinkedin.Correcta(valor));
    }
}
