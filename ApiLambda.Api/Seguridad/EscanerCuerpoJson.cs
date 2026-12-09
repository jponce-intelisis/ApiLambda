using System.Buffers;
using System.Text.Json;

namespace ApiLambda.Api.Seguridad;

/// <summary>
/// Resultado de recorrer las propiedades de primer nivel del cuerpo JSON.
/// </summary>
internal sealed class PropiedadesCuerpo
{
    /// <summary><c>false</c> si el cuerpo no es JSON válido o no empieza con un objeto; se deja al binding.</summary>
    public bool EsObjeto { get; set; }

    /// <summary>Posición (en bytes) de la llave de apertura del objeto raíz.</summary>
    public long InicioObjeto { get; set; }

    /// <summary>Veces que aparece <c>credentials</c> (sin distinguir mayúsculas).</summary>
    public int AparicionesCredenciales { get; set; }

    /// <summary>Valor de <c>credentials</c> si es texto; <c>null</c> si falta o es de otro tipo.</summary>
    public string? Credenciales { get; set; }

    /// <summary>Campos de credenciales que llegaron sin cifrar en el cuerpo.</summary>
    public List<string> CamposEnClaro { get; } = [];
}

/// <summary>
/// Lee las propiedades de primer nivel de un cuerpo JSON con <see cref="Utf8JsonReader"/> por bloques, sin
/// construir el documento: los cuerpos con imágenes en Base64 (LinkedIn admite 150 MB) no se cargan completos
/// en memoria. Solo se conserva el texto de <c>credentials</c>; los demás valores se saltan.
/// </summary>
internal static class EscanerCuerpoJson
{
    private const int TamanoInicial = 16 * 1024;

    private enum Fase
    {
        Inicio,
        Propiedad,
        Valor,
        Fin,
    }

    public static async Task<PropiedadesCuerpo> LeerAsync(Stream cuerpo, CredencialesCifradasMetadata metadata, CancellationToken cancellationToken)
    {
        var resultado = new PropiedadesCuerpo();
        var bufer = ArrayPool<byte>.Shared.Rent(TamanoInicial);
        var cantidad = 0;
        long desplazamiento = 0;
        var final = false;
        var bomRevisado = false;
        var estado = new JsonReaderState();
        var fase = Fase.Inicio;
        string? nombre = null;

        try
        {
            while (true)
            {
                if (!final)
                {
                    if (cantidad == bufer.Length)
                    {
                        // Un valor (por ejemplo una imagen en Base64) no cabe: se duplica el búfer.
                        var mayor = ArrayPool<byte>.Shared.Rent(bufer.Length * 2);
                        Buffer.BlockCopy(bufer, 0, mayor, 0, cantidad);
                        ArrayPool<byte>.Shared.Return(bufer);
                        bufer = mayor;
                    }

                    var leidos = await cuerpo.ReadAsync(bufer.AsMemory(cantidad), cancellationToken);
                    if (leidos == 0)
                    {
                        final = true;
                    }

                    cantidad += leidos;
                }

                if (!bomRevisado && (cantidad >= 3 || final))
                {
                    bomRevisado = true;
                    if (bufer.AsSpan(0, cantidad).StartsWith("﻿"u8))
                    {
                        Buffer.BlockCopy(bufer, 3, bufer, 0, cantidad - 3);
                        cantidad -= 3;
                        desplazamiento = 3;
                    }
                }
                else if (!bomRevisado)
                {
                    continue;
                }

                var consumidos = Procesar(bufer.AsSpan(0, cantidad), final, desplazamiento, metadata, resultado, ref estado, ref fase, ref nombre);
                if (fase == Fase.Fin)
                {
                    return resultado;
                }

                if (final)
                {
                    // Terminó el cuerpo sin cerrar el objeto raíz.
                    resultado.EsObjeto = false;
                    return resultado;
                }

                Buffer.BlockCopy(bufer, consumidos, bufer, 0, cantidad - consumidos);
                cantidad -= consumidos;
                desplazamiento += consumidos;
            }
        }
        catch (JsonException)
        {
            resultado.EsObjeto = false;
            return resultado;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bufer, clearArray: true);
        }
    }

    /// <summary>
    /// Avanza todo lo posible con los datos disponibles y devuelve los bytes consumidos. Si un valor no está
    /// completo, vuelve al final del nombre de su propiedad para leerlo entero con más datos.
    /// </summary>
    private static int Procesar(
        ReadOnlySpan<byte> datos,
        bool final,
        long desplazamiento,
        CredencialesCifradasMetadata metadata,
        PropiedadesCuerpo resultado,
        ref JsonReaderState estado,
        ref Fase fase,
        ref string? nombre)
    {
        var lector = new Utf8JsonReader(datos, final, estado);
        var consumidoAntesDelValor = 0;
        var estadoAntesDelValor = estado;

        while (true)
        {
            switch (fase)
            {
                case Fase.Inicio:
                    if (!lector.Read())
                    {
                        goto SinDatos;
                    }

                    if (lector.TokenType != JsonTokenType.StartObject)
                    {
                        resultado.EsObjeto = false;
                        fase = Fase.Fin;
                        return (int)lector.BytesConsumed;
                    }

                    resultado.EsObjeto = true;
                    resultado.InicioObjeto = desplazamiento + lector.TokenStartIndex;
                    fase = Fase.Propiedad;
                    break;

                case Fase.Propiedad:
                    if (!lector.Read())
                    {
                        goto SinDatos;
                    }

                    if (lector.TokenType == JsonTokenType.EndObject)
                    {
                        fase = Fase.Fin;
                        return (int)lector.BytesConsumed;
                    }

                    nombre = lector.GetString();
                    consumidoAntesDelValor = (int)lector.BytesConsumed;
                    estadoAntesDelValor = lector.CurrentState;
                    fase = Fase.Valor;
                    break;

                case Fase.Valor:
                    if (!lector.Read()
                        || (lector.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray && !lector.TrySkip()))
                    {
                        estado = estadoAntesDelValor;
                        return consumidoAntesDelValor;
                    }

                    RegistrarValor(nombre!, ref lector, metadata, resultado);
                    fase = Fase.Propiedad;
                    break;

                default:
                    return (int)lector.BytesConsumed;
            }
        }

    SinDatos:
        estado = lector.CurrentState;
        return (int)lector.BytesConsumed;
    }

    private static void RegistrarValor(string nombre, ref Utf8JsonReader lector, CredencialesCifradasMetadata metadata, PropiedadesCuerpo resultado)
    {
        if (string.Equals(nombre, CredencialesCifradasMetadata.Campo, StringComparison.OrdinalIgnoreCase))
        {
            resultado.AparicionesCredenciales++;
            resultado.Credenciales = lector.TokenType == JsonTokenType.String ? lector.GetString() : null;
        }
        else if (metadata.Campos.Contains(nombre))
        {
            resultado.CamposEnClaro.Add(nombre);
        }
    }
}
