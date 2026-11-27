using Forum.Contracts;
using Forum.EventBus.RabbitMq;
using Forum.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Posts.Application;
using Posts.Infrastructure.Repositories;

namespace Posts.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Everything posts-service needs from the outside: its database on EF Core with the migrations
    /// applied at startup, the repositories, and the event bus with the messages the service
    /// handles (spec/features/02-posts.md §4 and §5).
    /// </summary>
    public static IServiceCollection AddPostsInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddForumPersistence<PostsDbContext>(configuration);
        services.AddScoped<IPostRepository, PostRepository>();
        services.AddScoped<IReplyRepository, ReplyRepository>();
        services.AddScoped<IBlockedAuthorRepository, BlockedAuthorRepository>();

        services.AddEventBus<PostsDbContext>(configuration, "posts-service")
            .Handle<ValidatePost, PostHandlers>()
            .Handle<UserBlocked, PostHandlers>()
            .Handle<UserUnblocked, PostHandlers>();
        return services;
    }
}
