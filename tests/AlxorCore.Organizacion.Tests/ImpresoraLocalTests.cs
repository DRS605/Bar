using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests;

public class ImpresoraLocalTests
{
    private sealed class Reloj : IReloj
    {
        public DateTimeOffset AhoraUtc => new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);
    }

    [Theory]
    [InlineData(" 192.168.1.50 ")]
    [InlineData("10.0.0.7")]
    [InlineData("172.16.0.9")]
    [InlineData("172.31.255.1")]
    [InlineData("127.0.0.1")]
    public void Acepta_direcciones_de_la_red_del_local(string direccion)
    {
        var r = ImpresoraLocal.Crear(Guid.NewGuid(), direccion, 9100, true, false, true, new Reloj());

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Direccion.Should().Be(direccion.Trim());
        r.Valor.AbrirCajon.Should().BeTrue();
        r.Valor.ImprimirAlCobrar.Should().BeFalse();
        r.Valor.ImprimirComandas.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("impresora")]
    [InlineData("192.168.1")]
    [InlineData("192.168.1.300")]
    [InlineData("8.8.8.8")]
    [InlineData("172.32.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("3232235826")]
    [InlineData("::1")]
    public void Rechaza_lo_que_no_es_una_direccion_de_la_red_del_local(string? direccion) =>
        ImpresoraLocal.Crear(Guid.NewGuid(), direccion, 9100, true, false, false, new Reloj()).Error.Codigo.Should().Be("impresora.direccion");

    [Theory]
    [InlineData(0)]
    [InlineData(70000)]
    public void Rechaza_puertos_imposibles_sin_tocar_lo_guardado(int puerto)
    {
        var impresora = ImpresoraLocal.Crear(Guid.NewGuid(), "192.168.1.50", 9100, true, false, false, new Reloj()).Valor;

        impresora.Configurar("192.168.1.60", puerto, false, false, false, new Reloj()).Error.Codigo.Should().Be("impresora.puerto");
        impresora.Direccion.Should().Be("192.168.1.50");
    }
}
