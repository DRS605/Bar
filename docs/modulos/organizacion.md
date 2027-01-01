# Módulo Organización

Segundo módulo de ALXOR Core. Introduce el **tenant** (empresa), las **membresías** que ligan a los
usuarios con sus empresas y roles, y las **series de numeración**. Aquí vive la **infraestructura
multiempresa** que usarán todos los módulos posteriores.

## Responsabilidades

- Crear y consultar **empresas** (el usuario que la crea es su **Propietario**).
- **Seleccionar la empresa activa**: emite un nuevo JWT con el alcance de la empresa (empresa, rol y
  permisos), que el resto de módulos usan para autorizar y aislar datos.
- Gestionar **series de numeración** y ofrecer la **numeración correlativa** a otros módulos.
- Guardar los **datos de cobro** de la empresa —IBAN e **identificador de acreedor SEPA**— que usa
  Tesorería para generar las remesas de adeudos domiciliados (`PUT /empresas/actual/cobro`,
  caso de uso `ActualizarDatosCobro`, permiso `empresa.ajustes`).

## Multiempresa (cómo funciona)

1. Tras `login`, el usuario tiene un token **sin empresa**. Con `GET /empresas` ve sus empresas y con
   `POST /empresas/{id}/seleccionar` obtiene un token **con empresa activa** (claims `empresa_id`,
   `rol` y varios `permiso`).
2. `ContextoEmpresaHttp` lee `empresa_id` del token en cada petición.
3. `DbContextEmpresaBase` (proyecto `AlxorCore.Persistencia`) aplica un **filtro global** por
   `empresa_id` a toda entidad `IEntidadEmpresa`: es imposible olvidar el filtrado.
4. `InterceptorEmpresa` fija `app.empresa_actual` en la conexión para que la **Row-Level Security**
   de PostgreSQL actúe como segunda barrera.

> `empresa` y `membresia` **no** se filtran por empresa (son las tablas que definen el tenant y su
> acceso). `serie_numeracion` sí es dato multiempresa, con RLS activada.

### Nota sobre RLS y el rol de base de datos

La RLS solo surte efecto si la aplicación se conecta con un rol **sin** superusuario ni BYPASSRLS.
En desarrollo/tests se usa `postgres` (superusuario), que la ignora; ahí el aislamiento lo garantiza
el filtro global de EF Core (probado en los tests de integración). En **producción** debe usarse un
rol de aplicación restringido para que la RLS sea efectiva.

## Numeración correlativa

`IServicioNumeracion.SiguienteAsync(empresa, tipo, ejercicio, prefijo?)` asigna el siguiente número
con un `UPDATE ... RETURNING` **atómico** (bloqueo de fila), evitando duplicados y carreras. Si no se
indica `prefijo` usa la serie por defecto (`FA`); en cualquier caso crea la serie de forma
**perezosa** si no existe, de modo que cada nuevo ejercicio (y cada serie: `FA`, `R`, `T`…) obtiene
su propio contador. Lo consume Facturación: al emitir una factura se puede elegir la **serie**
(`EmitirFacturaComando.Serie`), y cada serie numera de forma correlativa e independiente.

> Compromiso conocido: el número se confirma de inmediato. Si la creación del documento fallara
> después, podría quedar un hueco. Se asigna como último paso antes de guardar para minimizar la
> ventana; una numeración 100 % sin huecos ante fallos (misma transacción documento+serie) es una
> mejora futura documentada.

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `POST` | `/empresas` | JWT | Crea empresa (el usuario pasa a Propietario). **201** |
| `GET` | `/empresas` | JWT | Lista las empresas del usuario, con su rol. |
| `POST` | `/empresas/{id}/seleccionar` | JWT | Devuelve un token con el alcance de la empresa. |
| `GET` | `/empresas/actual` | JWT + empresa | Empresa activa. |
| `GET` | `/series` | JWT + empresa | Series de la empresa activa. |
| `POST` | `/series` | permiso `empresa.ajustes` | Crea una serie. |
| `GET` | `/usuarios` | permiso `usuario.gestionar` | Miembros de la empresa (usuario + rol). |
| `POST` | `/usuarios/invitar` | permiso `usuario.gestionar` | Invita a un usuario con un rol. |
| `POST` | `/usuarios/{id}/rol` | permiso `usuario.gestionar` | Cambia el rol de un miembro. |
| `POST` | `/usuarios/{id}/revocar` | permiso `usuario.gestionar` | Revoca el acceso de un miembro. |
| `GET` | `/dispositivos` | permiso `usuario.gestionar` | Móviles emparejados con el local. |
| `POST` | `/dispositivos/codigo` | permiso `usuario.gestionar` + plan Pro | Código de un solo uso: enlace, QR y caducidad. |
| `POST` | `/dispositivos/{id}/revocar` | permiso `usuario.gestionar` | Retira un móvil al momento. |
| `POST` | `/dispositivos/emparejar` | anónimo (código) | El móvil recibe su clave y su primera sesión. |
| `POST` | `/dispositivos/sesion` | anónimo (clave) | El móvil abre o renueva su sesión. |

