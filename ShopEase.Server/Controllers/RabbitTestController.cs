using Microsoft.AspNetCore.Mvc;
using ShopEase.Server.Services;
using ShopEase.Shared.Events;
using ShopEase.Server.Data;

namespace ShopEase.Server.Controllers;

[ApiController]
[Route("api/rabbit")]
public class RabbitTestController : ControllerBase
{
    private readonly RabbitMqPublisher _publisher;
    private readonly ShopDbContext _context;

    public RabbitTestController(RabbitMqPublisher publisher, ShopDbContext context)
    {
        _publisher = publisher;
        _context = context;

    }

    [HttpPost]
    public async Task<IActionResult> Send()
    {
        var evt = new UserRegisteredEvent      // object creation
        {
            Email = "mike@gmail.com", 
            UserName = "Mike"
        };
        
        await _publisher.PublishAsync(evt);        // then publish to RabbitMQ queue
        return Ok();
    }
}