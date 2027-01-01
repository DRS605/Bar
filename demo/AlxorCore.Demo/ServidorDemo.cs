using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace AlxorCore.Demo;

/// <summary>Extrae, arranca y detiene la base de datos y la aplicación de la demo.</summary>
internal sealed class ServidorDemo : IAsyncDisposable
{
    // En Windows se usa ProgramData porque su ruta nunca lleva acentos (PostgreSQL falla con «C:\Users\José»).
    private static readonly string Raiz = Path.Combine(
        Environment.GetFolderPath(OperatingSystem.IsWindows()
            ? Environment.SpecialFolder.CommonApplicationData
            : Environment.SpecialFolder.LocalApplicationData),
        "BarQueryDemo");

    private static readonly string Programa = Path.Combine(Raiz, "programa-" + typeof(ServidorDemo).Module.ModuleVersionId.ToString("N")[..8]);
    private static readonly string Datos = Path.Combine(Raiz, "datos");
    private static readonly string Ext = OperatingSystem.IsWindows() ? ".exe" : string.Empty;

    private readonly TaskCompletionSource _caida = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Process? _api;
    private bool _baseEnMarcha;
    private bool _cerrando;

    public static string CarpetaRegistros => Path.Combine(Raiz, "registros");

    public string Direccion { get; private set; } = string.Empty;

    /// <summary>Termina si la aplicación se cierra sola.</summary>
    public Task Caida => _caida.Task;

    public static void BorrarDatos()
    {
        if (Directory.Exists(Datos))
        {
            Directory.Delete(Datos, recursive: true);
        }
    }

