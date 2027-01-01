using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Dirección con la que otros aparatos llegan a la aplicación. Si se abre como «localhost» (instalación en el
/// ordenador del bar), un QR con esa dirección no funcionaría en ningún móvil: se usa la IP de la red local.
/// </summary>
public static class DireccionLocal
{
    public static string Base(HttpRequest peticion)
    {
        ArgumentNullException.ThrowIfNull(peticion);

        var anfitrion = peticion.Host;
        if (EsEsteEquipo(anfitrion.Host) && IpDeLaRed() is { } ip)
        {
            anfitrion = anfitrion.Port is { } puerto ? new HostString(ip, puerto) : new HostString(ip);
        }

        return $"{peticion.Scheme}://{anfitrion}";
    }

    private static bool EsEsteEquipo(string anfitrion) =>
        string.Equals(anfitrion, "localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(anfitrion.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip));

    private static string? IpDeLaRed() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(i => i.OperationalStatus == OperationalStatus.Up && i.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Select(i => i.GetIPProperties())
            .Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
            .SelectMany(p => p.UnicastAddresses)
            .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString();
}
