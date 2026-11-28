using System.Text;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using ShopEase.Shared.Events;
using System.Text.Json;
using ShopEase.Server.Data;
using ShopEase.Server.Handlers;
using ShopEase.Shared.Exceptions;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.VisualBasic;

namespace ShopEase.Server.Services;
public class AnalyticsConsumer : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;    
    public AnalyticsConsumer(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {       
        
        var factory = new ConnectionFactory
        {
            HostName = "rabbitmq",
        };

        var connection =
            await factory.CreateConnectionAsync(            // create connection to RabbitMQ
                cancellationToken: stoppingToken);

        var channel =
            await connection.CreateChannelAsync(            // create channel inside the connection
                cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);

        consumer.ReceivedAsync += async (
            sender,
            eventArgs) =>            
        {
            try
            {
            var body = eventArgs.Body.ToArray();
            var message = Encoding.UTF8.GetString(body);
            var evt = JsonSerializer.Deserialize<UserRegisteredEvent>(message);
            
           
            if (evt is not null)
            {
                using var scope = _scopeFactory.CreateScope();
                 var handler = scope.ServiceProvider.GetRequiredService<IMessageHandler<UserRegisteredEvent>>();
            try
                {
                    await handler.HandleAsync(evt, stoppingToken);  // not used because handler not created yet
                    Console.WriteLine("======ANALYTICS EVENT CREATED");          
                    await channel.BasicAckAsync(                    // tell the broker to remove the copy of the message in the queue
                        deliveryTag: eventArgs.DeliveryTag,
                        multiple: false,
                        cancellationToken: stoppingToken
                        );
                }
            catch (TemporaryFailureException ex)
                {
                    Console.WriteLine(
                            $"=======TEMPORARY FAILURE In Analytics: {ex.Message}");
                    await channel.BasicNackAsync(
                        deliveryTag: eventArgs.DeliveryTag, 
                        multiple : false, 
                        requeue: true, 
                        cancellationToken: stoppingToken
                        );
                }

            catch (PermanentFailureException ex)
                {
                    Console.WriteLine(
                            $"==========PERMANENT FAILURE in Analytics: {ex.Message}");
                    await channel.BasicNackAsync(
                        deliveryTag: eventArgs.DeliveryTag, 
                        multiple : false, 
                        requeue: false, 
                        cancellationToken: stoppingToken
                        );
                }
            
             };      
            }
            catch(Exception ex)
            {
                Console.WriteLine($"=========ReceivedAsync ERROR: {ex}");
            }
         
       };
   
        await channel.BasicConsumeAsync(                    // listening to a queue
            queue: "analytics-queue",
            autoAck: false,                                 // when receiving a message, dont tell the broker yet.
            consumer: consumer,                             // this line call back the event handler procedure
            cancellationToken: stoppingToken);        
     }
        
    }



