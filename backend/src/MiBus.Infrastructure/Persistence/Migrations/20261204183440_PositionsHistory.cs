using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiBus.Infrastructure.Persistence.Migrations;

public partial class PositionsHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE positions (
                tenant_id   uuid                  NOT NULL,
                bus_id      uuid                  NOT NULL,
                shift_id    uuid                  NOT NULL,
                trip_id     uuid                  NOT NULL,
                recorded_at timestamptz           NOT NULL,
                received_at timestamptz           NOT NULL,
                geom        geometry(Point, 4326) NOT NULL,
                speed_kmh   real                  NULL,
                heading     real                  NULL,
                accuracy_m  real                  NOT NULL,
                progress_m  integer               NULL,
                off_route_m integer               NULL,
                CONSTRAINT pk_positions PRIMARY KEY (bus_id, recorded_at),
                CONSTRAINT ck_positions_speed_kmh CHECK (speed_kmh >= 0 AND speed_kmh <= 200),
                CONSTRAINT ck_positions_heading CHECK (heading >= 0 AND heading < 360),
                CONSTRAINT ck_positions_accuracy_m CHECK (accuracy_m >= 0 AND accuracy_m <= 50),
                CONSTRAINT ck_positions_progress_m CHECK (progress_m >= 0),
                CONSTRAINT ck_positions_off_route_m CHECK (off_route_m >= 0)
            ) PARTITION BY RANGE (recorded_at);
            """);
        migrationBuilder.Sql("CREATE INDEX ix_positions_shift_id_recorded_at ON positions (shift_id, recorded_at);");
        migrationBuilder.Sql("CREATE INDEX ix_positions_trip_id_recorded_at ON positions (trip_id, recorded_at);");
        migrationBuilder.EnableTenantRls("positions", TenantTableAccess.AppendOnly);

        migrationBuilder.Sql($"""
            CREATE FUNCTION {PositionPartitions.MaintenanceFunction}(months_ahead integer, retention_days integer)
            RETURNS TABLE (action text, partition_name text)
            LANGUAGE plpgsql
            SECURITY DEFINER
            SET search_path = pg_catalog, public, pg_temp
            AS $$
            DECLARE
                current_month date := date_trunc('month', now() AT TIME ZONE 'UTC')::date;
                month_start date;
                part_name text;
                cutoff timestamptz;
                part record;
                upper_bound timestamptz;
            BEGIN
                IF months_ahead IS NULL OR months_ahead NOT BETWEEN 1 AND 12 THEN
                    RAISE EXCEPTION 'months_ahead debe estar entre 1 y 12 (se recibió %).', months_ahead
                        USING ERRCODE = 'invalid_parameter_value';
                END IF;
                IF retention_days IS NULL OR retention_days NOT BETWEEN 90 AND 3650 THEN
                    RAISE EXCEPTION 'retention_days debe estar entre 90 y 3650 (se recibió %).', retention_days
                        USING ERRCODE = 'invalid_parameter_value';
                END IF;

                PERFORM pg_catalog.set_config('lock_timeout', '5s', true);

                FOR i IN 0..months_ahead LOOP
                    month_start := (current_month + make_interval(months => i))::date;
                    part_name := 'positions_p' || to_char(month_start, 'YYYY_MM');
                    IF pg_catalog.to_regclass('public.' || part_name) IS NULL THEN
                        EXECUTE format(
                            'CREATE TABLE public.%I PARTITION OF public.positions FOR VALUES FROM (%L) TO (%L)',
                            part_name,
                            month_start::timestamp AT TIME ZONE 'UTC',
                            (month_start + interval '1 month')::timestamp AT TIME ZONE 'UTC');
                        EXECUTE format('ALTER TABLE public.%I ENABLE ROW LEVEL SECURITY', part_name);
                        EXECUTE format('ALTER TABLE public.%I FORCE ROW LEVEL SECURITY', part_name);
                        EXECUTE format(
                            'REVOKE ALL ON public.%I FROM PUBLIC, {DatabaseRoles.App}, {DatabaseRoles.Platform}, {DatabaseRoles.Public}',
                            part_name);
                        action := 'created';
                        partition_name := part_name;
                        RETURN NEXT;
                    END IF;
                END LOOP;

                cutoff := now() - make_interval(days => retention_days);
                FOR part IN
                    SELECT c.relname
                    FROM pg_catalog.pg_inherits i
                    JOIN pg_catalog.pg_class c ON c.oid = i.inhrelid
                    WHERE i.inhparent = 'public.positions'::regclass
                      AND c.relname ~ '^positions_p[0-9][0-9][0-9][0-9]_[0-9][0-9]$'
                    ORDER BY c.relname
                LOOP
                    upper_bound := (to_date(substr(part.relname, 12), 'YYYY_MM') + interval '1 month')::timestamp AT TIME ZONE 'UTC';
                    IF upper_bound < cutoff THEN
                        EXECUTE format('ALTER TABLE public.positions DETACH PARTITION public.%I', part.relname);
                        EXECUTE format('DROP TABLE public.%I', part.relname);
                        action := 'dropped';
                        partition_name := part.relname;
                        RETURN NEXT;
                    END IF;
                END LOOP;
            END
            $$;
            """);
        migrationBuilder.Sql($"REVOKE EXECUTE ON FUNCTION {PositionPartitions.MaintenanceFunction}(integer, integer) FROM PUBLIC;");
        migrationBuilder.Sql(
            $"GRANT EXECUTE ON FUNCTION {PositionPartitions.MaintenanceFunction}(integer, integer) TO {DatabaseRoles.Platform};");
        migrationBuilder.Sql(
            $"SELECT count(*) FROM {PositionPartitions.MaintenanceFunction}({PositionPartitions.InitialMonthsAhead}, " +
            $"{PositionPartitions.MinRetentionDays});");

        migrationBuilder.Sql($"""
            CREATE POLICY platform_purge_expired ON refresh_tokens AS RESTRICTIVE FOR DELETE TO {DatabaseRoles.Platform}
                USING (expires_at < now() - interval '1 day');
            """);
        migrationBuilder.Sql($"GRANT DELETE ON refresh_tokens TO {DatabaseRoles.Platform};");

        migrationBuilder.CreateIndex(
            name: "ix_trips_pending_distance",
            table: "trips",
            columns: new[] { "tenant_id", "ended_at" },
            filter: "distance_m IS NULL AND ended_at IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_trips_pending_distance",
            table: "trips");

        migrationBuilder.Sql($"REVOKE DELETE ON refresh_tokens FROM {DatabaseRoles.Platform};");
        migrationBuilder.Sql("DROP POLICY platform_purge_expired ON refresh_tokens;");
        migrationBuilder.Sql($"DROP FUNCTION IF EXISTS {PositionPartitions.MaintenanceFunction}(integer, integer);");
        migrationBuilder.Sql("DROP TABLE IF EXISTS positions;");
    }
}
