namespace ExpenseTracker.App.Models;

public sealed class LocalStoreSnapshot
{
    public string UserId { get; set; } = string.Empty;
    public DateTimeOffset? LastServerTimestampUtc { get; set; }
    public List<LocalExpenseItem> Expenses { get; set; } = new List<LocalExpenseItem>();
}
