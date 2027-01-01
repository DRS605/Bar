using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de los móviles emparejados por QR y de lo que puede hacer (y ver) un camarero.</summary>
public sealed class DispositivosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public DispositivosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record CodigoResp(Guid Id, string Url, string Qr)
    {
        public string Codigo => Url[(Url.IndexOf('=', StringComparison.Ordinal) + 1)..];
    }

    private sealed record EmpresaResp(Guid Id, string RazonSocial);
    private sealed record SesionResp(string Token, Guid DispositivoId, string Nombre, EmpresaResp Empresa);
    private sealed record EmparejadoResp(string Clave, SesionResp Sesion);
    private sealed record MovilResp(Guid Id, string Nombre);
    private sealed record IdResp(Guid Id);
    private sealed record ComandaResp(Guid Id, string? UsuarioNombre, decimal Total, Guid? FacturaId);
    private sealed record ProductoResp(Guid Id, decimal PrecioCompra);

    private static async Task<CodigoResp> SacarCodigoAsync(HttpClient dueno) =>
        (await (await dueno.PostAsync(Ruta("/dispositivos/codigo"), null)).Content.ReadFromJsonAsync<CodigoResp>())!;

    private async Task<(HttpClient Movil, EmparejadoResp Datos)> EmparejarAsync(HttpClient dueno, string nombre = "Lucía")
    {
        var codigo = await SacarCodigoAsync(dueno);
        var movil = _fabrica.CreateClient();
        var resp = await movil.PostAsJsonAsync("/dispositivos/emparejar", new { codigo.Codigo, Nombre = nombre });
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var datos = (await resp.Content.ReadFromJsonAsync<EmparejadoResp>())!;
        movil.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", datos.Sesion.Token);
        return (movil, datos);
    }

    private static Uri Ruta(string ruta) => new(ruta, UriKind.Relative);

    [Fact]
    public async Task El_movil_emparejado_toma_una_comanda_la_cobra_y_saca_el_ticket()
    {
        var (dueno, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var mesa = (await (await dueno.PostAsJsonAsync("/mesas", new { Nombre = "Mesa 1", Capacidad = 4 })).Content.ReadFromJsonAsync<IdResp>())!;
        var cana = (await (await dueno.PostAsJsonAsync("/productos",
            new { Nombre = "Caña", PrecioUnitario = 1.5m, PrecioCompra = 0.4m, CodigoIva = "IVA10", Tipo = "Bien", Unidad = "ud" })).Content.ReadFromJsonAsync<IdResp>())!;

        var (movil, datos) = await EmparejarAsync(dueno);
        datos.Sesion.Empresa.Id.Should().Be(empresaId);

        var abierta = await movil.PostAsJsonAsync("/comandas", new { MesaId = mesa.Id });
        abierta.StatusCode.Should().Be(HttpStatusCode.Created);
        var comanda = (await abierta.Content.ReadFromJsonAsync<ComandaResp>())!;
        comanda.UsuarioNombre.Should().Be("Lucía");
        (await movil.PostAsJsonAsync($"/comandas/{comanda.Id}/lineas", new { ProductoId = cana.Id, Cantidad = 2 })).EnsureSuccessStatusCode();
        var cobro = await movil.PostAsJsonAsync($"/comandas/{comanda.Id}/cobrar", new { Metodo = "Efectivo" });
        cobro.StatusCode.Should().Be(HttpStatusCode.OK);
        var cobrada = (await cobro.Content.ReadFromJsonAsync<ComandaResp>())!;
        cobrada.Total.Should().Be(3m);
        (await movil.GetAsync(Ruta($"/facturas/{cobrada.FacturaId}/pdf"))).StatusCode.Should().Be(HttpStatusCode.OK);
        var ticket = await movil.PostAsJsonAsync("/tickets", new { Lineas = new[] { new { Descripcion = "Caña", Cantidad = 2, PrecioUnitario = 1.5m, CodigoIva = "IVA10" } } });
        ticket.IsSuccessStatusCode.Should().BeTrue();
        var emitido = (await ticket.Content.ReadFromJsonAsync<IdResp>())!;
        (await movil.PostAsJsonAsync("/cobros", new { FacturaId = emitido.Id, Importe = 3m, Metodo = "Efectivo" })).IsSuccessStatusCode.Should().BeTrue();

        // El coste de compra no llega al móvil, pero el dueño sí lo ve.
        (await movil.GetFromJsonAsync<List<ProductoResp>>("/productos"))!.Should().OnlyContain(p => p.PrecioCompra == 0m);
        (await movil.GetFromJsonAsync<ProductoResp>($"/productos/{cana.Id}"))!.PrecioCompra.Should().Be(0m);
        (await dueno.GetFromJsonAsync<ProductoResp>($"/productos/{cana.Id}"))!.PrecioCompra.Should().Be(0.4m);
    }

    [Fact]
    public async Task El_camarero_no_ve_la_cuenta_bancaria_ni_cambia_el_plan()
    {
        var (dueno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await dueno.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = "ES9121000418450200051332" })).EnsureSuccessStatusCode();
        var (movil, _) = await EmparejarAsync(dueno);

        (await dueno.GetStringAsync(Ruta("/empresas/actual"))).Should().Contain("ES9121000418450200051332");
        (await movil.GetStringAsync(Ruta("/empresas/actual"))).Should().NotContain("ES9121000418450200051332");
        (await movil.PutAsJsonAsync("/suscripcion", new { Plan = "Essential" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("/informes/dashboard")]
    [InlineData("/informes/ventas")]
    [InlineData("/informes/cierre-caja")]
    [InlineData("/comandas/ventas-por-camarero")]
    [InlineData("/caja/arqueo")]
    [InlineData("/caja/movimientos")]
    [InlineData("/facturas")]
    [InlineData("/gastos")]
    [InlineData("/clientes")]
    [InlineData("/proveedores")]
    [InlineData("/usuarios")]
    [InlineData("/dispositivos")]
    [InlineData("/auditoria")]
    [InlineData("/cuenta/exportar")]
    [InlineData("/reservas/agenda")]
    public async Task El_camarero_no_ve_la_gestion_del_local(string ruta)
    {
        var (dueno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (movil, _) = await EmparejarAsync(dueno);

        (await movil.GetAsync(Ruta(ruta))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task El_camarero_no_cambia_mesas_carta_promociones_turnos_ni_empresas()
    {
        var (dueno, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (movil, _) = await EmparejarAsync(dueno);

        (await movil.PostAsJsonAsync("/mesas", new { Nombre = "X", Capacidad = 2 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await movil.PostAsJsonAsync("/productos", new { Nombre = "X", PrecioUnitario = 1m, CodigoIva = "IVA10" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await movil.PutAsJsonAsync("/carta/menu-dia", new { Precio = 1m })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await movil.PostAsJsonAsync("/promociones", new { Nombre = "X" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await movil.PostAsJsonAsync("/turnos", new { Nombre = "X" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await movil.PostAsync(Ruta("/dispositivos/codigo"), null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await movil.PostAsJsonAsync("/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "X" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await movil.PostAsync(Ruta($"/empresas/{empresaId}/seleccionar"), null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Un_codigo_vale_una_sola_vez_y_sacar_otro_anula_el_anterior()
    {
        var (dueno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var viejo = await SacarCodigoAsync(dueno);
        var nuevo = await SacarCodigoAsync(dueno);
        var movil = _fabrica.CreateClient();

        nuevo.Qr.Should().Contain("<svg");
        (await movil.PostAsJsonAsync("/dispositivos/emparejar", new { viejo.Codigo, Nombre = "A" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Dos móviles a la vez con el mismo código: solo entra uno.
        var intentos = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(i => movil.PostAsJsonAsync("/dispositivos/emparejar", new { nuevo.Codigo, Nombre = $"Móvil {i}" })));
        intentos.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        intentos.Count(r => r.StatusCode == HttpStatusCode.BadRequest).Should().Be(5);
        (await dueno.GetFromJsonAsync<List<MovilResp>>("/dispositivos")).Should().ContainSingle();
    }

    [Fact]
    public async Task El_movil_renueva_su_sesion_y_al_quitarlo_deja_de_entrar_al_momento()
    {
        var (dueno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (movil, datos) = await EmparejarAsync(dueno);

        (await movil.PostAsJsonAsync("/dispositivos/sesion", new { datos.Clave })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await movil.GetAsync(Ruta("/mesas"))).StatusCode.Should().Be(HttpStatusCode.OK);

        (await dueno.PostAsync(Ruta($"/dispositivos/{datos.Sesion.DispositivoId}/revocar"), null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await movil.GetAsync(Ruta("/mesas"))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await movil.PostAsJsonAsync("/dispositivos/sesion", new { datos.Clave })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await dueno.GetFromJsonAsync<List<MovilResp>>("/dispositivos")).Should().BeEmpty();
    }

    [Fact]
    public async Task Otro_local_no_ve_ni_quita_mis_moviles()
    {
        var (dueno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (movil, datos) = await EmparejarAsync(dueno);
        var (otro, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        (await otro.GetFromJsonAsync<List<MovilResp>>("/dispositivos")).Should().BeEmpty();
        (await otro.PostAsync(Ruta($"/dispositivos/{datos.Sesion.DispositivoId}/revocar"), null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await movil.GetAsync(Ruta("/mesas"))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("192.168.1.40:3400", "http://192.168.1.40:3400/")]
    [InlineData("bar.example.com", "http://bar.example.com/")]
    public async Task Los_enlaces_para_moviles_usan_la_direccion_con_la_que_se_ha_entrado(string anfitrion, string esperado)
    {
        var (dueno, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        dueno.DefaultRequestHeaders.Host = anfitrion;

        (await SacarCodigoAsync(dueno)).Url.Should().StartWith(esperado + "#emparejar=");
        (await dueno.GetStringAsync(Ruta($"/carta/{empresaId}/enlace"))).Should().Contain(esperado + "carta.html");
    }

    [Fact]
    public async Task En_Essential_no_se_emparejan_moviles()
    {
        var (dueno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await dueno.PutAsJsonAsync("/suscripcion", new { Plan = "Essential" })).EnsureSuccessStatusCode();

        (await dueno.PostAsync(Ruta("/dispositivos/codigo"), null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
