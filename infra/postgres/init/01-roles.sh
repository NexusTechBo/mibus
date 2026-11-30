#!/usr/bin/env bash
# Crea el rol con el que se conecta la aplicación MiBus (API y Worker).
#
# Por qué un rol aparte: Row-Level Security (RLS) es la segunda barrera del
# aislamiento multi-tenant, pero Postgres NO aplica las políticas RLS a:
#   - superusuarios ni a roles con BYPASSRLS, y
#   - el dueño de la tabla, salvo que la tabla tenga FORCE ROW LEVEL SECURITY.
# Por eso la aplicación no debe conectarse como POSTGRES_USER (superusuario) y
# el rol se crea explícitamente con NOSUPERUSER NOBYPASSRLS.
#
# Se ejecuta solo en el primer arranque (volumen vacío), como POSTGRES_USER.
# Es un .sh y no un .sql porque necesita leer MIBUS_APP_PASSWORD del entorno.
set -eo pipefail

: "${MIBUS_APP_PASSWORD:?MIBUS_APP_PASSWORD no está definida}"

psql -v ON_ERROR_STOP=1 \
  --username "$POSTGRES_USER" \
  --dbname "$POSTGRES_DB" \
  --set app_password="$MIBUS_APP_PASSWORD" \
  --set db_name="$POSTGRES_DB" <<'SQL'
CREATE ROLE mibus_app
  LOGIN
  NOSUPERUSER
  NOBYPASSRLS
  NOCREATEDB
  NOCREATEROLE
  PASSWORD :'app_password';

GRANT CONNECT ON DATABASE :"db_name" TO mibus_app;
-- Solo USAGE: la aplicación no crea tablas. Si fuera dueña de las tablas, RLS no
-- le aplicaría (salvo FORCE). El rol de las migraciones se define en el Hito 2.
GRANT USAGE ON SCHEMA public TO mibus_app;
SQL
