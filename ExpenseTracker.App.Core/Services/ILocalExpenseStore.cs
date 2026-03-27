using ExpenseTracker.App.Models;

namespace ExpenseTracker.App.Services;

public interface ILocalExpenseStore
{
    Task<LocalStoreSnapshot> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(LocalStoreSnapshot snapshot, CancellationToken cancellationToken = default);
}
