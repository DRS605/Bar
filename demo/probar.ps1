# Prueba la demo en un Windows real: la abre, comprueba lo principal, la corta a la fuerza y la vuelve a abrir.
param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference = "Stop"
$raiz = Join-Path $env:ProgramData "BarQueryDemo"
$salida = Join-Path $env:TEMP "demo.txt"

function Abrir {
    Remove-Item $salida -ErrorAction SilentlyContinue
    $reloj = [Diagnostics.Stopwatch]::StartNew()
    $p = Start-Process $Exe "--sin-navegador" -PassThru -WindowStyle Hidden -RedirectStandardOutput $salida
    while ($reloj.Elapsed.TotalSeconds -lt 150) {
        $t = Get-Content $salida -Raw -Encoding utf8 -ErrorAction SilentlyContinue
        if ($t -match "(http://\S+)") { Write-Host "::notice::Lista en $([int]$reloj.Elapsed.TotalSeconds) s"; return @{ Proceso = $p; Url = $Matches[1] } }
        if ($p.HasExited) { break }
        Start-Sleep -Milliseconds 500
    }
    Get-Content (Join-Path $raiz "registros\*.log") -Tail 25 -ErrorAction SilentlyContinue | Out-Host
    $ultimo = (Get-Content (Join-Path $raiz "registros\*.log") -Tail 4 -ErrorAction SilentlyContinue) -join " | "
    throw "La demo no arranca: $t $ultimo"
}

function Entrar($url) {
    $login = Invoke-RestMethod "$url/auth/login" -Method Post -ContentType "application/json" -Body '{"email":"demo@barquery.local","contrasena":"Demo1234"}'
    $c = @{ Authorization = "Bearer $($login.token)" }
    $empresa = (Invoke-RestMethod "$url/empresas" -Headers $c)[0].id
    $c.Authorization = "Bearer " + (Invoke-RestMethod "$url/empresas/$empresa/seleccionar" -Method Post -Headers $c).token
    return @{ Cabecera = $c; Empresa = $empresa }
}

function Comprobar($texto, $valor, $esperado) {
    if ("$valor" -ne "$esperado") { throw "${texto}: se esperaba «$esperado» y hay «$valor»" }
    Write-Host "::notice::OK $texto ($valor)"
}

