using System.Text;
using AlxorCore.Documentos.Aplicacion;

namespace AlxorCore.Documentos.Infraestructura.Impresion;

/// <summary>Órdenes sueltas en ESC/POS: abrir el cajón y la hoja de prueba.</summary>
internal sealed class GeneradorOrdenesEscPos : IGeneradorOrdenesImpresora
{
    // ESC p m t1 t2: impulso de 100 ms. Según el cable, el cajón escucha en un contacto u otro: se avisa a los dos.
    private static readonly byte[] Cajon = { 0x1B, 0x70, 0x00, 0x32, 0xFA, 0x1B, 0x70, 0x01, 0x32, 0xFA };

    private static readonly byte[] Inicio = { 0x1B, 0x40, 0x1B, 0x74, 19, 0x1B, 0x61, 0x01 };   // reinicia, página 858, centrado
    private static readonly byte[] Corte = { 0x1D, 0x56, 0x42, 0x00 };

    public byte[] AbrirCajon() => (byte[])Cajon.Clone();

    public byte[] Prueba(string local)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var texto = $"{local}\n\nPRUEBA DE IMPRESORA\n\nSi lees bien esta línea, todo va:\ncaña, jamón, pingüino, 12,50 €\n\nBarQuery\n\n\n\n";
        return Inicio.Concat(Encoding.GetEncoding(858).GetBytes(texto)).Concat(Corte).ToArray();
    }
}
