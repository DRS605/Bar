using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.Puertos;

/// <summary>Repositorio de la impresora de tickets de cada local (una como mucho).</summary>
public interface IRepositorioImpresoras
{
    Task<ImpresoraLocal?> ObtenerAsync(Guid empresaId, CancellationToken ct = default);

    void Agregar(ImpresoraLocal impresora);

    void Quitar(ImpresoraLocal impresora);
}
