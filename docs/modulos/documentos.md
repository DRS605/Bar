# Módulo Documentos

Generación del **PDF** de facturas y **envío por correo**. No tiene persistencia propia: compone la
factura (Facturación) y los datos del emisor (Organización).

## PDF

`GET /facturas/{id}/pdf` devuelve el PDF de la factura (cabecera con la empresa emisora, datos del
cliente, líneas, base/IVA/IRPF y total). Se genera con **QuestPDF** (licencia Community). El importe
se formatea en español (coma decimal) sin depender de la cultura instalada.

## Correo

`POST /facturas/{id}/enviar` con `{ "email": "..." }` envía la factura con el PDF adjunto. El envío
va por **SMTP real** (`ServicioCorreoSmtp`) en cuanto se configura un servidor en la sección `Correo`
(compartida con el correo de cuenta de Identidad: `Host`, `Puerto`, `UsarStartTls`, `Usuario`, `Clave`,
`Remitente`, `RemitenteNombre`); si la sección está vacía, se usa el **stub** que registra en el log.
En ambos casos el puerto `IServicioCorreo` no cambia. El tipo de contenido del adjunto se deduce de su
extensión (`.pdf` → `application/pdf`, `.ics` → `text/calendar`).

## Ticket para impresora térmica (ESC/POS)

`GeneradorTicketEscPos` compone el ticket de una factura en **ESC/POS**, el lenguaje de las impresoras
térmicas de barra (papel de **80 mm**, 48 columnas, o de **58 mm**, 32): cabecera del local, líneas, base/IVA, **total**
destacado, pie y corte de papel. El texto usa la página de códigos **858** (Europa occidental, con «€»)
y así se lo indica a la impresora (`ESC t 19`).

Cuando la factura tiene **huella VeriFactu** y la **remisión a la AEAT está configurada** (sección
`VeriFactu` activa y con certificado), el ticket imprime además la leyenda **«VERI\*FACTU»**, el
**QR de cotejo** de la AEAT (misma URL que el PDF) y el inicio de la huella —requisito del ticket que se
entrega al cliente—. El QR se **rasteriza** con `QrEscPos` a una imagen `GS v 0`, compatible con
cualquier térmica (no depende del soporte nativo de QR de la impresora).

- `GET /facturas/{id}/ticket.escpos` descarga los bytes ESC/POS (para enviarlos a mano a una impresora
  de red o por USB).
- `POST /facturas/{id}/imprimir?ticket=&cajon=` los envía a la **impresora del local**
  (`ImpresoraTicketsLocal`): por TCP RAW/JetDirect si va en red, o por la cola de impresión si está en Windows. `ticket` (sí por defecto) saca el papel; `cajon` (no por defecto) abre antes el
  cajón **si el local lo tiene activado**. Sin impresora responde `impresora.no_configurada` (400); si está
  apagada o no contesta, `impresora.error` (409).

### De dónde sale la impresora

1. La que el local pone en **Ajustes → «Impresora y cajón»** (`organizacion.impresora`): **USB** (instalada en el
   Windows donde corre el programa) o **red** (dirección y puerto),
   abrir el cajón al cobrar en efectivo, sacar siempre el ticket en la barra y sacar las comandas en papel.
   En red solo se admiten direcciones IPv4 locales; por USB, solo nombres de la lista de instaladas.
2. Si no hay, la de la sección `Impresora` (`Host`, `Puerto`, `AbrirCajon`, `ImprimirAlCobrar`,
   `ImprimirComandas`), única por servidor: no la uses en un servidor compartido por varios bares.

El punto 1 solo funciona con **`Impresora__ConfigurableEnAjustes=true`**, que viene activado en la demo de Windows
y en `docker-compose.override.yml`. **No lo actives en un servidor compartido**: un cliente podría usarlo para
conectar con equipos de la red del servidor. En la nube, guardar la impresora responde 403 y se ignora la guardada.

### USB: la cola de impresión de Windows

`ImpresorasWindows` usa `winspool` con trabajos **RAW**: el controlador no toca los bytes, así que vale el de la marca o
el genérico «Generic / Text Only», y no sale ninguna ventana. Antes de mandar nada mira el estado: con la impresora
apagada, sin papel o con la tapa abierta avisa y **no lo deja en cola**, para que el cajón no se abra solo al encenderla.
Solo ve lo que Windows informe; algunos controladores USB no dan esos estados.
Solo funciona con el programa ejecutándose en Windows: ni en Docker ni en Linux.
Los controladores de tipo 4 (XPS) pueden rechazar los trabajos RAW; si la prueba no sale, instala el de la marca o el genérico.

### Ancho del papel

Se elige en Ajustes (`PapelEstrecho`) y vale para el ticket, la cuenta, la comanda y la prueba. Los textos largos siguen en la
línea siguiente, sin cortarse. En 58 mm el papel avanza un poco más al final, porque muchas de esas impresoras no cortan.
Al imprimir **desde el navegador** el ticket sigue siendo de 80 mm.

`TextoEscPos` quita los caracteres de control de todo lo que se imprime: la nota de un pedido la escribe un cliente desde la
carta QR y no debe poder dar órdenes a la impresora (por ejemplo, abrir el cajón).

