using System.Collections.Concurrent;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.IntegrationTests;

/// <summary>Un «Windows» con una impresora USB instalada que apunta lo que recibe.</summary>
public sealed class ImpresorasDePrueba : IImpresorasInstaladas
{
    public ConcurrentQueue<(string Nombre, byte[] Datos)> Enviados { get; } = new();

    public bool Disponible => true;

    public IReadOnlyList<string> Listar() => new[] { "GEON POS-80" };

    public Task<Resultado> EnviarAsync(string nombre, byte[] datos, CancellationToken ct = default)
    {
        Enviados.Enqueue((nombre, datos));
        return Task.FromResult(Resultado.Ok());
    }
}
