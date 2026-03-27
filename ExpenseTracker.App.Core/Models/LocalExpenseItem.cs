using ExpenseTracker.Contracts;

namespace ExpenseTracker.App.Models;

public sealed class LocalExpenseItem
{
    public Guid Id { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string Category { get; set; } = "General";
    public string Note { get; set; } = string.Empty;
    public DateTimeOffset SpentAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public bool IsDeleted { get; set; }
    public PendingOperation PendingOperation { get; set; }
    public string ClientMutationId { get; set; } = string.Empty;
}
