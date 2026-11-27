using Forum.Contracts;
using Forum.EventBus.RabbitMq;
using Forum.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Reports.Application;
using Reports.Infrastructure.Repositories;

namespace Reports.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Everything reports-service needs from the outside: its database on EF Core with the
    /// migrations applied at startup, the repositories, and the event bus with the messages the
    /// service handles (spec/references/00-architecture.md §1).
    /// </summary>
    public static IServiceCollection AddReportsInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddForumPersistence<ReportsDbContext>(configuration);
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddScoped<IReportedUserRepository, ReportedUserRepository>();

        services.AddEventBus<ReportsDbContext>(configuration, "reports-service")
            .Handle<PostValidated, ReportSagaHandlers>()
            .Handle<PostValidationFailed, ReportSagaHandlers>()
            .Handle<ReportAssessed, ReportSagaHandlers>()
            .Handle<UserBlocked, ReportSagaHandlers>()
            .Handle<UserBlockFailed, ReportSagaHandlers>()
            .Handle<UserUnblocked, ReportSagaHandlers>();
        return services;
    }
}
