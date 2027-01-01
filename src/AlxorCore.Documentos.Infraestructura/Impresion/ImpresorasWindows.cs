using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using Microsoft.Extensions.Logging;

namespace AlxorCore.Documentos.Infraestructura.Impresion;

/// <summary>
/// Impresoras instaladas en el Windows donde corre el programa. Los tickets van por la cola de impresión en modo
/// <b>RAW</b>: el controlador no los toca, así que vale el de la marca o el genérico «Generic / Text Only».
/// </summary>
internal sealed class ImpresorasWindows : IImpresorasInstaladas
{
    private static readonly string[] Virtuales = { "Microsoft Print to PDF", "Microsoft XPS Document Writer", "Fax", "OneNote" };

    private readonly ILogger<ImpresorasWindows> _log;

    public ImpresorasWindows(ILogger<ImpresorasWindows> log) => _log = log;

    public bool Disponible => OperatingSystem.IsWindows();

    public IReadOnlyList<string> Listar()
    {
        if (!OperatingSystem.IsWindows())
        {
            return Array.Empty<string>();
        }

        try
        {
            return Cola.Listar().Where(n => !Virtuales.Any(v => n.StartsWith(v, StringComparison.OrdinalIgnoreCase)))
                .Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (Win32Exception ex)
        {
            _log.LogWarning(ex, "Windows no da la lista de impresoras.");
            return Array.Empty<string>();
        }
    }

    public async Task<Resultado> EnviarAsync(string nombre, byte[] datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        if (!OperatingSystem.IsWindows())
        {
            return Resultado.Fallo(Error.Conflicto("impresora.error", "Las impresoras USB solo funcionan con el programa instalado en Windows."));
        }

        try
        {
            // La cola es bloqueante: fuera del hilo de la petición.
            var aviso = await Task.Run(() => OperatingSystem.IsWindows() ? Cola.Enviar(nombre, datos) : null, ct).ConfigureAwait(false);
            if (aviso is not null)
            {
                return Resultado.Fallo(Error.Conflicto("impresora.error", $"La impresora «{nombre}» {aviso}"));
            }
        }
        catch (Win32Exception ex)
        {
            _log.LogWarning(ex, "Windows no ha podido imprimir en {Impresora}.", nombre);
            return Resultado.Fallo(Error.Conflicto("impresora.error",
                $"Windows no ha podido imprimir en «{nombre}». Mira que siga instalada, conectada y encendida."));
        }

        _log.LogInformation("Enviados {Bytes} bytes a la impresora {Impresora}.", datos.Length, nombre);
        return Resultado.Ok();
    }

    /// <summary>Cola de impresión de Windows (winspool).</summary>
    [SupportedOSPlatform("windows")]
    private static class Cola
    {
        private const int LocalesYConectadas = 0x2 | 0x4;
        private const int SinConexion = 0x400;      // atributo: USB desenchufada o apagada
        private const int EstadoSinConexion = 0x80, EstadoSinPapel = 0x10, EstadoTapaAbierta = 0x400000;

        public static List<string> Listar()
        {
            _ = EnumPrintersW(LocalesYConectadas, null, 4, IntPtr.Zero, 0, out var tamano, out _);
            var nombres = new List<string>();
            if (tamano == 0)
            {
                return nombres;
            }

            var memoria = Marshal.AllocHGlobal(tamano);
            try
            {
                Exigir(EnumPrintersW(LocalesYConectadas, null, 4, memoria, tamano, out _, out var cuantas));
                var salto = Marshal.SizeOf<Info4>();
                for (var i = 0; i < cuantas; i++)
                {
                    if (Marshal.PtrToStringUni(Marshal.PtrToStructure<Info4>(memoria + (i * salto)).Nombre) is { Length: > 0 } nombre)
                    {
                        nombres.Add(nombre);
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(memoria);
            }

            return nombres;
        }

        /// <summary>Nulo si ha entrado en la cola; si no, por qué no se ha enviado.</summary>
        public static string? Enviar(string nombre, byte[] datos)
        {
            Exigir(OpenPrinterW(nombre, out var impresora, IntPtr.Zero));
            try
            {
                // Con la impresora apagada, Windows guardaría el trabajo y abriría el cajón al encenderla: mejor no mandarlo.
                if (Problema(impresora) is { } problema)
                {
                    return problema;
                }

                var documento = new Documento { Nombre = "BarQuery", Tipo = "RAW" };
                Exigir(StartDocPrinterW(impresora, 1, ref documento) != 0);
                try
                {
                    Exigir(StartPagePrinter(impresora));
                    Exigir(WritePrinter(impresora, datos, datos.Length, out var escritos) && escritos == datos.Length);
                    Exigir(EndPagePrinter(impresora));
                }
                finally
                {
                    _ = EndDocPrinter(impresora);
                }

                return null;
            }
            finally
            {
                _ = ClosePrinter(impresora);
            }
        }

        private static string? Problema(IntPtr impresora)
        {
            _ = GetPrinterW(impresora, 2, IntPtr.Zero, 0, out var tamano);
            if (tamano == 0)
            {
                return null;
            }

            var memoria = Marshal.AllocHGlobal(tamano);
            try
            {
                if (!GetPrinterW(impresora, 2, memoria, tamano, out _))
                {
                    return null;   // sin estado, se intenta igual
                }

                // PRINTER_INFO_2: trece punteros y después enteros; los atributos son el primero y el estado el sexto.
                var atributos = Marshal.ReadInt32(memoria, 13 * IntPtr.Size);
                var estado = Marshal.ReadInt32(memoria, (13 * IntPtr.Size) + 20);
                return (atributos & SinConexion) != 0 || (estado & EstadoSinConexion) != 0 ? "está apagada o desconectada."
                    : (estado & EstadoSinPapel) != 0 ? "no tiene papel."
                    : (estado & EstadoTapaAbierta) != 0 ? "tiene la tapa abierta."
                    : null;
            }
            finally
            {
                Marshal.FreeHGlobal(memoria);
            }
        }

        private static void Exigir(bool bien)
        {
            if (!bien)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Info4
        {
            public IntPtr Nombre;
            public IntPtr Servidor;
            public int Atributos;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Documento
        {
            public string Nombre;
            public string? Fichero;
            public string Tipo;
        }

        [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern bool EnumPrintersW(int tipos, string? servidor, int nivel, IntPtr memoria, int tamano, out int necesario, out int cuantas);

        [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern bool OpenPrinterW(string nombre, out IntPtr impresora, IntPtr opciones);

        [DllImport("winspool.drv", SetLastError = true, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern bool GetPrinterW(IntPtr impresora, int nivel, IntPtr memoria, int tamano, out int necesario);

        [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int StartDocPrinterW(IntPtr impresora, int nivel, ref Documento documento);

        [DllImport("winspool.drv", SetLastError = true, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern bool StartPagePrinter(IntPtr impresora);

        [DllImport("winspool.drv", SetLastError = true, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern bool WritePrinter(IntPtr impresora, byte[] datos, int cuantos, out int escritos);

        [DllImport("winspool.drv", SetLastError = true, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern bool EndPagePrinter(IntPtr impresora);

        [DllImport("winspool.drv", SetLastError = true, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern bool EndDocPrinter(IntPtr impresora);

        [DllImport("winspool.drv", SetLastError = true, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern bool ClosePrinter(IntPtr impresora);
    }
}
