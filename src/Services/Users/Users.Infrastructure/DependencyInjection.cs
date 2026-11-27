using Forum.Contracts;
using Forum.EventBus.RabbitMq;
using Forum.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Users.Application;
using Users.Infrastructure.Repositories;
using Users.Infrastructure.Security;

namespace Users.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Everything users-service needs from the outside: its database on EF Core with the migrations
    /// applied at startup, the account repository, the password hasher, and the event bus with the
    /// one command the service handles (spec/references/00-architecture.md §1).
    /// </summary>
    public static IServiceCollection AddUsersInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddForumPersistence<UsersDbContext>(configuration);
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();

        services.AddEventBus<UsersDbContext>(configuration, "users-service")
            .Handle<BlockUser, BlockUserHandler>();
        return services;
    }
}
