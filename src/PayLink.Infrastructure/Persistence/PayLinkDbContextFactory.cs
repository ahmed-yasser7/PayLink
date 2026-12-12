using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PayLink.Infrastructure.Persistence;

public class PayLinkDbContextFactory : IDesignTimeDbContextFactory<PayLinkDbContext>
{
    public PayLinkDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
                 ?? "Server=localhost,1433;Database=PayLink;User Id=sa;Password=unused;TrustServerCertificate=True"; var options = new DbContextOptionsBuilder<PayLinkDbContext>().UseSqlServer(cs).Options;
        return new PayLinkDbContext(options);
    }
}