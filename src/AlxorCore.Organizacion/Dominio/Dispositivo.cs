using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>
/// Móvil o tableta del equipo <b>emparejado</b> con el local. Entra sin correo ni contraseña: se escanea un
/// código de un solo uso y, a cambio, el aparato recibe una clave propia que solo él conoce. Siempre trabaja
/// con el rol Camarero, y el propietario puede retirarlo cuando quiera.
/// </summary>
public sealed class Dispositivo : RaizAgregado<Guid>
{
    public const int LongitudMaximaNombre = 60;

    /// <summary>Tiempo que vale el código que se enseña en pantalla.</summary>
    public static readonly TimeSpan ValidezCodigo = TimeSpan.FromMinutes(10);

    private Dispositivo(Guid id)
        : base(id)
    {
    }

    private Dispositivo(Guid id, Guid empresaId, string codigoHash, DateTimeOffset ahora)
        : base(id)
    {
        EmpresaId = empresaId;
        CodigoHash = codigoHash;
        CodigoExpira = ahora + ValidezCodigo;
        Estado = EstadoDispositivo.Pendiente;
        CreadoEn = ahora;
    }

    public Guid EmpresaId { get; private set; }

    /// <summary>Nombre de quien lo lleva; es el que queda en las comandas.</summary>
    public string? Nombre { get; private set; }

    public EstadoDispositivo Estado { get; private set; }

    /// <summary>Hash del código de emparejado. Se vacía al usarlo.</summary>
    public string? CodigoHash { get; private set; }

    public DateTimeOffset CodigoExpira { get; private set; }

    /// <summary>Hash de la clave del aparato.</summary>
    public string? ClaveHash { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset? EmparejadoEn { get; private set; }

    /// <summary>Última vez que el aparato abrió o renovó su sesión.</summary>
    public DateTimeOffset? UltimoUsoEn { get; private set; }

    public bool EstaActivo => Estado == EstadoDispositivo.Activo;

    /// <summary>Prepara un emparejado. Devuelve el código en claro, que no se vuelve a poder consultar.</summary>
    public static (Dispositivo Dispositivo, string Codigo) Preparar(Guid empresaId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var codigo = TokenSeguro.Nuevo();
        return (new Dispositivo(Guid.NewGuid(), empresaId, TokenSeguro.Hash(codigo), reloj.AhoraUtc), codigo);
    }

    /// <summary>Empareja el aparato que presenta el código. Devuelve su clave en claro; el código queda gastado.</summary>
    public Resultado<string> Emparejar(string codigo, string? nombre, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (Estado != EstadoDispositivo.Pendiente || CodigoHash is null || CodigoHash != TokenSeguro.Hash(codigo))
        {
            return Resultado.Fallo<string>(CodigoNoValido());
        }

        if (reloj.AhoraUtc > CodigoExpira)
        {
            return Resultado.Fallo<string>(Error.Validacion("dispositivo.codigo_caducado", "El código ha caducado. Pide que saquen uno nuevo."));
        }

        var limpio = (nombre ?? string.Empty).Trim();
        if (limpio.Length is 0 or > LongitudMaximaNombre)
        {
            return Resultado.Fallo<string>(Error.Validacion("dispositivo.nombre", $"Escribe tu nombre (máximo {LongitudMaximaNombre} letras)."));
        }

        var clave = TokenSeguro.Nuevo();
        Nombre = limpio;
        ClaveHash = TokenSeguro.Hash(clave);
        CodigoHash = null;
        Estado = EstadoDispositivo.Activo;
        EmparejadoEn = reloj.AhoraUtc;
        UltimoUsoEn = reloj.AhoraUtc;
        return Resultado.Ok(clave);
    }

    /// <summary>Anota que el aparato ha abierto o renovado su sesión.</summary>
    public void RegistrarUso(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        UltimoUsoEn = reloj.AhoraUtc;
    }

    /// <summary>Retira el aparato. Idempotente.</summary>
    public void Revocar()
    {
        Estado = EstadoDispositivo.Revocado;
        CodigoHash = null;
        ClaveHash = null;
    }

    /// <summary>Mismo mensaje si el código no existe o ya se usó: no se dan pistas.</summary>
    public static Error CodigoNoValido() =>
        Error.Validacion("dispositivo.codigo_no_valido", "Este código no vale o ya se ha usado. Pide que saquen uno nuevo.");
}
