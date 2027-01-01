using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AlxorCore.Demo;

/// <summary>Deja la demo con un bar ya montado: carta, mesas, menú del día, turnos, reservas de hoy y una comanda.</summary>
internal static class DatosEjemplo
{
    public const string Correo = "demo@barquery.local";
    public const string Contrasena = "Demo1234";

    private static readonly (string Categoria, string Zona, (string Nombre, decimal Precio)[] Articulos)[] Carta =
    {
        ("Cervezas", "Barra", new[] { ("Caña", 1.50m), ("Doble", 2.20m), ("Tercio", 2.50m), ("Sin alcohol", 2.00m) }),
        ("Vinos", "Barra", new[] { ("Vino tinto", 2.20m), ("Vino blanco", 2.20m), ("Copa de cava", 3.00m) }),
        ("Refrescos", "Barra", new[] { ("Agua", 1.20m), ("Coca-Cola", 1.80m), ("Tónica", 2.00m) }),
        ("Cafés", "Barra", new[] { ("Café", 1.30m), ("Cortado", 1.30m), ("Carajillo", 2.00m) }),
        ("Tapas", "Cocina", new[] { ("Tortilla", 4.50m), ("Croquetas", 5.00m), ("Ensaladilla", 6.00m), ("Jamón", 12.00m), ("Patatas bravas", 5.50m) }),
    };

    public static async Task PrepararAsync(HttpClient http)
    {
        var credenciales = new JsonObject { ["email"] = Correo, ["contrasena"] = Contrasena };
        if (!await EntrarAsync(http, credenciales))
        {
            Console.WriteLine("  Montando el bar de ejemplo…");
            await LlamarAsync(http, HttpMethod.Post, "/auth/registro", new JsonObject { ["email"] = Correo, ["nombre"] = "Demo", ["contrasena"] = Contrasena });
            if (!await EntrarAsync(http, credenciales))
            {
                throw new InvalidOperationException("no se ha podido crear la cuenta de la demo.");
            }
        }

        var empresas = (await LlamarAsync(http, HttpMethod.Get, "/empresas"))!.AsArray();
        var empresa = empresas.Count > 0
            ? empresas[0]
            : await LlamarAsync(http, HttpMethod.Post, "/empresas", new JsonObject
            {
                ["razonSocial"] = "Bar de ejemplo", ["nif"] = "44112233G", ["calle"] = "Calle Mayor 8",
                ["codigoPostal"] = "41001", ["poblacion"] = "Sevilla", ["provincia"] = "Sevilla",
            });
        var seleccion = await LlamarAsync(http, HttpMethod.Post, $"/empresas/{Id(empresa)}/seleccionar");
        Autorizar(http, seleccion!["token"]!.GetValue<string>());

        var mesas = (await LlamarAsync(http, HttpMethod.Get, "/mesas"))!.AsArray();
        if (mesas.Count == 0)
        {
            await MontarBarAsync(http);
            mesas = (await LlamarAsync(http, HttpMethod.Get, "/mesas"))!.AsArray();
        }

        await VentasDeLaSemanaAsync(http);
        await ReservasDeHoyAsync(http, mesas);
    }

    /// <summary>Si los días anteriores no tienen ventas, pone unas de ejemplo para que el panel y los informes enseñen algo.</summary>
    private static async Task VentasDeLaSemanaAsync(HttpClient http)
    {
        static string Dia(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var hoy = DateTime.Today;
        var previas = await LlamarAsync(http, HttpMethod.Get, $"/informes/ventas?desde={Dia(hoy.AddDays(-6))}&hasta={Dia(hoy.AddDays(-1))}");
        if (previas!["tickets"]!.GetValue<int>() > 0)
        {
            return;
        }

        var productos = (await LlamarAsync(http, HttpMethod.Get, "/productos"))!.AsArray();
        int[] rondasPorDia = [18, 9, 6, 7, 8, 11, 16]; // de domingo a sábado
        for (var atras = 6; atras >= 0; atras--)
        {
            var fecha = hoy.AddDays(-atras);
            var rondas = atras == 0 ? 2 : rondasPorDia[(int)fecha.DayOfWeek];
            foreach (var (nombres, cantidades) in new[]
            {
                (new[] { "Caña", "Tortilla", "Croquetas" }, new[] { rondas * 2, (rondas + 1) / 2, (rondas + 2) / 3 }),
                (new[] { "Café", "Vino tinto", "Patatas bravas" }, new[] { rondas, (rondas + 1) / 2, (rondas + 3) / 4 }),
            })
            {
                var lineas = new JsonArray();
                for (var i = 0; i < nombres.Length; i++)
                {
                    // Puede que en la demo se haya cambiado la carta: se usa lo que quede de la de ejemplo.
                    if (productos.FirstOrDefault(p => p!["nombre"]!.GetValue<string>() == nombres[i]) is { } producto)
                    {
                        lineas.Add((JsonNode)new JsonObject { ["productoId"] = Id(producto), ["cantidad"] = cantidades[i] });
                    }
                }

                if (lineas.Count > 0)
                {
                    await LlamarAsync(http, HttpMethod.Post, "/tickets", new JsonObject { ["fechaEmision"] = Dia(fecha), ["lineas"] = lineas });
                }
            }
        }
    }

    private static async Task MontarBarAsync(HttpClient http)
    {
        var productos = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (categoria, zona, articulos) in Carta)
        {
            foreach (var (nombre, precio) in articulos)
            {
                var id = Id(await LlamarAsync(http, HttpMethod.Post, "/productos", new JsonObject
                {
                    ["nombre"] = nombre, ["precioUnitario"] = precio, ["precioCompra"] = Math.Round(precio * 0.35m, 2), ["codigoIva"] = "IVA10",
                    ["tipo"] = "Bien", ["unidad"] = "ud", ["categoria"] = categoria, ["controlarStock"] = false,
                }));
                productos[nombre] = id;
                await LlamarAsync(http, HttpMethod.Put, "/carta/zonas/" + id, new JsonObject { ["zona"] = zona });
            }
        }

        string? primera = null;
        foreach (var (zona, forma, nombres) in new[]
        {
            ("Salón", "Cuadrada", new[] { "Mesa 1", "Mesa 2", "Mesa 3", "Mesa 4" }),
            ("Terraza", "Redonda", new[] { "Terraza 1", "Terraza 2", "Terraza 3" }),
            ("Barra", "Rectangular", new[] { "Barra" }),
        })
        {
            foreach (var nombre in nombres)
            {
                var id = Id(await LlamarAsync(http, HttpMethod.Post, "/mesas", new JsonObject { ["nombre"] = nombre, ["zona"] = zona, ["capacidad"] = 4, ["forma"] = forma }));
                primera ??= id;
            }
        }

        foreach (var (nombre, desde, hasta) in new[] { ("Comida", "13:00", "16:00"), ("Cena", "20:00", "23:30") })
        {
            await LlamarAsync(http, HttpMethod.Post, "/turnos", new JsonObject { ["nombre"] = nombre, ["dias"] = 127, ["horaInicio"] = desde, ["horaFin"] = hasta, ["aforoComensales"] = 40 });
        }

        await LlamarAsync(http, HttpMethod.Put, "/carta/menu-dia", new JsonObject
        {
            ["precio"] = 12.50m, ["activo"] = true, ["incluye"] = "Pan, bebida y postre o café",
            ["secciones"] = new JsonArray(
                Seccion("Primeros", "Ensalada mixta", "Lentejas estofadas"),
                Seccion("Segundos", "Merluza a la plancha", "Secreto con patatas"),
                Seccion("Postres", "Flan casero", "Fruta del tiempo")),
        });

        var comanda = Id(await LlamarAsync(http, HttpMethod.Post, "/comandas", new JsonObject { ["mesaId"] = primera }));
        foreach (var (nombre, cantidad) in new[] { ("Caña", 2), ("Tortilla", 1), ("Croquetas", 1) })
        {
            await LlamarAsync(http, HttpMethod.Post, $"/comandas/{comanda}/lineas", new JsonObject { ["productoId"] = productos[nombre], ["cantidad"] = cantidad });
        }
    }

