namespace ExpenseTracker.App.Models;

public sealed class ExpenseListItemView
{
    public Guid Id { get; set; }
    public string Category { get; set; } = string.Empty;
    public string AmountText { get; set; } = string.Empty;
    public string DateText { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public bool PendingSync { get; set; }
}
