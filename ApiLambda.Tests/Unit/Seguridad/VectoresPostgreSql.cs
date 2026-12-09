using System.Text.Json;

namespace ApiLambda.Tests.Unit.Seguridad;

/// <summary>
/// Mensajes cifrados por PostgreSQL 18 con <c>fn_encrypt_credentials</c> y <c>pgp_sym_encrypt</c>
/// (<c>vectores-postgresql.json</c>, generado con <c>scripts/vectores-cifrado.sql</c> y la clave de prueba).
/// Permiten comprobar la interoperabilidad PostgreSQL → .NET sin un servidor PostgreSQL.
/// </summary>
public sealed class VectoresPostgreSql
{
    private static readonly Lazy<VectoresPostgreSql> Instancia = new(Cargar);

    private VectoresPostgreSql(JsonElement raiz)
    {
        Raiz = raiz;
    }

    public static VectoresPostgreSql Todos => Instancia.Value;

    public JsonElement Raiz { get; }

    public IEnumerable<JsonElement> Validos => Raiz.GetProperty("validos").EnumerateArray();

    public JsonElement Valido(string nombre) => Validos.Single(v => v.GetProperty("nombre").GetString() == nombre);

    public string Invalido(string nombre) => Raiz.GetProperty("invalidos").GetProperty(nombre).GetString()!;

    public static TheoryData<string> NombresValidos()
    {
        var datos = new TheoryData<string>();
        foreach (var vector in Todos.Validos)
        {
            datos.Add(vector.GetProperty("nombre").GetString()!);
        }

        return datos;
    }

    private static VectoresPostgreSql Cargar()
    {
        var ruta = Path.Combine(AppContext.BaseDirectory, "Unit", "Seguridad", "vectores-postgresql.json");
        using var documento = JsonDocument.Parse(File.ReadAllBytes(ruta));
        return new VectoresPostgreSql(documento.RootElement.Clone());
    }
}