    /// <summary>Cada día que se abre la demo, la agenda tiene reservas para hoy.</summary>
    private static async Task ReservasDeHoyAsync(HttpClient http, JsonArray mesas)
    {
        var hoy = DateTime.Today;
        var reservas = (await LlamarAsync(http, HttpMethod.Get, "/reservas"))!.AsArray();
        if (reservas.Any(r => DateTimeOffset.Parse(r!["fechaHora"]!.GetValue<string>(), CultureInfo.InvariantCulture).LocalDateTime.Date == hoy))
        {
            return;
        }

        var terraza = mesas.FirstOrDefault(m => m!["nombre"]!.GetValue<string>() == "Terraza 1")?["id"]?.GetValue<string>();
        foreach (var (nombre, telefono, hora, personas, mesa, nota) in new[]
        {
            ("Familia López", "600555666", 14.5, 6, null, "Menú del día"),
            ("Ana García", "600111222", 21.0, 4, terraza, "Cumpleaños"),
            ("Carlos Ruiz", "600333444", 21.5, 2, (string?)null, (string?)null),
        })
        {
            var cuando = new DateTimeOffset(hoy.AddHours(hora)).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            try
            {
                await LlamarAsync(http, HttpMethod.Post, "/reservas", new JsonObject
                {
                    ["nombreCliente"] = nombre, ["telefono"] = telefono, ["fechaHora"] = cuando, ["duracionMinutos"] = 90,
                    ["comensales"] = personas, ["mesaId"] = mesa, ["notas"] = nota,
                });
            }
            catch (InvalidOperationException)
            {
                // Si han cambiado los turnos o las mesas de la demo, la reserva puede no caber: no es un fallo.
            }
        }
    }

    private static JsonObject Seccion(string titulo, params string[] platos) =>
        new() { ["titulo"] = titulo, ["platos"] = new JsonArray(platos.Select(p => (JsonNode?)JsonValue.Create(p)).ToArray()) };

    private static async Task<bool> EntrarAsync(HttpClient http, JsonObject credenciales)
    {
        using var contenido = Cuerpo(credenciales);
        using var r = await http.PostAsync(new Uri("/auth/login", UriKind.Relative), contenido);
        if (!r.IsSuccessStatusCode)
        {
            return false;
        }

        Autorizar(http, JsonNode.Parse(await r.Content.ReadAsStringAsync())!["token"]!.GetValue<string>());
        return true;
    }

    private static void Autorizar(HttpClient http, string token) =>
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static string Id(JsonNode? nodo) => nodo!["id"]!.GetValue<string>();

    private static StringContent Cuerpo(JsonObject datos) => new(datos.ToJsonString(), Encoding.UTF8, "application/json");

    private static async Task<JsonNode?> LlamarAsync(HttpClient http, HttpMethod metodo, string ruta, JsonObject? datos = null)
    {
        using var peticion = new HttpRequestMessage(metodo, new Uri(ruta, UriKind.Relative)) { Content = datos is null ? null : Cuerpo(datos) };
        using var r = await http.SendAsync(peticion);
        var texto = await r.Content.ReadAsStringAsync();
        if (!r.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"{metodo} {ruta} → {(int)r.StatusCode} {texto}"));
        }

        return string.IsNullOrWhiteSpace(texto) ? null : JsonNode.Parse(texto);
    }
}
