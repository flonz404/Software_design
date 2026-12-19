namespace VyshBuild.Shared;

public sealed class ServiceException : Exception
{
    public int StatusCode
    {
        get;
    }
    public string Code
    {
        get;
    }

    public ServiceException(int statusCode, string code, string message) : base(message)
    {
        StatusCode = statusCode;
        Code = code;
    }
}
