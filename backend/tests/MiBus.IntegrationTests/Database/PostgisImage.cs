namespace MiBus.IntegrationTests.Database;

/// <summary>Imagen de Postgres+PostGIS usada por Testcontainers.</summary>
internal static class PostgisImage
{
    /// <summary>
    /// Debe coincidir con la imagen del servicio <c>postgres</c> en <c>infra/docker-compose.yml</c>;
    /// si se actualiza allí, actualizar también aquí.
    /// </summary>
    public const string Name = "postgis/postgis:18-3.6";
}
