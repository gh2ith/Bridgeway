namespace Bridgeway.Web.Services.Accounts;

/// <summary>The result of an account-management operation that returns data.</summary>
public sealed class Outcome<T>
{
    private Outcome() { }

    public bool Succeeded { get; private init; }
    public AccountFailure? Failure { get; private init; }
    public string Message { get; private init; } = "";
    public T? Value { get; private init; }

    public static Outcome<T> Ok(T value) => new() { Succeeded = true, Value = value };
    /// <summary>A failure can still carry data, such as the list of rows that need attention.</summary>
    public static Outcome<T> Fail(AccountFailure failure, string message, T? value = default) => new() { Failure = failure, Message = message, Value = value };
}
