using MiBus.Application.Platform.Bootstrap;
using MiBus.Domain.Identity;
using MiBus.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Infrastructure.Persistence;

public sealed class PlatformBootstrapDbContext(DbContextOptions<PlatformBootstrapDbContext> options)
    : DbContext(options), IPlatformBootstrapDbContext
{
    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfiguration(new UserConfiguration());
}
