using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>Ajustes de la impresora del local. Sin dirección significa «sin impresora».</summary>
public sealed record DatosImpresora(string? Direccion, int Puerto = ImpresoraLocal.PuertoHabitual, bool AbrirCajon = false, bool ImprimirAlCobrar = false, bool ImprimirComandas = false);

/// <summary>Caso de uso: guardar (o quitar, si no hay dirección) la impresora del local.</summary>
public sealed class GuardarImpresora
{
    private readonly IRepositorioImpresoras _impresoras;
    private readonly IUnidadDeTrabajoOrganizacion _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public GuardarImpresora(IRepositorioImpresoras impresoras, IUnidadDeTrabajoOrganizacion unidadDeTrabajo, IReloj reloj)
    {
        _impresoras = impresoras;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, DatosImpresora datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var impresora = await _impresoras.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(datos.Direccion))
        {
            if (impresora is not null)
            {
                _impresoras.Quitar(impresora);
            }
        }
        else if (impresora is not null)
        {
            var cambio = impresora.Configurar(datos.Direccion, datos.Puerto, datos.AbrirCajon, datos.ImprimirAlCobrar, datos.ImprimirComandas, _reloj);
            if (cambio.EsFallo)
            {
                return cambio;
            }
        }
        else
        {
            var nueva = ImpresoraLocal.Crear(empresaId, datos.Direccion, datos.Puerto, datos.AbrirCajon, datos.ImprimirAlCobrar, datos.ImprimirComandas, _reloj);
            if (nueva.EsFallo)
            {
                return Resultado.Fallo(nueva.Error);
            }

            _impresoras.Agregar(nueva.Valor);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
