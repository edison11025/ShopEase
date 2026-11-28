using ShopEase.Shared.Events;
using ShopEase.Server.Services;
using ShopEase.Shared.Exceptions;

namespace ShopEase.Server.Handlers;

public class UserRegisteredHandler : IMessageHandler<UserRegisteredEvent>
{
    public async Task HandleAsync(
        UserRegisteredEvent evt,
        CancellationToken cancellationToken)
    {
        // Console.WriteLine(
        //  $"Welcome Email Sent To {evt.Email}, {evt.UserName}");

        // throw new TemporaryFailureException(
        //    "SMTP server unavailable");
        
         throw new PermanentFailureException(
          "Email is invalid");
        
        // throw new Exception($"Message is failed to processed");
        // await Task.CompletedTask;    
    }
}