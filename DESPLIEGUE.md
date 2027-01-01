# Poner Bar Query online (producción)

Guía corta para tener Bar Query en una **dirección pública con HTTPS**, de modo que tú y los
clientes podáis usarlo desde el móvil. Pensado para un servidor barato (VPS).

> El HTTPS lo gestiona **Caddy** de forma automática (certificado gratis de Let's Encrypt). Solo
> necesitas un **servidor** y un **dominio**.

## 1. Lo que necesitas
- Un **VPS** con Ubuntu/Debian (vale uno de ~4–6 €/mes: Hetzner, DigitalOcean, Contabo…). Con 2 GB
  de RAM sobra para empezar.
- Un **dominio** o subdominio (p. ej. `carta.tubar.com`).

## 2. Apunta el dominio al servidor
En tu proveedor de dominios, crea un registro **A** con el nombre que quieras
(`carta`) apuntando a la **IP pública** del servidor. Espera unos minutos a que propague.

## 3. Instala con un comando
Entra en el servidor como `root` y pega:
```bash
curl -fsSLO https://raw.githubusercontent.com/DRS605/bar/main/scripts/instalar-servidor.sh
bash instalar-servidor.sh
```
Pregunta el dominio y el correo SMTP (se puede dejar vacío). Instala Docker, genera las contraseñas, arranca
con HTTPS, programa la copia diaria y comprueba que responde. La configuración queda en `/opt/bar-query/.env`.

Sin SMTP la app funciona, pero nadie puede recuperar su contraseña ni llegan invitaciones, facturas o avisos
de reservas. Se usa el puerto 587 (muchos proveedores bloquean el 25 y el 465).

## 4. Cambiar la configuración
```bash
cd /opt/bar-query && nano .env
docker compose -f docker-compose.prod.yml --env-file .env up -d
```
No cambies `POSTGRES_PASSWORD` después de instalar: la base de datos conserva la primera.

## 5. Comprobar
`https://TU-DOMINIO/salud` debe responder `{"estado":"ok"}`.

## 6. Primer uso
1. Entra en `https://TU-DOMINIO`, **crea tu cuenta** y tu **empresa** (el bar).
2. Da de alta **productos** (con su precio PVP, IVA incluido), **mesas** y las **zonas**.
3. En **«Carta con QR»** elige el **tema**, sube **fotos** y marca **alérgenos / recomendado /
   picante**; traduce la carta si quieres (inglés/francés).
4. En **Barra/Salón**, botón **«📱 QR»** de cada mesa → **imprime el QR** y pégalo en la mesa.
   Los clientes escanean, ven la carta en su idioma y **piden desde el móvil**; el pedido te llega
   a Barra/Salón para **confirmarlo**.

### Impresora de tickets
El servidor está en internet y no llega a la impresora del bar, así que imprime **el dispositivo de la
barra**: instala la térmica en ese ordenador (papel de 80 mm) y ponla como predeterminada. Al cobrar se abre
el diálogo de impresión. En tablet o móvil sale un botón «Abrir e imprimir». Pruébalo en el local antes de
empezar a cobrar. Para sacar también la comanda de cocina en papel, actívalo
en cada dispositivo en Ajustes → «Este dispositivo»; si no, usad la pantalla de cocina.

### Antes de dar acceso a un cliente
Completa los campos entre [corchetes] de `src/AlxorCore.Api/wwwroot/privacidad.html` y `terminos.html`.

## 7. Copias de seguridad
El instalador programa una copia diaria a las 4:00 (hora del servidor) en `/var/backups/bar-query` (últimos 14 días). Están en el
mismo servidor: descárgalas de vez en cuando o activa las copias del proveedor.

Restaurar una copia (**sustituye los datos actuales**):
```bash
cd /opt/bar-query; C="docker compose -f docker-compose.prod.yml --env-file .env"
bar-query-copia          # antes, guarda el estado actual (sobrescribe la copia de hoy)
$C stop api
$C exec -T postgres dropdb -U postgres alxor && $C exec -T postgres createdb -U postgres alxor
zcat /var/backups/bar-query/AAAA-MM-DD.sql.gz | $C exec -T postgres psql -qU postgres alxor
$C start api
```

## 8. Actualizar a una versión nueva
Repite `bash instalar-servidor.sh`: conserva datos y configuración. Las migraciones se aplican solas.

## Notas
- Solo **Caddy** (puertos 80/443) está expuesto; la API y PostgreSQL quedan en la red interna.
- La API respeta el dominio/HTTPS del proxy, así que los **QR y enlaces** de la carta salen
  correctos (`https://TU-DOMINIO/carta.html?...`).
- Multiempresa: cada bar es una **empresa** aislada; un mismo servidor puede dar servicio a varios.
