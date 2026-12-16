using MiBus.Api.Administration;
using MiBus.Api.Auth;
using MiBus.Application.Common;
using MiBus.Application.Identity.Users;
using MiBus.Application.Platform;
using MiBus.Domain.Identity;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Platform;

internal static class TenantEndpoints
{
    public const string Tag = "PlatformTenants";

    public static RouteGroupBuilder MapTenantEndpoints(this RouteGroupBuilder platform)
    {
        var group = platform.MapGroup("/tenants").WithTags(Tag);

        group.MapGet(string.Empty, ListAsync)
            .WithName("ListTenants")
            .WithSummary("Lista las centrales")
            .WithDescription("Solo PlatformAdmin. Paginado (page, pageSize hasta 100). q busca por nombre o identificador.")
            .ReadEndpoint();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetTenant")
            .WithSummary("Devuelve una central con sus administradores")
            .WithDescription("Solo PlatformAdmin.")
            .ReadEndpoint();

        group.MapPost(string.Empty, CreateAsync)
            .WithName("CreateTenant")
            .WithSummary("Crea una central y su primer administrador")
            .WithDescription(
                "Solo PlatformAdmin. Devuelve la contraseña temporal del TenantAdmin una sola vez; en su primer ingreso " +
                "la cambia y configura la verificación en dos pasos.")
            .WriteEndpoint<CreateTenantRequest>(AuthPolicies.Platform);

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateTenant")
            .WithSummary("Renombra, suspende o reactiva una central")
            .WithDescription(
                "Solo PlatformAdmin. Suspender bloquea el ingreso de sus usuarios y choferes y cierra todas sus sesiones. " +
                "Exige la version que devolvió el GET; si otro usuario modificó la central antes, 409 concurrency-conflict.")
            .WriteEndpoint<UpdateTenantRequest>(AuthPolicies.Platform);

        group.MapPost("/{id:guid}/admins", CreateAdminAsync)
            .WithName("CreateTenantAdmin")
            .WithSummary("Agrega un administrador a una central")
            .WithDescription("Solo PlatformAdmin. Sirve para recuperar una central sin administrador. Devuelve la contraseña temporal una sola vez.")
            .WriteEndpoint<TenantAdminRequest>(AuthPolicies.Platform);

        group.MapPost("/{tenantId:guid}/admins/{userId:guid}/reset-access", ResetAdminAccessAsync)
            .WithName("ResetTenantAdminAccess")
            .WithSummary("Restablece el acceso de un administrador de una central")
            .WithDescription(
                "Solo PlatformAdmin. Genera una contraseña temporal nueva (se muestra una sola vez), borra la verificación " +
                "en dos pasos y los códigos de recuperación y cierra las sesiones del administrador. Responde 404 si el " +
                "usuario no es TenantAdmin de esa central.")
            .WriteEndpoint(AuthPolicies.Platform);

        return platform;
    }

    private static async Task<Ok<PagedResult<TenantResponse>>> ListAsync(
        PlatformTenantService service,
        CancellationToken cancellationToken,
        string? q = null,
        int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(q, PageRequest.Create(page, pageSize), cancellationToken));

    private static async Task<Results<Ok<TenantDetailResponse>, NotFound>> GetAsync(
        Guid id,
        PlatformTenantService service,
        CancellationToken cancellationToken) =>
        await service.GetAsync(id, cancellationToken) is { } tenant ? TypedResults.Ok(tenant) : TypedResults.NotFound();

    private static async Task<Created<CreateTenantResponse>> CreateAsync(
        CreateTenantRequest request,
        PlatformTenantService service,
        CancellationToken cancellationToken)
    {
        var created = await service.CreateAsync(request, cancellationToken);
        return TypedResults.Created($"/platform/tenants/{created.Tenant.Id}", created);
    }

    private static async Task<Results<Ok<TenantResponse>, NotFound>> UpdateAsync(
        Guid id,
        UpdateTenantRequest request,
        PlatformTenantService service,
        CancellationToken cancellationToken) =>
        await service.UpdateAsync(id, request, cancellationToken) is { } tenant ? TypedResults.Ok(tenant) : TypedResults.NotFound();

    private static async Task<Results<Ok<TemporaryPasswordResponse>, NotFound>> ResetAdminAccessAsync(
        Guid tenantId,
        Guid userId,
        TenantUserAccessService service,
        CancellationToken cancellationToken) =>
        await service.ResetAccessAsync(tenantId, userId, UserRole.TenantAdmin, cancellationToken) is { } reset
            ? TypedResults.Ok(reset)
            : TypedResults.NotFound();

    private static async Task<Results<Created<CreateUserResponse>, NotFound>> CreateAdminAsync(
        Guid id,
        TenantAdminRequest request,
        PlatformTenantService service,
        CancellationToken cancellationToken) =>
        await service.CreateAdminAsync(id, request, cancellationToken) is { } created
            ? TypedResults.Created($"/platform/tenants/{id}", created)
            : TypedResults.NotFound();
}
