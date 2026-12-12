using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using PayLink.Infrastructure.Persistence;

namespace PayLink.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<PayLinkDbContext>(o =>
            o.UseSqlServer(config.GetConnectionString("Default"),
                sql => sql.EnableRetryOnFailure()));
        return services;
    }
}