## Gestión de usuarios (membresías)

Los endpoints `/usuarios` (en `EndpointsUsuarios`) **orquestan** Identidad y Organización: listar los
miembros de la empresa activa (membresía + datos del usuario), **invitar** (si el correo no existe se
crea el usuario con una contraseña aleatoria y un token de restablecimiento para que fije la suya),
**cambiar el rol** y **revocar** el acceso. Los roles son Propietario, Usuario, Camarero y Solo lectura
(`AlxorCore.Nucleo.Autorizacion.Rol`). No puedes revocarte a ti mismo.

## Móviles del equipo (emparejado por QR)

Para que un camarero entre **sin correo ni contraseña**. El propietario abre *Ajustes → Móviles del equipo →
Emparejar móvil*; el camarero escanea el QR, escribe su nombre y queda dentro.

- El código vale **una vez** y **10 minutos**; sacar otro anula el anterior. Viaja tras la almohadilla de la URL
  (`/#emparejar=…`), así que no llega al servidor al abrir la página ni queda en sus registros.
- El aparato recibe una **clave propia** y la guarda en el navegador. En la base de datos solo está su hash.
- Su token lleva el rol **Camarero** y la marca `dispositivo`; `sub` es el id del dispositivo y `nombre` el del
  camarero, que es lo que queda en comandas y auditoría. No es un usuario ni tiene membresía.
- En cada petición se comprueba que el móvil siga activo: al retirarlo deja de funcionar **al momento**.
- El QR usa la dirección con la que se ha entrado. Si es `localhost`, `DireccionLocal` la cambia por la IP de la
  red local (también en los QR de mesa, la carta y el calendario). Dentro de Docker no puede conocer la IP del
  ordenador: ahí hay que entrar por la IP o el dominio, no por `localhost`.

## Modelo y persistencia

- Esquema **`organizacion`**: `empresa`, `membresia`, `dispositivo`, `impresora`, `serie_numeracion`. `impresora`
  guarda la de tickets del local, una como mucho (ver módulo Documentos). `dispositivo` no
  lleva filtro de empresa (el móvil se identifica antes de conocerla); cada consulta acota por `empresa_id`.
- `Nif` (value object) valida DNI, NIE y CIF con su dígito/letra de control.
- Índices únicos: `empresa.nif`, `(membresia.usuario_id, empresa_id)`,
  `(serie.empresa_id, tipo_documento, ejercicio, prefijo)`.
- Migración: `MigracionInicialOrganizacion` (incluye la activación de RLS sobre `serie_numeracion`).

## Autorización compartida

Los roles y permisos viven en el Núcleo (`AlxorCore.Nucleo.Autorizacion`) porque los comparten
Identidad (emisión del token), Organización (resolución de permisos al seleccionar empresa) y la API
(policies `RequierePermiso`).

## Tests

- **Unitarios**: `Nif` (DNI/NIE/CIF válidos e inválidos), `SerieNumeracion` (correlatividad y
  formato), `Empresa`, `Membresia` y `Dispositivo`.
- **Integración** (móviles): emparejar y trabajar, código de un solo uso con varios móviles a la vez, retirada
  inmediata, aislamiento entre locales, plan y permisos del camarero.
- **Integración**: crear → listar → seleccionar → consultar empresa; crear/listar series; y
  **aislamiento multiempresa** (un usuario no puede seleccionar ni ver la empresa de otro).
