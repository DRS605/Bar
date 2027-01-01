using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Documentos.Infraestructura.Impresion;

/// <summary>
/// Genera la <b>cuenta previa</b> (pre-ticket) de una mesa en <b>ESC/POS</b>: lo consumido con sus
/// importes y el total, marcada claramente como <b>documento sin valor fiscal</b> (no es la factura).
/// Es lo que el cliente pide para revisar antes de pagar. El texto usa la página de códigos <b>858</b>
/// (acentos y «€») como el resto de la impresión.
/// </summary>
internal sealed class GeneradorCuentaEscPos : IGeneradorCuenta
{
    private const int PaginaCodigos858 = 19;      // tabla ESC/POS para la página de códigos 858 (Epson)

    private static readonly NumberFormatInfo Es = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = ".", NumberGroupSizes = new[] { 3 } };

    private static readonly byte[] Inicializar = { 0x1B, 0x40 };
    private static readonly byte[] SeleccionarCp = { 0x1B, 0x74, PaginaCodigos858 };
    private static readonly byte[] AlinearIzq = { 0x1B, 0x61, 0x00 };
    private static readonly byte[] AlinearCentro = { 0x1B, 0x61, 0x01 };
    private static readonly byte[] NegritaOn = { 0x1B, 0x45, 0x01 };
    private static readonly byte[] NegritaOff = { 0x1B, 0x45, 0x00 };
    private static readonly byte[] TamanoDoble = { 0x1D, 0x21, 0x11 };
    private static readonly byte[] TamanoNormal = { 0x1D, 0x21, 0x00 };

    public byte[] Generar(DatosCuenta datos, int columnas = 48)
    {
        ArgumentNullException.ThrowIfNull(datos);

        using var flujo = new MemoryStream();
        void Bytes(byte[] b) => flujo.Write(b, 0, b.Length);
        void Linea(string t = "") { Bytes(TextoEscPos.Codificar(t)); flujo.WriteByte(0x0A); }
        void Parrafo(string? t, int ancho) { foreach (var l in TextoEscPos.Partir(t, ancho)) { Linea(l); } }

        Bytes(Inicializar);
        Bytes(SeleccionarCp);

        // Cabecera: nombre del local grande y centrado, mesa y hora.
        Bytes(AlinearCentro);
        Bytes(NegritaOn); Bytes(TamanoDoble);
        Parrafo(datos.Local, columnas / 2);
        Bytes(TamanoNormal);
        Linea("CUENTA");
        Bytes(NegritaOff);
        Parrafo(datos.Mesa, columnas);
        Linea(HoraLocal.De(datos.Hora).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));

        // Cuerpo: una o dos líneas por consumición.
        Bytes(AlinearIzq);
        Linea(new string('-', columnas));
        foreach (var l in datos.Lineas)
        {
            Parrafo(l.Descripcion, columnas);
            var detalle = $"  {Cantidad(l.Cantidad)} x {Eur(l.PrecioUnitario)}";
            Linea(TextoEscPos.IzqDer(detalle, Eur(l.Total), columnas));
        }

        Linea(new string('-', columnas));
        Linea(TextoEscPos.IzqDer("Base imponible", Eur(datos.Base), columnas));
        Linea(TextoEscPos.IzqDer("IVA", Eur(datos.CuotaIva), columnas));

        // Total destacado.
        Bytes(NegritaOn); Bytes(TamanoDoble);
        Linea(TextoEscPos.IzqDer("TOTAL", Eur(datos.Total), columnas / 2));
        Bytes(TamanoNormal); Bytes(NegritaOff);

        if (!string.IsNullOrWhiteSpace(datos.Notas))
        {
            Bytes(AlinearIzq);
            Parrafo($"Nota: {datos.Notas}", columnas);
        }

        // Pie: deja claro que NO es la factura.
        Linea();
        Bytes(AlinearCentro);
        Bytes(NegritaOn);
        Linea("Documento sin valor fiscal");
        Bytes(NegritaOff);
        Parrafo("No es una factura. Pida su ticket al pagar.", columnas);
        Bytes(TextoEscPos.Fin(columnas));
        return flujo.ToArray();
    }

    private static string Eur(decimal valor) => valor.ToString("N2", Es) + " €";

    private static string Cantidad(decimal cantidad) =>
        cantidad == Math.Truncate(cantidad) ? ((long)cantidad).ToString(Es) : cantidad.ToString("0.###", Es);
}
