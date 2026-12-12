using Microsoft.EntityFrameworkCore;

namespace PayLink.Infrastructure.Persistence;

public class PayLinkDbContext(DbContextOptions<PayLinkDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Each member adds an IEntityTypeConfiguration<T> class; they are picked up here.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PayLinkDbContext).Assembly);
    }
}