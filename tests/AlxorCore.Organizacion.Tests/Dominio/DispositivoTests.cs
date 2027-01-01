using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

public class DispositivoTests
{
    private static readonly RelojFijo Reloj = new();

    [Fact]
    public void Emparejar_gasta_el_codigo_y_entrega_una_clave_que_no_se_guarda_en_claro()
    {
        var (movil, codigo) = Dispositivo.Preparar(Guid.NewGuid(), Reloj);

        var clave = movil.Emparejar(codigo, "  Lucía ", Reloj);

        clave.EsCorrecto.Should().BeTrue();
        movil.EstaActivo.Should().BeTrue();
        movil.Nombre.Should().Be("Lucía");
        movil.CodigoHash.Should().BeNull();
        movil.ClaveHash.Should().Be(TokenSeguro.Hash(clave.Valor)).And.NotBe(clave.Valor);
        movil.Emparejar(codigo, "Otro", Reloj).Error.Codigo.Should().Be("dispositivo.codigo_no_valido");
    }

    [Fact]
    public void El_codigo_caduca_a_los_diez_minutos()
    {
        var (movil, codigo) = Dispositivo.Preparar(Guid.NewGuid(), Reloj);

        var justo = new RelojFijo { AhoraUtc = Reloj.AhoraUtc.AddMinutes(10) };
        var tarde = new RelojFijo { AhoraUtc = justo.AhoraUtc.AddSeconds(1) };

        movil.Emparejar(codigo, "Lucía", tarde).Error.Codigo.Should().Be("dispositivo.codigo_caducado");
        movil.Emparejar(codigo, "Lucía", justo).EsCorrecto.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("1234567890123456789012345678901234567890123456789012345678901")]
    public void Sin_un_nombre_valido_no_se_gasta_el_codigo(string? nombre)
    {
        var (movil, codigo) = Dispositivo.Preparar(Guid.NewGuid(), Reloj);

        movil.Emparejar(codigo, nombre, Reloj).Error.Codigo.Should().Be("dispositivo.nombre");

        movil.Emparejar(codigo, "Lucía", Reloj).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Revocar_inutiliza_la_clave()
    {
        var (movil, codigo) = Dispositivo.Preparar(Guid.NewGuid(), Reloj);
        movil.Emparejar(codigo, "Lucía", Reloj);

        movil.Revocar();

        movil.EstaActivo.Should().BeFalse();
        movil.ClaveHash.Should().BeNull();
    }
}
