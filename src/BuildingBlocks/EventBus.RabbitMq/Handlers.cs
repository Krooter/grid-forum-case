using Microsoft.Extensions.DependencyInjection;

namespace Forum.EventBus.RabbitMq;

/// <summary>The message types a service handles; its queue is bound to exactly these.</summary>
public sealed class HandlerRegistry
{
    internal sealed record Route(Type MessageType, Func<IServiceProvider, IMessage, MessageContext, CancellationToken, Task> Invoke);

    private readonly Dictionary<string, Route> _routes = [];

    public IReadOnlyCollection<string> MessageTypes => _routes.Keys;

    internal bool TryGet(string type, out Route route) => _routes.TryGetValue(type, out route!);

    internal void Add<TMessage, THandler>()
        where TMessage : IMessage
        where THandler : class, IMessageHandler<TMessage> =>
        _routes[typeof(TMessage).Name] = new Route(
            typeof(TMessage),
            (services, message, context, ct) =>
                services.GetRequiredService<THandler>().HandleAsync((TMessage)message, context, ct));
}
