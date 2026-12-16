namespace Bridgeway.Web.Services.Accounts;

public enum AccountFailure
{
    /// <summary>The acting account is missing, suspended or not allowed to create this kind of account.</summary>
    Forbidden,
    /// <summary>An entry is missing or not valid. The message names the field.</summary>
    Invalid,
    /// <summary>The email, reference ID or student ID already belongs to another record.</summary>
    Duplicate,
    /// <summary>A college or supervisor named in the request does not exist or is not usable.</summary>
    NotFound,
    /// <summary>The record changed since it was read. Nothing was saved.</summary>
    Conflict
}

/// <summary>What was created. Ids are database keys, never credentials.</summary>
public sealed record CreatedAccount(Guid UserId, Guid? OrganizationId, Guid? ProfileId, string? StaffNumber);

public sealed class AccountResult
{
    private AccountResult() { }

    public bool Succeeded { get; private init; }
    public AccountFailure? Failure { get; private init; }
    public string Message { get; private init; } = "";
    public CreatedAccount? Account { get; private init; }

    public static AccountResult Success(CreatedAccount account) => new() { Succeeded = true, Account = account };
    public static AccountResult Fail(AccountFailure failure, string message) => new() { Failure = failure, Message = message };
}
