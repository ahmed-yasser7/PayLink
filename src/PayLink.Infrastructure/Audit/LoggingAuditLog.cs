using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

using PayLink.Application.Audit;
using PayLink.Application.Events;

namespace PayLink.Infrastructure.Audit;

// Writes each audit entry to the application log as structured fields.
public sealed class LoggingAuditLog : IAuditLog
{
    private readonly ILogger<LoggingAuditLog> _logger;

    public LoggingAuditLog(ILogger<LoggingAuditLog> logger)
    {
        _logger = logger;
    }

    public void Write(AuditEntry entry) =>
        _logger.LogInformation("AUDIT {At} {Actor} {Action} {Subject} {Reason}",
            entry.At, entry.Actor, entry.Action, entry.Subject, entry.Reason);
}

public static class AuditServiceCollectionExtensions
{
    public static IServiceCollection AddAuditLog(this IServiceCollection services)
    {
        services.TryAddSingleton<IAuditLog, LoggingAuditLog>();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IEventHandler<PaymentStateChanged>, PaymentAuditHandler>());
        return services;
    }
}