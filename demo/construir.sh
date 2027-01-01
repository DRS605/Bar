#!/usr/bin/env bash
# Construye la demo portátil para Windows: demo/salida/BarQueryDemo.exe (se abre con doble clic, sin instalar nada).
# Requiere el SDK de .NET 8, curl, python3, tar y xz. Las descargas se guardan en demo/.cache.
set -euo pipefail
cd "$(dirname "$0")/.."

PG=16.16.0
PG_SHA1=7ee198f7df8f1a400e68de743060252fb4bfeea2
MSVC=14.51.36231
CACHE=$PWD/demo/.cache; CONT=$PWD/demo/.contenido; SALIDA=$PWD/demo/salida
mkdir -p "$CACHE" "$SALIDA"; rm -rf "$CONT"; mkdir -p "$CONT/app" "$CONT/pgsql"

NOMBRE=embedded-postgres-binaries-windows-amd64
JAR=$CACHE/$NOMBRE-$PG.jar
[ -f "$JAR" ] || { curl -fsSL --retry 5 --retry-delay 30 -o "$JAR.parcial" "https://repo1.maven.org/maven2/io/zonky/test/postgres/$NOMBRE/$PG/$NOMBRE-$PG.jar"; mv "$JAR.parcial" "$JAR"; }
echo "$PG_SHA1  $JAR" | sha1sum -c --quiet
# Bibliotecas de Visual C++ que PostgreSQL necesita y que un Windows recién instalado no trae.
ls "$CACHE"/msvc_runtime-$MSVC-*.whl >/dev/null 2>&1 || python3 -m pip download -q --no-deps --only-binary=:all: \
  --platform win_amd64 --python-version 312 "msvc-runtime==$MSVC" -d "$CACHE"

dotnet publish src/AlxorCore.Api -c Release -r win-x64 --self-contained -p:DebugType=none -o "$CONT/app"
python3 -I - "$JAR" "$CACHE" "$CONT" <<'P'
import glob, io, os, sys, tarfile, zipfile
jar, cache, cont = sys.argv[1:]
z = zipfile.ZipFile(jar)
txz = next(n for n in z.namelist() if n.endswith('.txz'))
with tarfile.open(fileobj=io.BytesIO(z.read(txz)), mode='r:xz') as t:
    t.extractall(cont + '/pgsql', filter='data')
b = cont + '/pgsql/bin/'
for f in glob.glob(b + 'wx*.dll') + glob.glob(b + 'testplug.dll'):
    os.remove(f)
w = zipfile.ZipFile(glob.glob(cache + '/msvc_runtime-*.whl')[0])
for d in ('vcruntime140.dll', 'vcruntime140_1.dll', 'msvcp140.dll'):
    n = next(x for x in w.namelist() if x.endswith('/Scripts/' + d))
    open(b + d, 'wb').write(w.read(n))
with zipfile.ZipFile(cont + '.zip', 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as s:
    for raiz, _, fs in os.walk(cont):
        for f in fs:
            p = os.path.join(raiz, f); s.write(p, os.path.relpath(p, cont))
P
dotnet publish demo/AlxorCore.Demo -c Release -r win-x64 -p:Contenido="$CONT.zip" -p:EnableCompressionInSingleFile=true -o "$SALIDA"
rm -rf "$CONT" "$CONT.zip"
ls -lh "$SALIDA"
