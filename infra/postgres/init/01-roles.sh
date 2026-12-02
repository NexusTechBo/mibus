#!/usr/bin/env bash
# Crea los roles de MiBus. Ninguno es superusuario ni tiene BYPASSRLS:
#   - mibus_app:      API y Worker. Solo USAGE en el schema; RLS filtra por app.tenant_id.
#   - mibus_migrator: aplica las migraciones y es dueño de las tablas (FORCE ROW
#                     LEVEL SECURITY hace que RLS le aplique igual).
#   - mibus_platform: código de plataforma (login, gestión de tenants). Solo tiene
#                     las políticas y grants que la migración le da explícitamente.
#   - mibus_public:   endpoints públicos (/public/*). Solo SELECT de columnas
#                     públicas y políticas FOR SELECT que la migración le da;
#                     máximo 50 conexiones, statement_timeout de 2 s y sin TEMP
#                     (TEMP se quita a PUBLIC y se devuelve a los demás roles).
#
# Se ejecuta solo en el primer arranque (volumen vacío), como POSTGRES_USER.
# Es un .sh y no un .sql porque necesita leer las contraseñas del entorno.
set -eo pipefail

: "${MIBUS_APP_PASSWORD:?MIBUS_APP_PASSWORD no está definida}"
: "${MIBUS_MIGRATOR_PASSWORD:?MIBUS_MIGRATOR_PASSWORD no está definida}"
: "${MIBUS_PLATFORM_PASSWORD:?MIBUS_PLATFORM_PASSWORD no está definida}"
: "${MIBUS_PUBLIC_PASSWORD:?MIBUS_PUBLIC_PASSWORD no está definida}"

psql -v ON_ERROR_STOP=1 \
  --username "$POSTGRES_USER" \
  --dbname "$POSTGRES_DB" \
  --set app_password="$MIBUS_APP_PASSWORD" \
  --set migrator_password="$MIBUS_MIGRATOR_PASSWORD" \
  --set platform_password="$MIBUS_PLATFORM_PASSWORD" \
  --set public_password="$MIBUS_PUBLIC_PASSWORD" \
  --set db_name="$POSTGRES_DB" <<'SQL'
CREATE ROLE mibus_app
  LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE
  PASSWORD :'app_password';

CREATE ROLE mibus_migrator
  LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE
  PASSWORD :'migrator_password';

CREATE ROLE mibus_platform
  LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE
  PASSWORD :'platform_password';

CREATE ROLE mibus_public
  LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE
  CONNECTION LIMIT 50
  PASSWORD :'public_password';
ALTER ROLE mibus_public SET statement_timeout = '2s';

GRANT CONNECT ON DATABASE :"db_name" TO mibus_app, mibus_migrator, mibus_platform, mibus_public;
GRANT USAGE ON SCHEMA public TO mibus_app, mibus_platform, mibus_public;
GRANT USAGE, CREATE ON SCHEMA public TO mibus_migrator;

REVOKE TEMPORARY ON DATABASE :"db_name" FROM PUBLIC;
GRANT TEMPORARY ON DATABASE :"db_name" TO mibus_app, mibus_migrator, mibus_platform;
SQL
