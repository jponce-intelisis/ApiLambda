using System.Collections.Frozen;

namespace ApiLambda.Api.Seguridad;

/// <summary>
/// Marca un Endpoint cuyas credenciales llegan cifradas en el campo <c>credentials</c> (ADR-022) e indica
/// qué campos del cuerpo JSON contiene ese objeto una vez descifrado.
/// </summary>
public sealed class CredencialesCifradasMetadata
{
    /// <summary>Nombre del campo del cuerpo JSON con el Base64 del mensaje OpenPGP.</summary>
    public const string Campo = "credentials";

    public CredencialesCifradasMetadata(IEnumerable<string> campos)
    {
        ArgumentNullException.ThrowIfNull(campos);

        // El binding de Minimal APIs no distingue mayúsculas y minúsculas en los nombres de propiedad.
        Campos = campos.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        if (Campos.Count == 0 || Campos.Contains(Campo))
        {
            throw new ArgumentException("Indique al menos un campo de credenciales distinto de 'credentials'.", nameof(campos));
        }
    }

    /// <summary>Campos del cuerpo que solo pueden llegar dentro de <c>credentials</c>.</summary>
    public FrozenSet<string> Campos { get; }
}

public static class CredencialesCifradasEndpointExtensions
{
    /// <summary>
    /// Exige que los campos indicados lleguen cifrados en <c>credentials</c>. El Middleware
    /// <see cref="CredencialesCifradasMiddleware"/> los descifra y los devuelve al cuerpo antes del binding,
    /// así que el Handler y el contrato no cambian.
    /// </summary>
    public static RouteHandlerBuilder RequiereCredencialesCifradas(this RouteHandlerBuilder builder, params string[] campos)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder
            .WithMetadata(new CredencialesCifradasMetadata(campos))
            .ProducesValidationProblem();
    }
}
