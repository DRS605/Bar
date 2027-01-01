using System.Net;
using System.Net.Sockets;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>
/// Impresora de tickets del local: dónde está en su red y qué hace al cobrar. Solo admite direcciones de la
/// red local, para que el programa no pueda usarse para conectar con otros sitios.
/// </summary>
public sealed class ImpresoraLocal : RaizAgregadoEmpresa<Guid>
{
    /// <summary>Puerto habitual de las impresoras de tickets en red.</summary>
    public const int PuertoHabitual = 9100;

    private ImpresoraLocal(Guid id)
        : base(id, Guid.Empty)
    {
        Direccion = null!;
    }

    private ImpresoraLocal(Guid id, Guid empresaId)
        : base(id, empresaId)
    {
        Direccion = null!;
    }

    /// <summary>Dirección IPv4 en la red del local.</summary>
    public string Direccion { get; private set; }

    public int Puerto { get; private set; }

    /// <summary>Abrir el cajón al cobrar en efectivo (el cajón va enchufado a la impresora).</summary>
    public bool AbrirCajon { get; private set; }

    /// <summary>Sacar el ticket sin preguntar al cobrar en la barra.</summary>
    public bool ImprimirAlCobrar { get; private set; }

    /// <summary>Sacar la comanda en papel al enviar a cocina.</summary>
    public bool ImprimirComandas { get; private set; }

    public DateTimeOffset ActualizadaEn { get; private set; }

    public static Resultado<ImpresoraLocal> Crear(Guid empresaId, string? direccion, int puerto, bool abrirCajon, bool imprimirAlCobrar, bool imprimirComandas, IReloj reloj)
    {
        var impresora = new ImpresoraLocal(Guid.NewGuid(), empresaId);
        var resultado = impresora.Configurar(direccion, puerto, abrirCajon, imprimirAlCobrar, imprimirComandas, reloj);
        return resultado.EsCorrecto ? Resultado.Ok(impresora) : Resultado.Fallo<ImpresoraLocal>(resultado.Error);
    }

    public Resultado Configurar(string? direccion, int puerto, bool abrirCajon, bool imprimirAlCobrar, bool imprimirComandas, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var texto = (direccion ?? string.Empty).Trim();
        if (texto.Split('.').Length != 4 || !IPAddress.TryParse(texto, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork || !EsDeLaRedLocal(ip))
        {
            return Resultado.Fallo(Error.Validacion("impresora.direccion",
                "Escribe la dirección de la impresora en la red del local, por ejemplo 192.168.1.50."));
        }

        if (puerto is < 1 or > 65535)
        {
            return Resultado.Fallo(Error.Validacion("impresora.puerto", "El puerto debe estar entre 1 y 65535 (lo habitual es 9100)."));
        }

        Direccion = ip.ToString();
        Puerto = puerto;
        AbrirCajon = abrirCajon;
        ImprimirAlCobrar = imprimirAlCobrar;
        ImprimirComandas = imprimirComandas;
        ActualizadaEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static bool EsDeLaRedLocal(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return b[0] is 10 or 127 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] is >= 16 and <= 31);
    }
}
