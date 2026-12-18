using MiBus.Application.Auditing;
using MiBus.Application.Common;
using MiBus.Application.Identity;
using MiBus.Application.Persistence;
using MiBus.Domain.Alerts;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Alerts;

public static class AlertSettingsQueries
{
    public static async Task<AlertThresholds> EffectiveAsync(IAppDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var settings = await db.AlertSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return settings?.Thresholds ?? AlertThresholds.Default;
    }
}

public sealed class AlertSettingsService(IAppDbContext db, ICurrentUser currentUser)
{
    public async Task<AlertSettingsResponse> GetAsync(CancellationToken cancellationToken)
    {
        var loaded = await db.AlertSettings.AsNoTracking()
            .Select(s => new { Settings = s, Version = EF.Property<uint>(s, ConcurrencyToken.Property) })
            .SingleOrDefaultAsync(cancellationToken);
        return loaded is null
            ? ToResponse(AlertThresholds.Default, 0)
            : ToResponse(loaded.Settings.Thresholds, loaded.Version);
    }

    public async Task<AlertSettingsResponse> UpdateAsync(UpdateAlertSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var thresholds = request.ToThresholds();
        var settings = await db.AlertSettings.SingleOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            if (request.Version != 0)
            {
                throw new ConcurrencyConflictException();
            }

            settings = AlertSettings.Create(thresholds);
            db.AlertSettings.Add(settings);
            Audit(settings);
            await db.SaveVersionedChangesAsync(cancellationToken);
            return ToResponse(settings.Thresholds, db.VersionOf(settings));
        }

        db.ExpectVersion(settings, request.Version);
        if (settings.Update(thresholds))
        {
            Audit(settings);
        }

        await db.SaveVersionedChangesAsync(cancellationToken);
        return ToResponse(settings.Thresholds, db.VersionOf(settings));
    }

    private void Audit(AlertSettings settings) =>
        db.AuditLogs.Add(AuditTrail.ByUser(
            currentUser.UserId,
            AuditActions.AlertSettingsUpdated,
            AuditEntities.AlertSettings,
            settings.Id,
            Snapshot(settings.Thresholds)));

    public static object Snapshot(AlertThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        return new
        {
            thresholds.OffRouteEnabled,
            thresholds.OffRouteM,
            thresholds.OffRouteMinutes,
            thresholds.StoppedEnabled,
            thresholds.StoppedMinutes,
            thresholds.TerminalRadiusM,
            thresholds.NoSignalEnabled,
            thresholds.NoSignalMinutes,
        };
    }

    private static AlertSettingsResponse ToResponse(AlertThresholds thresholds, uint version) => new(
        thresholds.OffRouteEnabled,
        thresholds.OffRouteM,
        thresholds.OffRouteMinutes,
        thresholds.StoppedEnabled,
        thresholds.StoppedMinutes,
        thresholds.TerminalRadiusM,
        thresholds.NoSignalEnabled,
        thresholds.NoSignalMinutes,
        version);
}
