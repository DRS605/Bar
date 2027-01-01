using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Impresora del local puesta en Ajustes y cajón del dinero, contra una impresora simulada en red.</summary>
public sealed class ImpresoraEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private static readonly byte[] Cajon = { 0x1B, 0x70, 0x00 };
    private static readonly byte[] Corte = { 0x1D, 0x56, 0x42, 0x00 };

    private readonly FabricaApiPruebas _fabrica;

    public ImpresoraEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ImpresoraResp(bool Configurable, string? Direccion, int Puerto, string? NombreWindows, bool AbrirCajon, bool ImprimirAlCobrar, bool ImprimirComandas, bool PapelEstrecho);
    private sealed record InstaladasResp(bool Disponible, List<string> Nombres);
    private sealed record ErrorResp(string Codigo);
    private sealed record CodigoResp(string Url);
    private sealed record SesionResp(string Token);
    private sealed record EmparejadoResp(SesionResp Sesion);

    private static Uri Ruta(string ruta) => new(ruta, UriKind.Relative);

    private static async Task<byte[]> RecibirAsync(TcpListener impresora, Func<Task<HttpResponseMessage>> accion)
    {
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var conexion = impresora.AcceptTcpClientAsync(limite.Token).AsTask();
        (await accion()).StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var cliente = await conexion;
        using var recibido = new MemoryStream();
        await cliente.GetStream().CopyToAsync(recibido, limite.Token);
        return recibido.ToArray();
    }

    private static bool Contiene(byte[] datos, byte[] orden) => datos.AsSpan().IndexOf(orden) >= 0;

    private static async Task<Guid> TicketAsync(HttpClient cliente) =>
        (await (await cliente.PostAsJsonAsync("/tickets",
            new { Lineas = new[] { new { Descripcion = "Caña", Cantidad = 2, PrecioUnitario = 1.5m, CodigoIva = "IVA10" } } })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static Task<HttpResponseMessage> GuardarAsync(HttpClient c, string? direccion, int puerto = 9100, bool cajon = true, bool comandas = false) =>
        c.PutAsJsonAsync("/impresora", new { Direccion = direccion, Puerto = puerto, AbrirCajon = cajon, ImprimirAlCobrar = true, ImprimirComandas = comandas });

    [Fact]
    public async Task Al_cobrar_abre_el_cajon_y_saca_el_ticket_segun_los_ajustes()
    {
        var (dueno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        using var impresora = new TcpListener(IPAddress.Loopback, 0);
        impresora.Start();
        var puerto = ((IPEndPoint)impresora.LocalEndpoint).Port;
        var ticket = await TicketAsync(dueno);

        (await GuardarAsync(dueno, "127.0.0.1", puerto)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await dueno.GetFromJsonAsync<ImpresoraResp>("/impresora")).Should().Be(new ImpresoraResp(true, "127.0.0.1", puerto, null, true, true, false, false));

        var todo = await RecibirAsync(impresora, () => dueno.PostAsync(Ruta($"/facturas/{ticket}/imprimir?ticket=true&cajon=true"), null));
        todo.Take(3).Should().Equal(Cajon);
        Contiene(todo, Corte).Should().BeTrue();

        var soloCajon = await RecibirAsync(impresora, () => dueno.PostAsync(Ruta($"/facturas/{ticket}/imprimir?ticket=false&cajon=true"), null));
        soloCajon.Should().HaveCount(10);

        Contiene(await RecibirAsync(impresora, () => dueno.PostAsync(Ruta($"/facturas/{ticket}/imprimir"), null)), Cajon).Should().BeFalse("con tarjeta no se abre");
        Contiene(await RecibirAsync(impresora, () => dueno.PostAsync(Ruta("/impresora/prueba"), null)), Corte).Should().BeTrue();
        (await RecibirAsync(impresora, () => dueno.PostAsync(Ruta("/impresora/cajon"), null))).Should().HaveCount(10);

        // Con el cajón desactivado, cobrar en efectivo sin ticket no manda nada.
        (await GuardarAsync(dueno, "127.0.0.1", puerto, cajon: false)).EnsureSuccessStatusCode();
        (await dueno.PostAsync(Ruta($"/facturas/{ticket}/imprimir?ticket=false&cajon=true"), null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        impresora.Pending().Should().BeFalse();
    }

    [Fact]
    public async Task La_impresora_USB_recibe_el_cajon_y_el_ticket_por_la_cola_de_Windows()
    {
        var (dueno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ticket = await TicketAsync(dueno);
        (await dueno.GetFromJsonAsync<InstaladasResp>("/impresora/instaladas"))!.Nombres.Should().Equal("GEON POS-80");

        (await dueno.PutAsJsonAsync("/impresora", new { NombreWindows = @"\\otro-equipo\impresora" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await dueno.PutAsJsonAsync("/impresora", new { NombreWindows = "GEON POS-80", AbrirCajon = true, PapelEstrecho = true })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await dueno.GetFromJsonAsync<ImpresoraResp>("/impresora")).Should().Be(new ImpresoraResp(true, null, 9100, "GEON POS-80", true, false, false, true));

        (await dueno.PostAsync(Ruta($"/facturas/{ticket}/imprimir?cajon=true"), null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var (nombre, datos) = _fabrica.Impresoras.Enviados.Should().ContainSingle().Subject;
        nombre.Should().Be("GEON POS-80");
        datos.Take(3).Should().Equal(Cajon);
        Contiene(datos, Corte).Should().BeTrue();
        Contiene(datos, Raya(32)).Should().BeTrue("el papel es de 58 mm");
        Contiene(datos, Raya(33)).Should().BeFalse();
    }

    private static byte[] Raya(int ancho) => Enumerable.Repeat((byte)'-', ancho).ToArray();

    [Fact]
    public async Task La_comanda_sale_en_papel_solo_si_se_ha_pedido()
    {
        var (dueno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        using var impresora = new TcpListener(IPAddress.Loopback, 0);
        impresora.Start();
        var puerto = ((IPEndPoint)impresora.LocalEndpoint).Port;
        var mesa = (await (await dueno.PostAsJsonAsync("/mesas", new { Nombre = "Mesa 1", Capacidad = 4 })).Content.ReadFromJsonAsync<IdResp>())!;
        var cana = (await (await dueno.PostAsJsonAsync("/productos",
            new { Nombre = "Caña", PrecioUnitario = 1.5m, CodigoIva = "IVA10", Tipo = "Bien", Unidad = "ud" })).Content.ReadFromJsonAsync<IdResp>())!;
        var comanda = (await (await dueno.PostAsJsonAsync("/comandas", new { MesaId = mesa.Id })).Content.ReadFromJsonAsync<IdResp>())!;

        foreach (var conPapel in new[] { false, true })
        {
            (await GuardarAsync(dueno, "127.0.0.1", puerto, comandas: conPapel)).EnsureSuccessStatusCode();
            (await dueno.PostAsJsonAsync($"/comandas/{comanda.Id}/lineas", new { ProductoId = cana.Id, Cantidad = 1 })).EnsureSuccessStatusCode();
            (await dueno.PostAsync(Ruta($"/comandas/{comanda.Id}/cocina"), null)).EnsureSuccessStatusCode();
            impresora.Pending().Should().Be(conPapel);
        }
    }

    [Fact]
    public async Task Sin_impresora_o_apagada_avisa_y_cada_local_tiene_la_suya()
    {
        var (dueno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (otro, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ticket = await TicketAsync(dueno);

        // Un puerto que se acaba de liberar: nadie escucha en él, como una impresora apagada.
        int libre;
        using (var hueco = new TcpListener(IPAddress.Loopback, 0))
        {
            hueco.Start();
            libre = ((IPEndPoint)hueco.LocalEndpoint).Port;
        }

        (await GuardarAsync(dueno, "127.0.0.1", libre)).EnsureSuccessStatusCode();
        var apagada = await dueno.PostAsync(Ruta($"/facturas/{ticket}/imprimir"), null);
        apagada.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await apagada.Content.ReadFromJsonAsync<ErrorResp>())!.Codigo.Should().Be("impresora.error");

        (await otro.GetFromJsonAsync<ImpresoraResp>("/impresora"))!.Direccion.Should().BeNull();
        (await (await otro.PostAsync(Ruta("/impresora/cajon"), null)).Content.ReadFromJsonAsync<ErrorResp>())!.Codigo.Should().Be("impresora.no_configurada");

        (await GuardarAsync(dueno, "8.8.8.8")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await GuardarAsync(dueno, null)).EnsureSuccessStatusCode();
        (await dueno.GetFromJsonAsync<ImpresoraResp>("/impresora"))!.Direccion.Should().BeNull();
    }

    [Fact]
    public async Task El_camarero_no_cambia_la_impresora_ni_abre_el_cajon_suelto()
    {
        var (dueno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var url = (await (await dueno.PostAsync(Ruta("/dispositivos/codigo"), null)).Content.ReadFromJsonAsync<CodigoResp>())!.Url;
        var movil = _fabrica.CreateClient();
        var sesion = await (await movil.PostAsJsonAsync("/dispositivos/emparejar",
            new { Codigo = url[(url.IndexOf('=', StringComparison.Ordinal) + 1)..], Nombre = "Lucía" })).Content.ReadFromJsonAsync<EmparejadoResp>();
        movil.DefaultRequestHeaders.Authorization = new("Bearer", sesion!.Sesion.Token);

        (await movil.GetAsync(Ruta("/impresora"))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await GuardarAsync(movil, "192.168.1.50")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await movil.GetAsync(Ruta("/impresora/instaladas"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await movil.PostAsync(Ruta("/impresora/prueba"), null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await movil.PostAsync(Ruta("/impresora/cajon"), null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task En_un_servidor_compartido_no_se_puede_poner_y_se_ignora_la_guardada()
    {
        var (dueno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await GuardarAsync(dueno, "192.168.1.50")).EnsureSuccessStatusCode();

        await using var nube = _fabrica.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["Impresora:ConfigurableEnAjustes"] = "false" })));
        var cliente = nube.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = dueno.DefaultRequestHeaders.Authorization;

        (await cliente.GetFromJsonAsync<ImpresoraResp>("/impresora"))!.Should().Match<ImpresoraResp>(i => !i.Configurable && i.Direccion == null);
        (await cliente.GetFromJsonAsync<InstaladasResp>("/impresora/instaladas"))!.Nombres.Should().BeEmpty();
        (await GuardarAsync(cliente, "192.168.1.60")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
