using System.Text;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;
using ShopEase.Shared.Events;
using System.Text.Json;
using ShopEase.Shared.Models;

namespace ShopEase.Server.Services;

public class RabbitMqPublisher
{
    public async Task PublishAsync(UserRegisteredEvent evt)
    {
        var message = JsonSerializer.Serialize(evt); // serialize the object first
        var factory = new ConnectionFactory                     // create object factory connection
        {
            HostName = "rabbitmq",
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
        };

        var cts =  new CancellationTokenSource(TimeSpan.FromSeconds(10));
        
        using var connection = await factory.CreateConnectionAsync(cts.Token);   // create connection      
        
        using var channel = await connection.CreateChannelAsync();  // create channel
    
        var body = Encoding.UTF8.GetBytes(message);          // create the body in the message
        bool mandatory = true;  

        await channel.BasicPublishAsync(        // publish the message into the queue in the RabbitMQ server
            exchange: "user-events", 
            routingKey: "",       // value "" to enabled fanout. the value before : user-registration
            mandatory: mandatory,     
            basicProperties: new BasicProperties { Persistent = true },
            cancellationToken: default, 
            body: body                                    // body which contains the message
            );           

        
        Console.WriteLine($"################ SENT TO {evt.Email} ################");
    }
}