try {
    $d = Abrir; $u = $d.Url; $s = Entrar $u; $c = $s.Cabecera
    $mesas = Invoke-RestMethod "$u/mesas" -Headers $c
    Comprobar "mesas" $mesas.Count 8
    Comprobar "reservas de hoy" (Invoke-RestMethod "$u/reservas" -Headers $c).Count 3
    $hoy = Get-Date
    $semana = Invoke-RestMethod "$u/informes/ventas?desde=$($hoy.AddDays(-6).ToString('yyyy-MM-dd'))&hasta=$($hoy.ToString('yyyy-MM-dd'))" -Headers $c
    Comprobar "días con ventas de ejemplo" @($semana.porDiaSemana | Where-Object importe -gt 0).Count 7
    $carta = Invoke-RestMethod "$u/carta/$($s.Empresa)/datos?idioma=es"
    Comprobar "menú del día en la carta pública" $carta.menuDia.precio 12.5
    $comanda = Invoke-RestMethod "$u/comandas" -Headers $c -Method Post -ContentType "application/json" -Body (@{ mesaId = ($mesas | Where-Object nombre -eq "Mesa 2").id } | ConvertTo-Json)
    $caña = ((Invoke-RestMethod "$u/productos" -Headers $c) | Where-Object nombre -eq "Caña").id
    Invoke-RestMethod "$u/comandas/$($comanda.id)/lineas" -Headers $c -Method Post -ContentType "application/json" -Body (@{ productoId = $caña; cantidad = 2 } | ConvertTo-Json) | Out-Null
    $ticket = Invoke-RestMethod "$u/comandas/$($comanda.id)/cobrar" -Headers $c -Method Post -ContentType "application/json" -Body '{"metodo":"Efectivo"}'
    Comprobar "cobro de dos cañas" $ticket.total 3
    Invoke-WebRequest "$u/facturas/$($ticket.facturaId)/pdf" -Headers $c -OutFile "$env:TEMP\t.pdf"
    Comprobar "ticket en PDF" ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes("$env:TEMP\t.pdf")[0..3])) "%PDF"

    # Un camarero empareja su móvil con el QR: toma comandas, pero no ve las ventas; al quitarlo, deja de entrar.
    $qr = Invoke-RestMethod "$u/dispositivos/codigo" -Headers $c -Method Post
    Comprobar "el QR de emparejado no lleva a localhost" ($qr.url -notmatch "localhost|127\.") $true
    $movil = Invoke-RestMethod "$u/dispositivos/emparejar" -Method Post -ContentType "application/json" -Body (@{ codigo = $qr.url.Split("=")[1]; nombre = "Lucia" } | ConvertTo-Json)
    $m = @{ Authorization = "Bearer $($movil.sesion.token)" }
    Comprobar "el camarero ve las mesas" (Invoke-RestMethod "$u/mesas" -Headers $m).Count 8
    Comprobar "el camarero no ve las ventas" (Invoke-WebRequest "$u/informes/dashboard" -Headers $m -SkipHttpErrorCheck).StatusCode 403
    Invoke-RestMethod "$u/dispositivos/$($movil.sesion.dispositivoId)/revocar" -Headers $c -Method Post | Out-Null
    Comprobar "el móvil quitado no entra" (Invoke-WebRequest "$u/mesas" -Headers $m -SkipHttpErrorCheck).StatusCode 401

    # Impresora instalada en Windows (como una USB), que escribe en un fichero lo que le llega: cola de impresión real.
    Start-Service Spooler
    $papel = "C:\papel.bin"
    Add-PrinterDriver -Name "Generic / Text Only"
    Add-PrinterPort -Name $papel
    Add-Printer -Name "Tickets de prueba ñ" -DriverName "Generic / Text Only" -PortName $papel
    $inst = Invoke-RestMethod "$u/impresora/instaladas" -Headers $c
    Comprobar "la impresora instalada sale en la lista" ($inst.nombres -contains "Tickets de prueba ñ") $true
    Comprobar "las virtuales no salen" @($inst.nombres | Where-Object { $_ -like "Microsoft*" }).Count 0
    $ajuste = @{ nombreWindows = "Tickets de prueba ñ"; abrirCajon = $true } | ConvertTo-Json
    Invoke-RestMethod "$u/impresora" -Headers $c -Method Put -ContentType "application/json; charset=utf-8" -Body $ajuste | Out-Null
    Invoke-RestMethod "$u/facturas/$($ticket.facturaId)/imprimir?cajon=true" -Headers $c -Method Post | Out-Null
    Invoke-WebRequest "$u/facturas/$($ticket.facturaId)/ticket.escpos" -Headers $c -OutFile "$env:TEMP\t.escpos"
    $esperado = "1B700032FA1B700132FA" + [Convert]::ToHexString([IO.File]::ReadAllBytes("$env:TEMP\t.escpos"))
    $llega = ""
    for ($i = 0; $i -lt 40 -and $llega.Length -lt $esperado.Length; $i++) {
        Start-Sleep -Milliseconds 500
        try { $llega = [Convert]::ToHexString([IO.File]::ReadAllBytes($papel)) } catch { $llega = "" }
    }
    Comprobar "cajón y ticket llegan a la impresora sin cambios" ($llega -eq $esperado) $true
    Remove-Printer -Name "Tickets de prueba ñ"
    Comprobar "impresora desinstalada" (Invoke-WebRequest "$u/facturas/$($ticket.facturaId)/imprimir" -Headers $c -Method Post -SkipHttpErrorCheck).StatusCode 409

    # Como si se apagara el equipo de golpe: debe volver a abrirse sin perder nada.
    Stop-Process $d.Proceso -Force; Start-Sleep 2
    $d = Abrir; $s = Entrar $d.Url
    Comprobar "reservas tras reabrir" (Invoke-RestMethod "$($d.Url)/reservas" -Headers $s.Cabecera).Count 3
    Comprobar "procesos de la aplicación" @(Get-Process AlxorCore.Api).Count 1
}
catch {
    Write-Host "::error::$(("$_" -replace '\s+', ' '))"
    exit 1
}
finally {
    Get-Process BarQueryDemo, AlxorCore.Api, postgres -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "*BarQueryDemo*" } | Stop-Process -Force
}