### Cajón del dinero

El cajón va enchufado a la impresora y se abre con el impulso ESC/POS `ESC p` (se manda a los dos contactos
posibles, porque depende del cable). Se abre al cobrar en **efectivo** o en mixto, en la barra, en la mesa y en la
cuenta repartida, se saque ticket o no. También hay un botón **«Abrir cajón»** en la caja para dar cambio
(permiso `cobro.registrar`, así que el camarero no lo tiene); la petición queda en la auditoría.

La venta ya está hecha cuando se imprime: si la impresora falla, la app solo avisa.

### Imprimir desde el navegador

Si el servidor no alcanza la impresora (en la nube, o si no se ha puesto ninguna en Ajustes), la app **imprime desde el propio
dispositivo** con su diálogo de impresión: en ordenador directamente y en móvil o tablet con el botón «Abrir e
imprimir». La impresora tiene que estar instalada en ese dispositivo. Por esta vía Bar Query **no abre el cajón**;
muchos controladores de Windows permiten abrirlo al imprimir.

Sin remisión a la AEAT configurada, ni el ticket ni el PDF llevan la leyenda «VERI\*FACTU» ni el QR: la sede
no reconocería esas facturas. La huella se sigue calculando y guardando.

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/facturas/{id}/pdf` | permiso `factura.leer` | Descarga el PDF. |
| `POST` | `/facturas/{id}/enviar` | permiso `factura.leer` | Envía la factura por correo. |
| `GET` | `/facturas/{id}/ticket.escpos` | permiso `factura.leer` | Descarga el ticket en ESC/POS. |
| `POST` | `/facturas/{id}/imprimir` | permiso `factura.leer` o `hosteleria.gestionar` | Saca el ticket y/o abre el cajón. |
| `GET` | `/impresora` | permiso `empresa.ajustes`, `factura.leer` o `hosteleria.gestionar` | Impresora del local y qué hace al cobrar. |
| `PUT` | `/impresora` | permiso `empresa.ajustes` | La guarda (sin dirección ni nombre, la quita). |
| `GET` | `/impresora/instaladas` | permiso `empresa.ajustes` | Impresoras instaladas en el Windows del programa. |
| `POST` | `/impresora/prueba` | permiso `empresa.ajustes` | Hoja de prueba. |
| `POST` | `/impresora/cajon` | permiso `cobro.registrar` | Abre el cajón sin cobrar. |

## Puertos

- `IGeneradorPdfFactura` → implementado con QuestPDF.
- `IServicioCorreo` → `ServicioCorreoSmtp` (SMTP real) si hay servidor configurado; si no, el stub.
- `IGeneradorTicketEscPos` → `GeneradorTicketEscPos` (ESC/POS, página de códigos 858).
- `IGeneradorComandaCocina` → `GeneradorComandaCocinaEscPos` (comanda de cocina en ESC/POS, sin precios).
- `IGeneradorCuenta` → `GeneradorCuentaEscPos` (cuenta previa/pre-ticket en ESC/POS, con importes y marcada «sin valor fiscal»).
- `IGeneradorOrdenesImpresora` → `GeneradorOrdenesEscPos` (abrir el cajón y hoja de prueba).
- `IImpresoraTickets` → `ImpresoraTicketsLocal`, con la impresora de Ajustes o la de la configuración.
- `IImpresorasInstaladas` → `ImpresorasWindows` (cola de impresión de Windows, para las USB).

## Tests

- **Unitarios**: `ConstructorMensajeSmtp` (remitente/destinatario/asunto, cuerpo HTML, presencia y
  tipo de contenido del adjunto según su extensión, y el caso sin adjunto); `GeneradorTicketEscPos`
  (inicialización `ESC @`, selección de página de códigos, corte final, presencia de local, número,
  líneas, «TOTAL» y «€»; y el bloque **VeriFactu** —leyenda, QR `GS v 0` y huella— presente con huella y
  remisión activa, y ausente si falta cualquiera de las dos); `QrEscPos` (bloque ráster `GS v 0` con el tamaño declarado);
  `GeneradorComandaCocinaEscPos` (mesa, artículos con cantidad y **sin precios**, corte);
  `GeneradorCuentaEscPos` (local, «CUENTA», mesa, líneas **con importes**, «TOTAL», «€», y el aviso
  **«Documento sin valor fiscal / No es una factura»**, con `ESC @`…corte y página de códigos 858).
- **Integración**: descarga del PDF (200, `application/pdf`, cabecera `%PDF`), envío por correo (204),
  descarga del ticket ESC/POS (200, `application/octet-stream`, `ESC @`…corte) e impresión sin impresora
  configurada (400 `impresora.no_configurada`). La **cuenta previa** de una comanda se prueba en el
  módulo Hostelería (descarga ESC/POS sin emitir factura; aviso al imprimir sin impresora).
  `ImpresoraEndpointsTests` usa una impresora simulada en red: cajón y ticket según los ajustes, comandas,
  impresora apagada, aislamiento entre locales, permisos y servidor compartido.
  `demo/probar.ps1` instala una impresora en un **Windows real** y comprueba que cajón y ticket llegan byte a byte. **Sin probar con una impresora ni
  un cajón reales.**
