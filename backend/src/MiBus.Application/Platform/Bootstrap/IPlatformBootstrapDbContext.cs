using MiBus.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Platform.Bootstrap;

public interface IPlatformBootstrapDbContext
{
    DbSet<User> Users { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
