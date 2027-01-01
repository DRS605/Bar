using System.Net.Sockets;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AlxorCore.Documentos.Infraestructura.Impresion;

/// <summary>
/// Impresora de tickets por <b>red</b> (RAW/JetDirect, normalmente puerto 9100): abre un socket TCP con la
/// impresora y le envía los bytes ESC/POS. Usa la que el local haya puesto en Ajustes, si esta instalación lo
/// permite, y si no la de la sección «Impresora» (ver <see cref="OpcionesImpresora"/>).
/// </summary>
internal sealed class ImpresoraTicketsRed : IImpresoraTickets
{
    private readonly OpcionesImpresora _opciones;
    private readonly IRepositorioImpresoras _impresoras;
    private readonly IContextoEmpresa _contexto;
    private readonly ILogger<ImpresoraTicketsRed> _log;

    public ImpresoraTicketsRed(
        IOptions<OpcionesImpresora> opciones, IRepositorioImpresoras impresoras, IContextoEmpresa contexto, ILogger<ImpresoraTicketsRed> log)
    {
        _opciones = opciones.Value;
        _impresoras = impresoras;
        _contexto = contexto;
        _log = log;
    }

    public bool ConfigurableEnAjustes => _opciones.ConfigurableEnAjustes;

    public async Task<DestinoImpresora?> DestinoAsync(CancellationToken ct = default)
    {
        if (_opciones.ConfigurableEnAjustes && _contexto.EmpresaId is { } empresaId
            && await _impresoras.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is { } propia)
        {
            return new DestinoImpresora(propia.Direccion, propia.Puerto, propia.AbrirCajon, propia.ImprimirAlCobrar, propia.ImprimirComandas);
        }

        return _opciones.Configurada
            ? new DestinoImpresora(_opciones.Host!, _opciones.Puerto, _opciones.AbrirCajon, _opciones.ImprimirAlCobrar, _opciones.ImprimirComandas)
            : null;
    }

    public async Task<Resultado> ImprimirAsync(byte[] datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        if (await DestinoAsync(ct).ConfigureAwait(false) is not { } destino)
        {
            return Resultado.Fallo(Error.Validacion("impresora.no_configurada",
                "No hay ninguna impresora de tickets configurada. Ponla en Ajustes o imprime desde el navegador."));
        }

        using var tiempo = new CancellationTokenSource(TimeSpan.FromMilliseconds(_opciones.TiempoEsperaMs));
        using var combinado = CancellationTokenSource.CreateLinkedTokenSource(ct, tiempo.Token);
        try
        {
            using var cliente = new TcpClient();
            await cliente.ConnectAsync(destino.Direccion, destino.Puerto, combinado.Token).ConfigureAwait(false);
            await using var flujo = cliente.GetStream();
            await flujo.WriteAsync(datos, combinado.Token).ConfigureAwait(false);
            await flujo.FlushAsync(combinado.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is SocketException or IOException or OperationCanceledException)
        {
            _log.LogWarning(ex, "La impresora {Direccion}:{Puerto} no responde.", destino.Direccion, destino.Puerto);
            return Resultado.Fallo(Error.Conflicto("impresora.error",
                $"La impresora ({destino.Direccion}) no responde. Mira que esté encendida, con papel y conectada a la red."));
        }

        _log.LogInformation("Enviados {Bytes} bytes a la impresora {Direccion}:{Puerto}.", datos.Length, destino.Direccion, destino.Puerto);
        return Resultado.Ok();
    }
}
