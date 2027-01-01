#!/usr/bin/env bash
# Instala (o actualiza) Bar Query en un servidor Ubuntu/Debian. Se puede repetir sin perder datos:
# conserva la configuración (.env) y la base de datos.
set -euo pipefail

CARPETA=${CARPETA:-/opt/bar-query}
REPO=${REPO:-https://github.com/DRS605/bar.git}
paso(){ printf '\n\033[1;32m▶ %s\033[0m\n' "$*"; }
fallo(){ printf '\n\033[1;31m✖ %s\033[0m\n' "$*" >&2; exit 1; }

[ "$(id -u)" = 0 ] || fallo "Ejecútalo como administrador: sudo bash $0"
command -v apt-get >/dev/null || fallo "Este instalador es para Ubuntu o Debian."
export DEBIAN_FRONTEND=noninteractive

if [ -f "$CARPETA/.env" ]; then
  DOMINIO=$(sed -n 's/^DOMINIO=//p' "$CARPETA/.env")
  paso "Ya está instalado en $DOMINIO: se actualiza"
else
  read -rp "Dominio (p. ej. app.mibar.es): " DOMINIO
  DOMINIO=$(printf '%s' "$DOMINIO" | tr 'A-Z' 'a-z' | sed 's#^https\?://##; s#/.*$##; s/[[:space:]]//g')
  [[ $DOMINIO =~ ^([a-z0-9-]+\.)+[a-z]{2,}$ ]] || fallo "«$DOMINIO» no parece un dominio."
fi

paso "Preparando el sistema"
apt-get update -q
apt-get install -yq git curl ca-certificates openssl cron
if ! command -v docker >/dev/null; then curl -fsSL https://get.docker.com | sh; fi

# Sin el dominio bien apuntado no se puede obtener el certificado HTTPS.
IP=$(curl -4fsS --max-time 10 https://api.ipify.org || true)
if [ -n "$IP" ] && ! getent ahostsv4 "$DOMINIO" | awk '{print $1}' | grep -qxF "$IP"; then
  fallo "$DOMINIO todavía no apunta a este servidor. Crea un registro A con la IP $IP, espera unos minutos y repite."
fi

# Compilar necesita memoria: en servidores pequeños se añade espacio de intercambio.
if [ "$(awk '/MemTotal/{print int($2/1024)}' /proc/meminfo)" -lt 3500 ] && [ -z "$(swapon --noheadings)" ]; then
  paso "Añadiendo 2 GB de intercambio"
  fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile >/dev/null && swapon /swapfile
  echo '/swapfile none swap sw 0 0' >> /etc/fstab
fi

paso "Descargando Bar Query"
if [ -d "$CARPETA/.git" ]; then git -C "$CARPETA" pull --ff-only; else git clone "$REPO" "$CARPETA"; fi
cd "$CARPETA"

if [ ! -f .env ]; then
  echo
  echo "Correo saliente (para recuperar contraseñas y avisar de reservas). Pulsa Intro para dejarlo para luego."
  read -rp "Servidor SMTP: " SMTP_HOST
  SMTP_USUARIO=; SMTP_CLAVE=
  if [ -n "$SMTP_HOST" ]; then
    read -rp "Usuario (tu dirección de correo): " SMTP_USUARIO
    read -rsp "Contraseña (no se ve al escribir): " SMTP_CLAVE; echo
    case $SMTP_CLAVE in *\'*) fallo "La contraseña del correo no puede llevar comilla simple (').";; esac
  fi
  (umask 077; cat > .env.nuevo <<FIN
DOMINIO=$DOMINIO
POSTGRES_PASSWORD=$(openssl rand -hex 24)
JWT_CLAVE=$(openssl rand -hex 32)
SMTP_HOST=$SMTP_HOST
SMTP_PUERTO=587
SMTP_USUARIO='$SMTP_USUARIO'
SMTP_CLAVE='$SMTP_CLAVE'
SMTP_REMITENTE='${SMTP_USUARIO:-no-responder@$DOMINIO}'
FIN
  ); mv .env.nuevo .env
fi

paso "Arrancando (la primera vez tarda varios minutos)"
docker compose -f docker-compose.prod.yml --env-file .env up -d --build

paso "Programando la copia de seguridad diaria"
cat > /usr/local/bin/bar-query-copia <<FIN
#!/usr/bin/env bash
# Copia diaria de la base de datos; guarda los últimos 14 días.
set -euo pipefail
umask 077
mkdir -p /var/backups/bar-query
F=/var/backups/bar-query/\$(date +%F).sql.gz
cd "$CARPETA"
docker compose -f docker-compose.prod.yml --env-file .env exec -T postgres pg_dump -U postgres alxor | gzip > "\$F.parcial"
mv "\$F.parcial" "\$F"
find /var/backups/bar-query -name '*.sql.gz' -mtime +14 -delete
FIN
chmod 755 /usr/local/bin/bar-query-copia
echo '0 4 * * * root /usr/local/bin/bar-query-copia' > /etc/cron.d/bar-query

paso "Comprobando https://$DOMINIO"
for _ in $(seq "${INTENTOS:-60}"); do
  if curl -fsS --max-time 5 "https://$DOMINIO/salud" >/dev/null 2>&1; then
    /usr/local/bin/bar-query-copia
    paso "Listo. Abre https://$DOMINIO y crea tu cuenta"
    exit 0
  fi
  sleep 3
done
docker compose -f docker-compose.prod.yml --env-file .env ps
docker compose -f docker-compose.prod.yml --env-file .env logs --tail 30 caddy api
fallo "Está arrancado pero no responde en https://$DOMINIO. Copia las líneas de arriba y pásamelas."
