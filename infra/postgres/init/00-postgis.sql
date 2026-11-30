-- Habilita PostGIS en la base de la aplicación (POSTGRES_DB).
--
-- La imagen postgis/postgis trae su propio /docker-entrypoint-initdb.d/10_postgis.sh,
-- pero docker-compose.yml monta ./postgres/init en esa misma ruta y lo reemplaza,
-- así que la extensión se crea aquí. Corre como superusuario en el primer arranque.
CREATE EXTENSION IF NOT EXISTS postgis;
