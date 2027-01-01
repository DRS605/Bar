using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Api.Endpoints;

/// <summary>Impresora del local: si se puede poner aquí y, si hay, cuál es y qué hace al cobrar.</summary>
public sealed record ImpresoraDto(bool Configurable, string? Direccion, int Puerto, bool AbrirCajon, bool ImprimirAlCobrar, bool ImprimirComandas);

/// <summary>Impresora de tickets y cajón del dinero del local.</summary>
public static class EndpointsImpresora
{
    public static IEndpointRouteBuilder MapearImpresora(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var impresora = rutas.MapGroup("/impresora").WithTags("Impresora");

        impresora.MapGet("", ObtenerAsync)
            .WithSummary("Impresora del local y qué hace al cobrar.")
            .RequierePermiso(Permisos.EmpresaAjustes, Permisos.FacturaLeer, Permisos.HosteleriaGestionar);

        impresora.MapPut("", GuardarAsync)
            .WithSummary("Guarda la impresora del local (sin dirección, la quita). Solo en instalaciones propias del bar.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        impresora.MapPost("/prueba", ProbarAsync)
            .WithSummary("Imprime una hoja de prueba.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        // Abrir el cajón sin una venta es cosa de quien lleva la caja, no del camarero. Queda en la auditoría.
        impresora.MapPost("/cajon", AbrirCajonAsync)
            .WithSummary("Abre el cajón del dinero sin cobrar nada (dar cambio, guardar la recaudación).")
            .RequierePermiso(Permisos.CobroRegistrar);

        return rutas;
    }

    private static async Task<IResult> ObtenerAsync(IImpresoraTickets impresora, CancellationToken ct)
    {
        var d = await impresora.DestinoAsync(ct).ConfigureAwait(false);
        return Results.Ok(new ImpresoraDto(impresora.ConfigurableEnAjustes, d?.Direccion, d?.Puerto ?? 9100,
            d?.AbrirCajon ?? false, d?.ImprimirAlCobrar ?? false, d?.ImprimirComandas ?? false));
    }

    private static async Task<IResult> GuardarAsync(
        DatosImpresora datos, IContextoEmpresa contexto, IImpresoraTickets impresora, GuardarImpresora caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return impresora.ConfigurableEnAjustes
            ? (await caso.EjecutarAsync(empresaId, datos, ct).ConfigureAwait(false)).ASinContenido()
            : ResultadosHttp.AProblema(Error.Prohibido("impresora.en_la_nube",
                "El programa no está instalado en el local, así que no llega a su impresora. Imprime desde el navegador."));
    }

    private static async Task<IResult> ProbarAsync(
        IContextoEmpresa contexto, IConsultaEmpresas empresas, IGeneradorOrdenesImpresora ordenes, IImpresoraTickets impresora, CancellationToken ct)
    {
        var empresa = contexto.EmpresaId is { } id ? await empresas.ObtenerAsync(id, ct).ConfigureAwait(false) : null;
        return (await impresora.ImprimirAsync(ordenes.Prueba(empresa?.RazonSocial ?? "BarQuery"), ct).ConfigureAwait(false)).ASinContenido();
    }

    private static async Task<IResult> AbrirCajonAsync(IGeneradorOrdenesImpresora ordenes, IImpresoraTickets impresora, CancellationToken ct) =>
        (await impresora.ImprimirAsync(ordenes.AbrirCajon(), ct).ConfigureAwait(false)).ASinContenido();
}
