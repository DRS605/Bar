using System.Text;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Infraestructura.Impresion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Documentos.Tests;

/// <summary>Nada se sale del papel, en 80 y en 58 mm, y ningún texto puede dar órdenes a la impresora.</summary>
public class PapelEstrechoTests
{
    private static readonly DateTimeOffset Hora = new(2026, 2, 14, 21, 0, 0, TimeSpan.Zero);
    private const string Largo = "Café con leche grande con doble de azúcar y leche sin lactosa templada";

    /// <summary>Lo que ocupa cada línea impresa, contando doble las letras de doble ancho.</summary>
    internal static List<(string Texto, int Ancho)> Lineas(byte[] datos)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var (lineas, actual, doble, ancho) = (new List<(string, int)>(), new List<byte>(), 1, 0);
        for (var i = 0; i < datos.Length; i++)
        {
            switch (datos[i])
            {
                case 0x1B when datos[i + 1] == 0x40: i += 1; break;
                case 0x1B: i += 2; break;
                case 0x1D when datos[i + 1] == 0x21: doble = (datos[i + 2] >> 4) + 1; i += 2; break;
                case 0x1D when datos[i + 1] == 0x56: i += 3; break;
                case 0x1D when datos[i + 1] == 0x76: i += 7 + ((datos[i + 4] + (datos[i + 5] << 8)) * (datos[i + 6] + (datos[i + 7] << 8))); break;
                case 0x0A: lineas.Add((Encoding.GetEncoding(858).GetString(actual.ToArray()), ancho)); actual.Clear(); ancho = 0; break;
                default: actual.Add(datos[i]); ancho += doble; break;
            }
        }

        return lineas;
    }

    [Theory]
    [InlineData(32)]
    [InlineData(48)]
    public void Cuenta_comanda_y_prueba_caben_enteras(int columnas)
    {
        var cuenta = Lineas(new GeneradorCuentaEscPos().Generar(new DatosCuenta("Restaurante Sol de Levante S.L.", "Mesa 4", Hora,
            new List<LineaCuenta> { new(12m, Largo, 1234.50m, 14814m) }, 13467.27m, 1346.73m, 14814m, Largo), columnas));
        var comanda = Lineas(new GeneradorComandaCocinaEscPos().Generar(new DatosComandaCocina("Terraza de la plaza 12", Hora,
            new List<LineaCocina> { new(2m, Largo, Largo, "Cocina"), new(1m, "Caña", null, "Barra") }, Largo), columnas));
        var prueba = Lineas(new GeneradorOrdenesEscPos().Prueba("Restaurante Sol de Levante S.L.", columnas));

        foreach (var papel in new[] { cuenta, comanda, prueba })
        {
            papel.Should().OnlyContain(l => l.Ancho <= columnas);
        }

        // Los textos largos siguen en la línea siguiente: no se pierde nada.
        string.Join(' ', cuenta.Select(l => l.Texto)).Should().Contain(Largo);
        string.Join(' ', comanda.Select(l => l.Texto)).Should().Contain(Largo);
        cuenta.Should().Contain(l => l.Texto.StartsWith("TOTAL") && l.Ancho == columnas);
    }

    [Fact]
    public void Una_nota_con_caracteres_de_control_no_puede_abrir_el_cajon()
    {
        var datos = new GeneradorComandaCocinaEscPos().Generar(new DatosComandaCocina("Mesa 1", Hora,
            new List<LineaCocina> { new(1m, "Caña", "a\u001bp\u0000\u0032\u00fab ←p0", null) }, "\u001b@\u2190p"));

        datos.AsSpan().IndexOf(new byte[] { 0x1B, 0x70 }).Should().Be(-1);
    }

    [Fact]
    public void Parte_por_palabras_y_solo_corta_las_que_no_caben()
    {
        TextoEscPos.Partir("uno dos tres", 7).Should().Equal("uno dos", "tres");
        TextoEscPos.Partir("abcdefghij", 4).Should().Equal("abcd", "efgh", "ij");
        TextoEscPos.Partir("   > abcdefghij", 8).Should().OnlyContain(l => l.Length <= 8);
        TextoEscPos.Partir(null, 8).Should().Equal(string.Empty);
    }
}