    public async Task ArrancarAsync(Task cancelacion)
    {
        Directory.CreateDirectory(CarpetaRegistros);
        CerrarRestos();
        ExtraerPrograma();
        Comprobar(cancelacion);

        var clave = await PrepararBaseAsync();
        var puertoBase = PuertoLibre(0);
        Console.WriteLine("  Arrancando la base de datos…");
        await PgAsync("pg_ctl", "start", "-w", "-t", "60", "-D", Datos, "-l", Path.Combine(CarpetaRegistros, "base.log"),
            "-o", string.Create(CultureInfo.InvariantCulture, $"-p {puertoBase}"));
        _baseEnMarcha = true;
        Comprobar(cancelacion);

        Console.WriteLine("  Arrancando la aplicación…");
        var puerto = PuertoLibre(3400);
        ArrancarApi(puerto, string.Create(CultureInfo.InvariantCulture,
            $"Host=127.0.0.1;Port={puertoBase};Database=alxor;Username=postgres;Password={clave}"), clave);

        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false })
        {
            BaseAddress = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{puerto}")),
            Timeout = TimeSpan.FromSeconds(30),
        };
        await EsperarAsync(http, cancelacion);
        await DatosEjemplo.PrepararAsync(http);

        // Con la IP de la red local, los QR de las mesas funcionan desde el móvil.
        Direccion = string.Create(CultureInfo.InvariantCulture, $"http://{IpLocal()}:{puerto}");
    }

    public static void AbrirNavegador(string direccion)
    {
        try
        {
            Process.Start(new ProcessStartInfo(direccion) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Console.WriteLine("  Abre tú esa dirección en el navegador.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cerrando = true;
        if (_api is not null)
        {
            if (!_api.HasExited)
            {
                _api.Kill(entireProcessTree: true);
                await _api.WaitForExitAsync();
            }

            _api.Dispose();
            _api = null;
        }

        if (_baseEnMarcha)
        {
            _baseEnMarcha = false;
            await PgAsync("pg_ctl", "stop", "-m", "fast", "-w", "-t", "10", "-D", Datos);
        }
    }

    private static void Comprobar(Task cancelacion)
    {
        if (cancelacion.IsCompleted)
        {
            throw new OperationCanceledException();
        }
    }

    /// <summary>Si la última vez se cerró a la fuerza, pueden quedar procesos de la demo en marcha.</summary>
    private static void CerrarRestos()
    {
        foreach (var proceso in Process.GetProcessesByName("AlxorCore.Api").Concat(Process.GetProcessesByName("postgres")))
        {
            using (proceso)
            {
                try
                {
                    if (proceso.MainModule?.FileName.StartsWith(Raiz, StringComparison.OrdinalIgnoreCase) == true)
                    {
                        proceso.Kill();
                        proceso.WaitForExit(5000);
                    }
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // Ya ha terminado, o es de otro programa y no tenemos permiso para mirarlo.
                }
            }
        }
    }

    private static void ExtraerPrograma()
    {
        var listo = Path.Combine(Programa, "listo");
        if (File.Exists(listo))
        {
            return;
        }

        Console.WriteLine("  Preparando la demo (solo la primera vez, puede tardar un minuto)…");
        foreach (var anterior in Directory.GetDirectories(Raiz, "programa-*"))
        {
            Directory.Delete(anterior, recursive: true);
        }

        using var contenido = typeof(ServidorDemo).Assembly.GetManifestResourceStream("contenido.zip")
            ?? throw new InvalidOperationException("El ejecutable está incompleto: constrúyelo con demo/construir.sh.");
        ZipFile.ExtractToDirectory(contenido, Programa);
        if (!OperatingSystem.IsWindows())
        {
            foreach (var f in Directory.GetFiles(Path.Combine(Programa, "pgsql", "bin")).Append(Path.Combine(Programa, "app", "AlxorCore.Api")))
            {
                File.SetUnixFileMode(f, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        File.WriteAllText(listo, string.Empty);
    }

    /// <summary>Crea la base de datos la primera vez y devuelve su contraseña.</summary>
    private static async Task<string> PrepararBaseAsync()
    {
        var ficheroClave = Path.Combine(Datos, "clave-demo");
        if (File.Exists(ficheroClave))
        {
            return await File.ReadAllTextAsync(ficheroClave);
        }

        BorrarDatos(); // Una preparación interrumpida no sirve.
        Console.WriteLine("  Creando la base de datos…");
        var clave = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var temporal = Path.Combine(Raiz, "clave.tmp");
        await File.WriteAllTextAsync(temporal, clave);
        try
        {
            await PgAsync("initdb", "-D", Datos, "-U", "postgres", "-E", "UTF8", "--locale=C", "-A", "scram-sha-256", "--pwfile", temporal);
        }
        finally
        {
            File.Delete(temporal);
        }

        await File.AppendAllTextAsync(Path.Combine(Datos, "postgresql.conf"),
            "\nlisten_addresses = '127.0.0.1'\nunix_socket_directories = ''\nlog_timezone = 'UTC'\ntimezone = 'UTC'\n");
        await File.WriteAllTextAsync(ficheroClave, clave);
        return clave;
    }

    private void ArrancarApi(int puerto, string conexion, string clave)
    {
        var carpeta = Path.Combine(Programa, "app");
        var info = new ProcessStartInfo(Path.Combine(carpeta, "AlxorCore.Api" + Ext))
        {
            WorkingDirectory = carpeta,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        info.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        info.Environment["ASPNETCORE_URLS"] = string.Create(CultureInfo.InvariantCulture, $"http://0.0.0.0:{puerto}");
        info.Environment["AplicarMigraciones"] = "true";
        info.Environment["ConnectionStrings__AlxorCore"] = conexion;
        info.Environment["Jwt__ClaveSecreta"] = "demo-" + clave;
        info.Environment["Jwt__MinutosExpiracion"] = "1440";
        info.Environment["Impresora__ConfigurableEnAjustes"] = "true";

        var registro = TextWriter.Synchronized(new StreamWriter(Path.Combine(CarpetaRegistros, "aplicacion.log")) { AutoFlush = true });
        _api = new Process { StartInfo = info, EnableRaisingEvents = true };
        _api.OutputDataReceived += (_, e) => registro.WriteLine(e.Data);
        _api.ErrorDataReceived += (_, e) => registro.WriteLine(e.Data);
        _api.Exited += (_, _) =>
        {
            if (!_cerrando)
            {
                _caida.TrySetResult();
            }
        };
        _api.Start();
        _api.BeginOutputReadLine();
        _api.BeginErrorReadLine();
    }

    private async Task EsperarAsync(HttpClient http, Task cancelacion)
    {
        for (var i = 0; i < 240; i++)
        {
            Comprobar(cancelacion);
            if (_caida.Task.IsCompleted)
            {
                throw new InvalidOperationException("la aplicación no ha arrancado.");
            }

            try
            {
                using var r = await http.GetAsync(new Uri("/salud", UriKind.Relative));
                if (r.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // Aún no escucha.
            }

            await Task.Delay(500);
        }

        throw new TimeoutException("la aplicación tarda demasiado en responder.");
    }

    private static async Task PgAsync(string programa, params string[] argumentos)
    {
        var codigo = await PgCodigoAsync(programa, argumentos);
        if (codigo != 0)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"la base de datos ha fallado ({programa}, código {codigo})."));
        }
    }

    private static async Task<int> PgCodigoAsync(string programa, params string[] argumentos)
    {
        // Sin ventana y sin redirigir la salida: el servidor heredaría la tubería y pg_ctl no terminaría nunca.
        var info = new ProcessStartInfo(Path.Combine(Programa, "pgsql", "bin", programa + Ext)) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in argumentos)
        {
            info.ArgumentList.Add(a);
        }

        // initdb no deja nada en marcha, así que su salida sí se puede guardar.
        var guardar = programa == "initdb";
        info.RedirectStandardOutput = info.RedirectStandardError = guardar;
        using var p = Process.Start(info) ?? throw new InvalidOperationException("no se ha podido ejecutar " + programa + ".");
        if (guardar)
        {
            var salida = p.StandardOutput.ReadToEndAsync();
            var errores = p.StandardError.ReadToEndAsync();
            await File.WriteAllTextAsync(Path.Combine(CarpetaRegistros, "crear-base.log"), await salida + await errores);
        }

        await p.WaitForExitAsync();
        return p.ExitCode;
    }

    /// <summary>El puerto preferido si está libre; si no, uno cualquiera.</summary>
    private static int PuertoLibre(int preferido)
    {
        foreach (var puerto in new[] { preferido, 0 })
        {
            using var escucha = new TcpListener(IPAddress.Any, puerto);
            try
            {
                escucha.Start();
                return ((IPEndPoint)escucha.LocalEndpoint).Port;
            }
            catch (SocketException)
            {
                // Ocupado.
            }
        }

        throw new InvalidOperationException("no hay puertos libres.");
    }

    private static string IpLocal()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(i => i.OperationalStatus == OperationalStatus.Up && i.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .Select(i => i.GetIPProperties())
                .Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                .SelectMany(p => p.UnicastAddresses)
                .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "localhost";
        }
        catch (NetworkInformationException)
        {
            return "localhost";
        }
    }
}
