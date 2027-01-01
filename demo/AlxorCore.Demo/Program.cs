using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using AlxorCore.Demo;

try
{
    Console.OutputEncoding = Encoding.UTF8;
}
catch (IOException)
{
    // Sin ventana de consola (salida redirigida): no hay nada que configurar.
}

Console.WriteLine();
Console.WriteLine("  BAR QUERY · DEMO");
Console.WriteLine("  ----------------");

using var unica = new Mutex(true, "BarQueryDemo", out var soyLaUnica);
if (!soyLaUnica)
{
    Console.WriteLine("  La demo ya está abierta en otra ventana.");
    await Task.Delay(3000);
    return 0;
}

await using var servidor = new ServidorDemo();
var fin = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var cerrado = new ManualResetEventSlim();

// Cerrar la ventana también tiene que apagar la base de datos limpiamente.
void AlCerrar(PosixSignalContext contexto)
{
    contexto.Cancel = true;
    fin.TrySetResult();
    cerrado.Wait(TimeSpan.FromSeconds(4));
}

using var s1 = PosixSignalRegistration.Create(PosixSignal.SIGINT, AlCerrar);
using var s2 = PosixSignalRegistration.Create(PosixSignal.SIGTERM, AlCerrar);
using var s3 = PosixSignalRegistration.Create(PosixSignal.SIGHUP, AlCerrar);

var codigo = 0;
try
{
    if (args.Contains("--reiniciar"))
    {
        ServidorDemo.BorrarDatos();
    }

    await servidor.ArrancarAsync(fin.Task);

    Console.WriteLine();
    Console.WriteLine("  Lista. Se abre en el navegador:");
    Console.WriteLine($"     {servidor.Direccion}");
    Console.WriteLine($"     Usuario:     {DatosEjemplo.Correo}");
    Console.WriteLine($"     Contraseña:  {DatosEjemplo.Contrasena}");
    Console.WriteLine();
    Console.WriteLine("  Desde un móvil en la misma wifi puedes abrir esa dirección o escanear el QR de una mesa.");
    Console.WriteLine("  Si Windows pregunta por el cortafuegos, permite el acceso en redes privadas.");
    Console.WriteLine();
    Console.WriteLine("  Deja esta ventana abierta. Para terminar, ciérrala.");

    if (!args.Contains("--sin-navegador"))
    {
        ServidorDemo.AbrirNavegador(servidor.Direccion);
    }

    await Task.WhenAny(fin.Task, servidor.Caida);
    if (!fin.Task.IsCompleted)
    {
        throw new InvalidOperationException("La aplicación se ha cerrado de forma inesperada.");
    }
}
catch (OperationCanceledException)
{
    // Se ha cerrado la ventana mientras arrancaba.
}
#pragma warning disable CA1031 // Último recurso: se muestra el fallo en lugar de cerrar la ventana de golpe.
catch (Exception ex)
#pragma warning restore CA1031
{
    codigo = 1;
    Console.WriteLine();
    Console.WriteLine("  No se ha podido arrancar: " + ex.Message);
    Console.WriteLine($"  El detalle está en {ServidorDemo.CarpetaRegistros}");
    if (!Console.IsInputRedirected)
    {
        Console.WriteLine("  Pulsa Intro para cerrar.");
        Console.ReadLine();
    }
}

Console.WriteLine("  Cerrando…");
await servidor.DisposeAsync();
cerrado.Set();
return codigo;
