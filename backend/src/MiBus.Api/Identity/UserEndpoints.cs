using MiBus.Api.Administration;
using MiBus.Api.Auth;
using MiBus.Application.Common;
using MiBus.Application.Identity.Users;
using MiBus.Application.Platform;
using MiBus.Application.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Identity;

internal static class UserEndpoints
{
    public const string Tag = "Users";

    public static RouteGroupBuilder MapUserEndpoints(this RouteGroupBuilder admin)
    {
        var group = admin.MapGroup("/users").WithTags(Tag).RequireAuthorization(AuthPolicies.TenantAdmin);

        group.MapGet(string.Empty, ListAsync)
            .WithName("ListUsers")
            .WithSummary("Lista los usuarios del panel de la central")
            .WithDescription("Solo TenantAdmin. Paginado (page, pageSize hasta 100). q busca por correo o nombre.")
            .ReadEndpoint();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetUser")
            .WithSummary("Devuelve un usuario de la central")
            .WithDescription("Solo TenantAdmin.")
            .ReadEndpoint();

        group.MapPost(string.Empty, CreateAsync)
            .WithName("CreateUser")
            .WithSummary("Registra un usuario del panel y genera su contraseña temporal")
            .WithDescription(
                "Solo TenantAdmin; rol TenantAdmin o TenantOperator. Devuelve la contraseña temporal una sola vez. " +
                "En su primer ingreso el usuario la cambia y configura la verificación en dos pasos.")
            .WriteEndpoint<CreateUserRequest>();

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateUser")
            .WithSummary("Actualiza el nombre, el rol o el estado de un usuario")
            .WithDescription(
                "Solo TenantAdmin. Responde 409 si deja a la central sin un TenantAdmin activo o si el usuario intenta " +
                "cambiar su propio rol o deshabilitarse. Cambiar el rol o deshabilitar cierra las sesiones del usuario. " +
                "Exige la version que devolvió el GET; si el usuario cambió antes (también por un ingreso suyo), " +
                "409 concurrency-conflict.")
            .WriteEndpoint<UpdateUserRequest>();

        group.MapPost("/{id:guid}/reset-access", ResetAccessAsync)
            .WithName("ResetUserAccess")
            .WithSummary("Restablece el acceso de un usuario")
            .WithDescription(
                "Solo TenantAdmin. Genera una contraseña temporal nueva (se muestra una sola vez), borra la verificación " +
                "en dos pasos y los códigos de recuperación y cierra las sesiones del usuario. No se aplica a uno mismo.")
            .WriteEndpoint();

        return admin;
    }

    private static async Task<Ok<PagedResult<UserResponse>>> ListAsync(
        TenantUserService service,
        CancellationToken cancellationToken,
        string? q = null,
        int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(q, PageRequest.Create(page, pageSize), cancellationToken));

    private static async Task<Results<Ok<UserResponse>, NotFound>> GetAsync(
        Guid id,
        TenantUserService service,
        CancellationToken cancellationToken) =>
        await service.GetAsync(id, cancellationToken) is { } user ? TypedResults.Ok(user) : TypedResults.NotFound();

    private static async Task<Created<CreateUserResponse>> CreateAsync(
        CreateUserRequest request,
        TenantUserService service,
        CancellationToken cancellationToken)
    {
        var created = await service.CreateAsync(request, cancellationToken);
        return TypedResults.Created($"/admin/users/{created.User.Id}", created);
    }

    private static async Task<Results<Ok<UserResponse>, NotFound>> UpdateAsync(
        Guid id,
        UpdateUserRequest request,
        TenantUserService service,
        CancellationToken cancellationToken) =>
        await service.UpdateAsync(id, request, cancellationToken) is { } user ? TypedResults.Ok(user) : TypedResults.NotFound();

    private static async Task<Results<Ok<TemporaryPasswordResponse>, NotFound>> ResetAccessAsync(
        Guid id,
        TenantUserAccessService service,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId
            ?? throw new InvalidOperationException("Restablecer el acceso requiere una central resuelta.");
        return await service.ResetAccessAsync(tenantId, id, null, cancellationToken) is { } reset
            ? TypedResults.Ok(reset)
            : TypedResults.NotFound();
    }
}
