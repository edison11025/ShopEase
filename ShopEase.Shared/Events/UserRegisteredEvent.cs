namespace ShopEase.Shared.Events;

public class UserRegisteredEvent
{
    public string Email { get; set; } = "";

    public string UserName { get; set; } = "";
}