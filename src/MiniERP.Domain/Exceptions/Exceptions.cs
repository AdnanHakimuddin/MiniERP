using System.Globalization;

namespace MiniERP.Domain.Exceptions;

/// <summary>A business rule was violated (maps to HTTP 422).</summary>
public class DomainException : Exception
{
    public DomainException(string message) : base(message) { }
}

public sealed class UnbalancedJournalEntryException : DomainException
{
    public decimal TotalDebit { get; }
    public decimal TotalCredit { get; }

    public UnbalancedJournalEntryException(decimal totalDebit, decimal totalCredit)
        : base($"Journal entry is not balanced: debits {totalDebit.ToString("0.00", CultureInfo.InvariantCulture)} " +
               $"do not equal credits {totalCredit.ToString("0.00", CultureInfo.InvariantCulture)}.")
    {
        TotalDebit = totalDebit;
        TotalCredit = totalCredit;
    }
}

/// <summary>The requested resource does not exist (HTTP 404).</summary>
public sealed class NotFoundException : Exception
{
    public NotFoundException(string entity, object key) : base($"{entity} '{key}' was not found.") { }
}

/// <summary>The request conflicts with current state, e.g. a duplicate code (HTTP 409).</summary>
public sealed class ConflictException : Exception
{
    public ConflictException(string message) : base(message) { }
}

/// <summary>Credentials or refresh token are invalid (HTTP 401).</summary>
public sealed class AuthenticationFailedException : Exception
{
    public AuthenticationFailedException(string message) : base(message) { }
}
