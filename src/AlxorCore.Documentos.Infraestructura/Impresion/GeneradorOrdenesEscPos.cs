using AlxorCore.Documentos.Aplicacion;

namespace AlxorCore.Documentos.Infraestructura.Impresion;

/// <summary>Órdenes sueltas en ESC/POS: abrir el cajón y la hoja de prueba.</summary>
internal sealed class GeneradorOrdenesEscPos : IGeneradorOrdenesImpresora
{
    // ESC p m t1 t2: impulso de 100 ms. Según el cable, el cajón escucha en un contacto u otro: se avisa a los dos.
    private static readonly byte[] Cajon = { 0x1B, 0x70, 0x00, 0x32, 0xFA, 0x1B, 0x70, 0x01, 0x32, 0xFA };

    private static readonly byte[] Inicio = { 0x1B, 0x40, 0x1B, 0x74, 19, 0x1B, 0x61, 0x01 };   // reinicia, página 858, centrado

    public byte[] AbrirCajon() => (byte[])Cajon.Clone();

    public byte[] Prueba(string local, int columnas = 48)
    {
        // Las rayas miden justo una línea: si salen partidas o cortas, el ancho de papel elegido no es el de la impresora.
        var raya = new string('-', columnas);
        var lineas = TextoEscPos.Partir(local, columnas)
            .Concat(new[] { "PRUEBA DE IMPRESORA", "", "caña, jamón, pingüino, 12,50 €", "", raya })
            .Concat(TextoEscPos.Partir("La raya debe ocupar todo el ancho, en una sola línea", columnas))
            .Append("").Append("BarQuery");
        return Inicio.Concat(lineas.SelectMany(l => TextoEscPos.Codificar(l).Append((byte)0x0A))).Concat(TextoEscPos.Fin(columnas)).ToArray();
    }
}
