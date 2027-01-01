using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using Microsoft.Extensions.Options;

namespace AlxorCore.Documentos.Infraestructura.Impresion;

/// <summary>
/// Genera el ticket de una factura en <b>ESC/POS</b>, el lenguaje de las impresoras térmicas de tickets
/// (papel de 80 mm = 48 columnas; de 58 mm = 32). Produce la secuencia de bytes lista para enviar a la impresora:
/// cabecera del local, líneas, totales con IVA, pie y corte de papel. El texto se codifica en la página
/// de códigos <b>858</b> (Europa occidental, con «€») y se le indica a la impresora que la use.
/// </summary>
internal sealed class GeneradorTicketEscPos : IGeneradorTicketEscPos
{
    private const int PaginaCodigos858 = 19;      // tabla ESC/POS para la página de códigos 858 (Epson)

    // Formato español (coma decimal, punto de millares) sin depender de culturas instaladas —el entorno
    // puede correr en modo «globalization-invariant» (sin ICU), donde GetCultureInfo("es-ES") falla.
    private static readonly NumberFormatInfo Es = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = ".", NumberGroupSizes = new[] { 3 } };

    // ESC/POS
    private static readonly byte[] Inicializar = { 0x1B, 0x40 };                 // ESC @
    private static readonly byte[] SeleccionarCp = { 0x1B, 0x74, PaginaCodigos858 }; // ESC t n
    private static readonly byte[] AlinearIzq = { 0x1B, 0x61, 0x00 };
    private static readonly byte[] AlinearCentro = { 0x1B, 0x61, 0x01 };
    private static readonly byte[] NegritaOn = { 0x1B, 0x45, 0x01 };
    private static readonly byte[] NegritaOff = { 0x1B, 0x45, 0x00 };
    private static readonly byte[] TamanoDoble = { 0x1D, 0x21, 0x11 };           // GS ! doble alto+ancho
    private static readonly byte[] TamanoNormal = { 0x1D, 0x21, 0x00 };

    private readonly OpcionesLeyendaVerifactu _leyenda;

    public GeneradorTicketEscPos(IOptions<OpcionesLeyendaVerifactu> leyenda) => _leyenda = leyenda.Value;

    public byte[] Generar(FacturaDto factura, EmpresaDto emisor, int columnas = 48)
    {
        ArgumentNullException.ThrowIfNull(factura);
        ArgumentNullException.ThrowIfNull(emisor);

        using var flujo = new MemoryStream();
        void Bytes(byte[] b) => flujo.Write(b, 0, b.Length);
        void Linea(string t = "") { Bytes(TextoEscPos.Codificar(t)); flujo.WriteByte(0x0A); }
        void Parrafo(string? t, int ancho) { foreach (var l in TextoEscPos.Partir(t, ancho)) { Linea(l); } }

        Bytes(Inicializar);
        Bytes(SeleccionarCp);

        // Cabecera: nombre del local grande y centrado.
        Bytes(AlinearCentro);
        Bytes(NegritaOn); Bytes(TamanoDoble);
        Parrafo(emisor.RazonSocial, columnas / 2);
        Bytes(TamanoNormal); Bytes(NegritaOff);
        Linea($"NIF: {emisor.Nif}");
        Linea($"Ticket {factura.NumeroCompleto}");
        Linea(factura.FechaEmision.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));

        // Cuerpo: una o dos líneas por consumición.
        Bytes(AlinearIzq);
        Linea(new string('-', columnas));
        foreach (var l in factura.Lineas)
        {
            Parrafo(l.Descripcion, columnas);
            var detalle = $"  {Cantidad(l.Cantidad)} x {Eur(l.PrecioUnitario)}";
            Linea(TextoEscPos.IzqDer(detalle, Eur(l.Base + l.CuotaIva), columnas));
        }

        Linea(new string('-', columnas));
        Linea(TextoEscPos.IzqDer("Base imponible", Eur(factura.BaseImponible), columnas));
        Linea(TextoEscPos.IzqDer("IVA", Eur(factura.CuotaIva), columnas));

        // Total destacado.
        Bytes(NegritaOn); Bytes(TamanoDoble);
        Linea(TextoEscPos.IzqDer("TOTAL", Eur(factura.Total), columnas / 2));
        Bytes(TamanoNormal); Bytes(NegritaOff);

        // VeriFactu: leyenda + QR de cotejo de la AEAT (solo cuando los registros se remiten).
        if (_leyenda.Mostrar && !string.IsNullOrEmpty(factura.Huella))
        {
            Linea();
            Bytes(AlinearCentro);
            Bytes(NegritaOn); Linea("VERI*FACTU"); Bytes(NegritaOff);
            Parrafo("Factura verificable en la sede de la AEAT", columnas);
            var url = Verifactu.UrlCotejo(emisor.Nif, factura.NumeroCompleto, factura.FechaEmision, factura.Total);
            Bytes(QrEscPos.Raster(url));
            Linea();
            Linea($"Huella: {factura.Huella[..Math.Min(16, factura.Huella.Length)]}...");
        }

        // Pie.
        Linea();
        Bytes(AlinearCentro);
        Linea("Gracias por su visita");
        Linea(PieTicket.Firma);
        Bytes(TextoEscPos.Fin(columnas));
        return flujo.ToArray();
    }

    private static string Eur(decimal valor) => valor.ToString("N2", Es) + " €";

    private static string Cantidad(decimal cantidad) =>
        cantidad == Math.Truncate(cantidad) ? ((long)cantidad).ToString(Es) : cantidad.ToString("0.###", Es);
}
