using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>Móvil emparejado, tal como lo ve el propietario.</summary>
public sealed record DispositivoDto(Guid Id, string Nombre, DateTimeOffset EmparejadoEn, DateTimeOffset UltimoUsoEn);

/// <summary>Código recién creado para enseñarlo en pantalla.</summary>
public sealed record CodigoEmparejado(Guid DispositivoId, string Codigo, DateTimeOffset ExpiraEn);

/// <summary>Local al que pertenece el móvil (sin datos fiscales ni bancarios).</summary>
public sealed record LocalDispositivo(Guid Id, string RazonSocial);

/// <summary>Sesión de un móvil emparejado.</summary>
public sealed record SesionDispositivo(string Token, DateTimeOffset ExpiraEn, Guid DispositivoId, string Nombre, LocalDispositivo Empresa);

/// <summary>Resultado de emparejar: la clave del aparato (solo se entrega aquí) y su primera sesión.</summary>
public sealed record DispositivoEmparejado(string Clave, SesionDispositivo Sesion);

/// <summary>Caso de uso: crear el código que escanea el móvil.</summary>
public sealed class CrearCodigoEmparejado
{
    private readonly IRepositorioDispositivos _dispositivos;
    private readonly IUnidadDeTrabajoOrganizacion _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public CrearCodigoEmparejado(IRepositorioDispositivos dispositivos, IUnidadDeTrabajoOrganizacion unidadDeTrabajo, IReloj reloj)
    {
        _dispositivos = dispositivos;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<CodigoEmparejado> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        await _dispositivos.DescartarPendientesAsync(empresaId, ct).ConfigureAwait(false);
        var (dispositivo, codigo) = Dispositivo.Preparar(empresaId, _reloj);
        _dispositivos.Agregar(dispositivo);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return new CodigoEmparejado(dispositivo.Id, codigo, dispositivo.CodigoExpira);
    }
}

/// <summary>Emite la sesión de un móvil: identidad propia, rol Camarero y solo el local al que pertenece.</summary>
public sealed class EmisorSesionDispositivo
{
    private readonly IRepositorioEmpresas _empresas;
    private readonly IProveedorTokens _tokens;

    public EmisorSesionDispositivo(IRepositorioEmpresas empresas, IProveedorTokens tokens)
    {
        _empresas = empresas;
        _tokens = tokens;
    }

    public async Task<Resultado<SesionDispositivo>> EmitirAsync(Dispositivo dispositivo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dispositivo);

        var empresa = await _empresas.ObtenerPorIdAsync(dispositivo.EmpresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<SesionDispositivo>(AbrirSesionDispositivo.NoEmparejado());
        }

        var nombre = dispositivo.Nombre ?? string.Empty;
        var rol = Rol.Camarero;
        var token = _tokens.GenerarToken(
            new IdentidadUsuario(dispositivo.Id, string.Empty, nombre, EmailVerificado: false),
            new AlcanceEmpresa(empresa.Id, rol.Codigo, rol.PermisosConcedidos.ToList(), EsDispositivo: true));
        return Resultado.Ok(new SesionDispositivo(token.Token, token.ExpiraEn, dispositivo.Id, nombre, new LocalDispositivo(empresa.Id, empresa.RazonSocial)));
    }
}

/// <summary>Caso de uso: el móvil presenta el código escaneado y queda emparejado.</summary>
public sealed class EmparejarDispositivo
{
    private readonly IRepositorioDispositivos _dispositivos;
    private readonly EmisorSesionDispositivo _sesiones;
    private readonly IReloj _reloj;

    public EmparejarDispositivo(IRepositorioDispositivos dispositivos, EmisorSesionDispositivo sesiones, IReloj reloj)
    {
        _dispositivos = dispositivos;
        _sesiones = sesiones;
        _reloj = reloj;
    }

