using System.Text;

namespace AlxorCore.Documentos.Infraestructura.Impresion;

/// <summary>Lo común a todo lo que se imprime en ESC/POS: codificar el texto, repartirlo en líneas y cerrar el papel.</summary>
internal static class TextoEscPos
{
    private static readonly Encoding Cp858 = CrearCodificacion();

    /// <summary>
    /// Texto en la página de códigos <b>858</b> (Europa occidental, con «€»). Quita los caracteres de control: hay textos que
    /// escribe un cliente desde la carta QR (la nota de un plato) y no deben poder dar órdenes a la impresora.
    /// </summary>
    public static byte[] Codificar(string texto)
    {
        // Se mira el resultado, no el texto: algunos símbolos (como «←») acaban codificados como un control.
        var bytes = Cp858.GetBytes(texto);
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] is < 0x20 or 0x7F)
            {
                bytes[i] = (byte)' ';
            }
        }

        return bytes;
    }

    /// <summary>Reparte el texto en líneas sin cortar palabras, salvo las que no quepan enteras.</summary>
    public static IEnumerable<string> Partir(string? texto, int ancho)
    {
        var resto = (texto ?? string.Empty).TrimEnd();
        while (resto.Length > ancho)
        {
            var corte = resto.LastIndexOf(' ', ancho);
            if (corte <= 0 || string.IsNullOrWhiteSpace(resto[..corte]))
            {
                corte = ancho;
            }

            yield return resto[..corte].TrimEnd();
            resto = resto[corte..].TrimStart();
        }

        yield return resto;
    }

    /// <summary>Coloca un texto a la izquierda y otro a la derecha del ancho dado.</summary>
    public static string IzqDer(string izq, string der, int ancho)
    {
        var maxIzq = Math.Max(0, ancho - der.Length - 1);
        var i = izq.Length > maxIzq ? izq[..maxIzq] : izq;
        return i + new string(' ', Math.Max(1, ancho - i.Length - der.Length)) + der;
    }

    /// <summary>Línea del total: a doble tamaño o, si el importe no cabe así, solo a doble alto.</summary>
    public static byte[] Total(string importe, int columnas)
    {
        var cabe = "TOTAL ".Length + importe.Length <= columnas / 2;
        return new byte[] { 0x1D, 0x21, cabe ? (byte)0x11 : (byte)0x01 }       // GS ! tamaño
            .Concat(Codificar(IzqDer("TOTAL", importe, cabe ? columnas / 2 : columnas)))
            .Concat(new byte[] { 0x0A, 0x1D, 0x21, 0x00 }).ToArray();
    }

    /// <summary>Avance y corte. En papel estrecho avanza más: muchas de esas impresoras no cortan y el papel se arranca a mano.</summary>
    public static byte[] Fin(int columnas) =>
        Enumerable.Repeat((byte)0x0A, columnas < 48 ? 5 : 3).Concat(new byte[] { 0x1D, 0x56, 0x42, 0x00 }).ToArray();   // GS V B

    private static Encoding CrearCodificacion()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(858);
    }
}
