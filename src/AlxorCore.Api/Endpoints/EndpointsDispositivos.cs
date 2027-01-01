using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using QRCoder;

namespace AlxorCore.Api.Endpoints;

/// <summary>Cuerpo para emparejar un móvil: el código del QR y el nombre de quien lo lleva.</summary>
public sealed record EmparejarPeticion(string Codigo, string Nombre);

/// <summary>Cuerpo para abrir o renovar la sesión de un móvil emparejado.</summary>
public sealed record SesionDispositivoPeticion(string Clave);

/// <summary>Código listo para enseñar: enlace, QR (SVG) y caducidad.</summary>
public sealed record CodigoEmparejadoDto(Guid Id, string Url, string Qr, DateTimeOffset ExpiraEn);

/// <summary>
/// <b>Móviles del equipo</b>: el propietario saca un QR de un solo uso, el camarero lo escanea, pone su nombre
/// y queda dentro con el rol Camarero, sin correo ni contraseña. Incluido en el plan Pro.
/// </summary>
public static class EndpointsDispositivos
{
    public static IEndpointRouteBuilder MapearDispositivos(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var dispositivos = rutas.MapGroup("/dispositivos").WithTags("Móviles del equipo");

        dispositivos.MapGet("", ListarAsync)
            .WithSummary("Lista los móviles emparejados con el local.")
            .RequierePermiso(Permisos.UsuarioGestionar);

        dispositivos.MapPost("/codigo", CrearCodigoAsync)
            .WithSummary("Crea un código de emparejado de un solo uso (anula el anterior si no se usó).")
            .RequierePermiso(Permisos.UsuarioGestionar)
            .RequierePlanPro();

        dispositivos.MapPost("/{id:guid}/revocar", RevocarAsync)
            .WithSummary("Retira un móvil: deja de funcionar al momento.")
            .RequierePermiso(Permisos.UsuarioGestionar);

        dispositivos.MapPost("/emparejar", EmparejarAsync)
            .WithSummary("El móvil presenta el código escaneado y recibe su clave y su primera sesión.")
            .AllowAnonymous();

        dispositivos.MapPost("/sesion", SesionAsync)
            .WithSummary("Un móvil emparejado abre o renueva su sesión con su clave.")
            .AllowAnonymous();

        return rutas;
    }

    private static async Task<IResult> ListarAsync(IContextoEmpresa contexto, ListarDispositivos caso, CancellationToken ct) =>
        contexto.EmpresaId is { } empresaId
            ? Results.Ok(await caso.EjecutarAsync(empresaId, ct).ConfigureAwait(false))
            : SinEmpresa();

    private static async Task<IResult> CrearCodigoAsync(IContextoEmpresa contexto, CrearCodigoEmparejado caso, HttpContext http, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var codigo = await caso.EjecutarAsync(empresaId, ct).ConfigureAwait(false);

        // El código va tras la almohadilla: el navegador no lo envía al servidor ni queda en sus registros.
        var url = $"{DireccionLocal.Base(http.Request)}/#emparejar={codigo.Codigo}";
        using var generador = new QRCodeGenerator();
        var qr = new SvgQRCode(generador.CreateQrCode(url, QRCodeGenerator.ECCLevel.M)).GetGraphic(6);
        return Results.Ok(new CodigoEmparejadoDto(codigo.DispositivoId, url, qr, codigo.ExpiraEn));
    }

    private static async Task<IResult> RevocarAsync(Guid id, IContextoEmpresa contexto, RevocarDispositivo caso, CancellationToken ct) =>
        contexto.EmpresaId is { } empresaId
            ? (await caso.EjecutarAsync(empresaId, id, ct).ConfigureAwait(false)).ASinContenido()
            : SinEmpresa();

    private static async Task<IResult> EmparejarAsync(EmparejarPeticion peticion, EmparejarDispositivo caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(peticion.Codigo, peticion.Nombre, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> SesionAsync(SesionDispositivoPeticion peticion, AbrirSesionDispositivo caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(peticion.Clave, ct).ConfigureAwait(false)).AOk();

    private static IResult SinEmpresa() =>
        ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
