using System.Text;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;
using ShopEase.Shared.Events;
using System.Text.Json;
using ShopEase.Shared.Models;

namespace ShopEase.Server.Services;

public class RabbitMqTopologyInitializer
{

    public async Task InitializeAsync(CancellationToken stoppingToken)
    {
        var connectionFactory = new ConnectionFactory
        {
            HostName = "rabbitmq",
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
        };

        var cts =  new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var connection = await connectionFactory.CreateConnectionAsync(cts.Token);
        var channel = await connection.CreateChannelAsync();

        await channel.ExchangeDeclareAsync(
            exchange: "user-events",
            type: ExchangeType.Fanout,
            durable: true,
            cancellationToken: stoppingToken);

        await channel.ExchangeDeclareAsync(
            exchange: "user-events-dlx",
            type: ExchangeType.Direct,
            durable: true,
            cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: "user-events-dlq",
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        var args = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"]
            = "user-events-dlx",

            ["x-dead-letter-routing-key"]       // route using dlx pathway(exchange) into dlq queue
            = "user-events-dlq"
        };

    //await channel.QueueDeclareAsync(        // not used anymore
            //queue: "user-registration",
            //durable: true,
            //exclusive: false,
            //autoDelete: false,
            //arguments: args);    // before : null
    
        await channel.QueueDeclareAsync(
            queue: "email-queue",
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: args
        );

         await channel.QueueDeclareAsync(
            queue: "reward-queue",
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: args
        );

         await channel.QueueDeclareAsync(
            queue: "analytics-queue",
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: args
        );
        
        
        await channel.QueueBindAsync(
            queue: "user-events-dlq",
            exchange: "user-events-dlx",
            routingKey: "user-events-dlq",
            cancellationToken: stoppingToken);

        await channel.QueueBindAsync(
            queue: "email-queue",
            exchange: "user-events",
            routingKey: "");

        await channel.QueueBindAsync(
            queue: "analytics-queue",
            exchange: "user-events",
            routingKey: "");

        await channel.QueueBindAsync(
            queue: "reward-queue",
            exchange: "user-events",
            routingKey: "");    
      
    }
 
}