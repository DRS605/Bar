using System.Text;
using AlxorCore.Documentos.Infraestructura.Impresion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Documentos.Tests;

public class GeneradorOrdenesEscPosTests
{
    [Fact]
    public void El_cajon_recibe_el_impulso_por_los_dos_contactos() =>
        new GeneradorOrdenesEscPos().AbrirCajon().Should().Equal(0x1B, 0x70, 0, 50, 250, 0x1B, 0x70, 1, 50, 250);

    [Fact]
    public void La_prueba_lleva_acentos_y_corta_el_papel()
    {
        var bytes = new GeneradorOrdenesEscPos().Prueba("Bar Sol");

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Encoding.GetEncoding(858).GetString(bytes).Should().Contain("Bar Sol").And.Contain("caña, jamón").And.Contain("€");
        Encoding.GetEncoding(858).GetString(bytes).Split('\n').Should().Contain(new string('-', 48));
        bytes.TakeLast(4).Should().Equal(0x1D, 0x56, 0x42, 0x00);
    }
}