    public async Task<Resultado<DispositivoEmparejado>> EjecutarAsync(string? codigo, string? nombre, CancellationToken ct = default)
    {
        var dispositivo = await _dispositivos.ObtenerPorCodigoAsync(TokenSeguro.Hash(codigo), ct).ConfigureAwait(false);
        if (dispositivo is null)
        {
            return Resultado.Fallo<DispositivoEmparejado>(Dispositivo.CodigoNoValido());
        }

        var clave = dispositivo.Emparejar(codigo!, nombre, _reloj);
        if (clave.EsFallo)
        {
            return Resultado.Fallo<DispositivoEmparejado>(clave.Error);
        }

        var sesion = await _sesiones.EmitirAsync(dispositivo, ct).ConfigureAwait(false);
        if (sesion.EsFallo)
        {
            return Resultado.Fallo<DispositivoEmparejado>(sesion.Error);
        }

        return await _dispositivos.GuardarSiNoHaCambiadoAsync(ct).ConfigureAwait(false)
            ? Resultado.Ok(new DispositivoEmparejado(clave.Valor, sesion.Valor))
            : Resultado.Fallo<DispositivoEmparejado>(Dispositivo.CodigoNoValido());
    }
}

/// <summary>Caso de uso: un móvil ya emparejado abre o renueva su sesión con su clave.</summary>
public sealed class AbrirSesionDispositivo
{
    private readonly IRepositorioDispositivos _dispositivos;
    private readonly EmisorSesionDispositivo _sesiones;
    private readonly IReloj _reloj;

    public AbrirSesionDispositivo(IRepositorioDispositivos dispositivos, EmisorSesionDispositivo sesiones, IReloj reloj)
    {
        _dispositivos = dispositivos;
        _sesiones = sesiones;
        _reloj = reloj;
    }

    public async Task<Resultado<SesionDispositivo>> EjecutarAsync(string? clave, CancellationToken ct = default)
    {
        var dispositivo = await _dispositivos.ObtenerPorClaveAsync(TokenSeguro.Hash(clave), ct).ConfigureAwait(false);
        if (dispositivo is null || !dispositivo.EstaActivo)
        {
            return Resultado.Fallo<SesionDispositivo>(NoEmparejado());
        }

        var sesion = await _sesiones.EmitirAsync(dispositivo, ct).ConfigureAwait(false);
        if (sesion.EsFallo)
        {
            return sesion;
        }

        dispositivo.RegistrarUso(_reloj);
        return await _dispositivos.GuardarSiNoHaCambiadoAsync(ct).ConfigureAwait(false)
            ? sesion
            : Resultado.Fallo<SesionDispositivo>(NoEmparejado());
    }

    internal static Error NoEmparejado() =>
        Error.NoAutenticado("dispositivo.no_emparejado", "Este móvil ya no está emparejado. Pide que te saquen otro código.");
}

/// <summary>Caso de uso: listar los móviles emparejados del local.</summary>
public sealed class ListarDispositivos
{
    private readonly IRepositorioDispositivos _dispositivos;

    public ListarDispositivos(IRepositorioDispositivos dispositivos) => _dispositivos = dispositivos;

    public async Task<IReadOnlyList<DispositivoDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) =>
        (await _dispositivos.ListarActivosAsync(empresaId, ct).ConfigureAwait(false))
            .Select(d => new DispositivoDto(d.Id, d.Nombre ?? string.Empty, d.EmparejadoEn ?? d.CreadoEn, d.UltimoUsoEn ?? d.CreadoEn))
            .ToList();
}

/// <summary>Caso de uso: retirar un móvil emparejado.</summary>
public sealed class RevocarDispositivo
{
    private readonly IRepositorioDispositivos _dispositivos;
    private readonly IUnidadDeTrabajoOrganizacion _unidadDeTrabajo;

    public RevocarDispositivo(IRepositorioDispositivos dispositivos, IUnidadDeTrabajoOrganizacion unidadDeTrabajo)
    {
        _dispositivos = dispositivos;
        _unidadDeTrabajo = unidadDeTrabajo;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var dispositivo = await _dispositivos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (dispositivo is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("dispositivo.no_encontrado", "Ese móvil no está emparejado con tu local."));
        }

        dispositivo.Revocar();
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
