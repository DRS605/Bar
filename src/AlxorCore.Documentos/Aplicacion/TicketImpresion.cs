using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Puerto de generación del ticket de una factura en formato <b>ESC/POS</b> (impresora térmica).</summary>
public interface IGeneradorTicketEscPos
{
    /// <summary>Genera los bytes ESC/POS del ticket con los datos del emisor (la empresa).</summary>
    byte[] Generar(FacturaDto factura, EmpresaDto emisor, int columnas = 48);
}

/// <summary>Puerto de las órdenes sueltas a la impresora, también en ESC/POS.</summary>
public interface IGeneradorOrdenesImpresora
{
    /// <summary>Impulso que abre el cajón del dinero enchufado a la impresora.</summary>
    byte[] AbrirCajon();

    /// <summary>Hoja de prueba para comprobar conexión, acentos, ancho del papel y corte.</summary>
    byte[] Prueba(string local, int columnas = 48);
}

/// <summary>Impresora a la que van los trabajos del local activo: por red (dirección) o instalada en Windows (nombre).</summary>
public sealed record DestinoImpresora(
    string? Direccion, int Puerto, string? NombreWindows, bool AbrirCajon, bool ImprimirAlCobrar, bool ImprimirComandas, bool PapelEstrecho)
{
    /// <summary>Letras por línea: 32 en papel de 58 mm y 48 en el de 80 mm.</summary>
    public int Columnas => PapelEstrecho ? 32 : 48;
}

/// <summary>Impresoras instaladas en el ordenador donde corre el programa (las USB, entre otras). Solo en Windows.</summary>
public interface IImpresorasInstaladas
{
    /// <summary>¿Corre el programa en un Windows?</summary>
    bool Disponible { get; }

    /// <summary>Nombres de las impresoras instaladas, sin las virtuales (PDF, fax…).</summary>
    IReadOnlyList<string> Listar();

    /// <summary>Manda los bytes a la impresora sin que el controlador los toque.</summary>
    Task<Resultado> EnviarAsync(string nombre, byte[] datos, CancellationToken ct = default);
}

/// <summary>Puerto de envío a la impresora de tickets del local activo.</summary>
public interface IImpresoraTickets
{
    /// <summary>¿Puede el propio local indicar su impresora en Ajustes? Solo si el programa está instalado en él.</summary>
    bool ConfigurableEnAjustes { get; }

    /// <summary>Impresora del local activo, o nulo si no hay.</summary>
    Task<DestinoImpresora?> DestinoAsync(CancellationToken ct = default);

    /// <summary>Envía los bytes ESC/POS. Falla con un mensaje legible si no hay impresora o no responde.</summary>
    Task<Resultado> ImprimirAsync(byte[] datos, CancellationToken ct = default);
}

/// <summary>Documento listo para imprimir (nombre de archivo y contenido en bytes).</summary>
public sealed record DocumentoImpresion(string NombreArchivo, byte[] Contenido);

/// <summary>Caso de uso: obtener el ticket ESC/POS de una factura (para descargar o enviar a impresora).</summary>
public sealed class ObtenerTicketEscPos
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorTicketEscPos _generador;
    private readonly IImpresoraTickets _impresora;

    public ObtenerTicketEscPos(IConsultaFacturas facturas, IConsultaEmpresas empresas, IGeneradorTicketEscPos generador, IImpresoraTickets impresora)
    {
        _facturas = facturas;
        _empresas = empresas;
        _generador = generador;
        _impresora = impresora;
    }

    public async Task<Resultado<DocumentoImpresion>> EjecutarAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default)
    {
        var factura = await _facturas.ObtenerAsync(facturaId, ct).ConfigureAwait(false);
        if (factura is null)
        {
            return Resultado.Fallo<DocumentoImpresion>(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoImpresion>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var destino = await _impresora.DestinoAsync(ct).ConfigureAwait(false);
        var bytes = _generador.Generar(factura, empresa, destino?.Columnas ?? 48);
        return Resultado.Ok(new DocumentoImpresion($"{factura.NumeroCompleto.Replace('/', '-')}.escpos", bytes));
    }
}

/// <summary>
/// Caso de uso: lo que pasa en la impresora al cobrar. Saca el ticket, abre el cajón (si el local lo tiene
/// activado) o las dos cosas en un solo envío.
/// </summary>
public sealed class ImprimirTicket
{
    private readonly ObtenerTicketEscPos _obtener;
    private readonly IGeneradorOrdenesImpresora _ordenes;
    private readonly IImpresoraTickets _impresora;

    public ImprimirTicket(ObtenerTicketEscPos obtener, IGeneradorOrdenesImpresora ordenes, IImpresoraTickets impresora)
    {
        _obtener = obtener;
        _ordenes = ordenes;
        _impresora = impresora;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid facturaId, bool ticket = true, bool cajon = false, CancellationToken ct = default)
    {
        var doc = await _obtener.EjecutarAsync(empresaId, facturaId, ct).ConfigureAwait(false);
        if (doc.EsFallo)
        {
            return Resultado.Fallo(doc.Error);
        }

        var abrir = cajon && await _impresora.DestinoAsync(ct).ConfigureAwait(false) is { AbrirCajon: true };
        if (!ticket && !abrir)
        {
            return Resultado.Ok();
        }

        // Primero el cajón: se abre sin esperar a que termine de salir el papel.
        IEnumerable<byte> datos = abrir ? _ordenes.AbrirCajon() : Array.Empty<byte>();
        return await _impresora.ImprimirAsync((ticket ? datos.Concat(doc.Valor.Contenido) : datos).ToArray(), ct).ConfigureAwait(false);
    }
}
