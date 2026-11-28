namespace ShopEase.Shared.Exceptions;

public class PermanentFailureException : Exception
{
    public PermanentFailureException(string message)
        : base(message)
    {
    }
}