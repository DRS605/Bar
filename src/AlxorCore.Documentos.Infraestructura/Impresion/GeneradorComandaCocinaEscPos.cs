using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Documentos.Infraestructura.Impresion;

/// <summary>
/// Genera la <b>comanda de cocina/barra</b> en <b>ESC/POS</b>: lo que hay que preparar (mesa, hora y
/// artículos en grande, <b>sin precios</b>), para el pase de cocina. Distinta del ticket de cobro. El
/// texto usa la página de códigos <b>858</b> (acentos y «€») como el resto de la impresión.
/// </summary>
internal sealed class GeneradorComandaCocinaEscPos : IGeneradorComandaCocina
{
    private static readonly NumberFormatInfo Es = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = ".", NumberGroupSizes = new[] { 3 } };

    private static readonly byte[] Inicializar = { 0x1B, 0x40 };
    private static readonly byte[] SeleccionarCp = { 0x1B, 0x74, 19 };
    private static readonly byte[] AlinearIzq = { 0x1B, 0x61, 0x00 };
    private static readonly byte[] AlinearCentro = { 0x1B, 0x61, 0x01 };
    private static readonly byte[] NegritaOn = { 0x1B, 0x45, 0x01 };
    private static readonly byte[] NegritaOff = { 0x1B, 0x45, 0x00 };
    private static readonly byte[] TamanoDoble = { 0x1D, 0x21, 0x11 };
    private static readonly byte[] TamanoAlto = { 0x1D, 0x21, 0x01 };  // solo doble alto
    private static readonly byte[] TamanoNormal = { 0x1D, 0x21, 0x00 };

    public byte[] Generar(DatosComandaCocina datos, int columnas = 48)
    {
        ArgumentNullException.ThrowIfNull(datos);

        using var flujo = new MemoryStream();
        void Bytes(byte[] b) => flujo.Write(b, 0, b.Length);
        void Linea(string t = "") { Bytes(TextoEscPos.Codificar(t)); flujo.WriteByte(0x0A); }
        void Parrafo(string? t, int ancho) { foreach (var l in TextoEscPos.Partir(t, ancho)) { Linea(l); } }

        Bytes(Inicializar);
        Bytes(SeleccionarCp);

        // Cabecera grande y centrada: mesa y hora.
        Bytes(AlinearCentro);
        Bytes(NegritaOn); Bytes(TamanoDoble);
        Parrafo(datos.Mesa, columnas / 2);
        Bytes(TamanoNormal);
        Linea(HoraLocal.De(datos.Hora).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));
        Bytes(NegritaOff);

        // Artículos a preparar, en grande y sin precios.
        Bytes(AlinearIzq);
        Linea(new string('-', 32));
        Bytes(NegritaOn); Bytes(TamanoAlto);
        // Agrupamos por zona (Cocina/Barra): si hay más de una, se imprime una cabecera por zona.
        var grupos = datos.Lineas
            .GroupBy(l => string.IsNullOrWhiteSpace(l.Zona) ? "" : l.Zona!)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var variasZonas = grupos.Count(g => g.Key.Length > 0) > 1;
        foreach (var g in grupos)
        {
            if (variasZonas && g.Key.Length > 0)
            {
                Bytes(TamanoNormal);
                Linea($"== {g.Key.ToUpperInvariant()} ==");
                Bytes(TamanoAlto);
            }

            foreach (var l in g)
            {
                Parrafo($"{Cantidad(l.Cantidad)} x {l.Descripcion}", columnas);
                if (!string.IsNullOrWhiteSpace(l.Nota))
                {
                    Bytes(TamanoNormal);
                    Parrafo($"   > {l.Nota}", columnas);
                    Bytes(TamanoAlto);
                }
            }
        }

        Bytes(TamanoNormal); Bytes(NegritaOff);
        Linea(new string('-', 32));

        if (!string.IsNullOrWhiteSpace(datos.Notas))
        {
            Parrafo($"Nota: {datos.Notas}", columnas);
        }

        Bytes(TextoEscPos.Fin(columnas));
        return flujo.ToArray();
    }

    private static string Cantidad(decimal cantidad) =>
        cantidad == Math.Truncate(cantidad) ? ((long)cantidad).ToString(Es) : cantidad.ToString("0.###", Es);
}
