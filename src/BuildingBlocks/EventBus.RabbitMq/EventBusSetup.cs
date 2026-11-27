using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Forum.EventBus.RabbitMq;

public static class EventBusSetup
{
    /// <summary>
    /// Adds the event bus of a service on its own context: the outbox as <see cref="IEventBus"/>,
    /// the dispatcher, and, unless <c>Messaging:Enabled=false</c>, the outbox publisher and the
    /// queue consumer. With messaging off only the dispatcher is there, which is how the service
    /// tests deliver messages by hand. The context's model must include <see cref="EventBusModel.AddEventBusTables"/>.
    /// </summary>
    public static EventBusBuilder AddEventBus<TDbContext>(this IServiceCollection services, IConfiguration configuration, string serviceName)
        where TDbContext : DbContext
    {
        var registry = new HandlerRegistry();
        services.AddSingleton(registry);
        services.AddScoped<IEventBus, OutboxEventBus<TDbContext>>();
        services.AddSingleton<IMessageDispatcher, MessageDispatcher<TDbContext>>();
        services.Configure<MessagingOptions>(options =>
        {
            configuration.GetSection("Messaging").Bind(options);
            options.Queue = serviceName;
        });

        if (configuration.GetValue("Messaging:Enabled", true))
        {
            services.AddSingleton<RabbitMqConnection>();
            services.AddSingleton<IBroker, RabbitMqBroker>();
            services.AddHostedService<OutboxPublisher<TDbContext>>();
            services.AddHostedService<RabbitMqConsumer>();
        }

        return new EventBusBuilder(services, registry);
    }
}

public sealed class EventBusBuilder(IServiceCollection services, HandlerRegistry registry)
{
    /// <summary>Routes <typeparamref name="TMessage"/> from the service's queue to <typeparamref name="THandler"/>.</summary>
    public EventBusBuilder Handle<TMessage, THandler>()
        where TMessage : IMessage
        where THandler : class, IMessageHandler<TMessage>
    {
        services.TryAddScoped<THandler>();
        registry.Add<TMessage, THandler>();
        return this;
    }
}
