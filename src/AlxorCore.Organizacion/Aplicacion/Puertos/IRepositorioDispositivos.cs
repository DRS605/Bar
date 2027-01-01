using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.Puertos;

/// <summary>Repositorio de móviles emparejados.</summary>
public interface IRepositorioDispositivos
{
    void Agregar(Dispositivo dispositivo);

    /// <summary>Móviles activos de la empresa, por orden de llegada.</summary>
    Task<IReadOnlyList<Dispositivo>> ListarActivosAsync(Guid empresaId, CancellationToken ct = default);

    Task<Dispositivo?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<Dispositivo?> ObtenerPorCodigoAsync(string codigoHash, CancellationToken ct = default);

    Task<Dispositivo?> ObtenerPorClaveAsync(string claveHash, CancellationToken ct = default);

    Task<bool> EstaActivoAsync(Guid id, CancellationToken ct = default);

    /// <summary>Borra los códigos sin usar de la empresa: solo vale el último que se ha enseñado.</summary>
    Task DescartarPendientesAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Guarda los cambios. Devuelve <c>false</c> si entretanto otro ha gastado el código o retirado el móvil.</summary>
    Task<bool> GuardarSiNoHaCambiadoAsync(CancellationToken ct = default);
}
