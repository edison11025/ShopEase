using System.Text;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using ShopEase.Server.Handlers;

namespace ShopEase.Server.Services;

public interface IMessageHandler<UserRegisteredEvent> 
{
    Task HandleAsync(
        UserRegisteredEvent message,
        CancellationToken cancellationToken);
}