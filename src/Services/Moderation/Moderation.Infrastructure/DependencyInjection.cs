using Forum.Contracts;
using Forum.EventBus.RabbitMq;
using Forum.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moderation.Application;
using Moderation.Infrastructure.Assessors;
using Moderation.Infrastructure.Repositories;

namespace Moderation.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Everything moderation-service needs from the outside: its database on EF Core with the
    /// migrations applied at startup, the repositories, the assessor its configuration selects
    /// (spec/features/05-moderation.md §2), and the event bus with the message the service handles.
    /// </summary>
    public static IServiceCollection AddModerationInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddForumPersistence<ModerationDbContext>(configuration);
        services.AddScoped<IRuleRepository, RuleRepository>();
        services.AddScoped<IAssessmentRepository, AssessmentRepository>();
        services.AddAssessor(configuration);

        services.AddEventBus<ModerationDbContext>(configuration, "moderation-service")
            .Handle<AssessReport, AssessReportHandler>();
        return services;
    }
}
