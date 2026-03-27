using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using ExpenseTracker.App.Models;
using ExpenseTracker.App.Services;
using ExpenseTracker.Contracts;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;

namespace ExpenseTracker.App.ViewModels;

public enum SyncProtocol { Rest, Grpc }

public sealed class MainPageViewModel : INotifyPropertyChanged
{
    private const string BaseUrlPreferenceKey = "expense_tracker_api_base_url";
    private const string ApiKeyPreferenceKey = RestSyncClient.ApiKeyPreferenceKey;
    private const string SyncProtocolPreferenceKey = "expense_tracker_sync_protocol";
    private const string LegacyBaseUrl = "https://localhost:7024";
    private const string DefaultBaseUrl = "http://localhost:5019";

#if DEBUG
    private const string DefaultApiKey = "dev-api-key-change-in-production";
#else
    private const string DefaultApiKey = "";
#endif

    private readonly ExpenseRepository _expenseRepository;

    private bool _initialized;
    private bool _isBusy;
    private string _syncStatus = "Offline mode ready";
    private decimal _totalAmount;
    private string _totalAmountText = "0.00";
    private int _pendingMutations;
    private Command<Guid>? _deleteExpenseCommand;

    public ObservableCollection<ExpenseListItemView> Expenses { get; } =
        new ObservableCollection<ExpenseListItemView>();

    public MainPageViewModel(ExpenseRepository expenseRepository)
    {
        _expenseRepository = expenseRepository;
        EnsureSyncDefaults();
    }

    public string ApiBaseUrl
    {
        get => Preferences.Get(BaseUrlPreferenceKey, DefaultBaseUrl);
        set
        {
            var normalized = string.IsNullOrWhiteSpace(value)
                ? DefaultBaseUrl
                : value.Trim();

            Preferences.Set(BaseUrlPreferenceKey, normalized);
            OnPropertyChanged();
        }
    }

    public string ApiKey
    {
        get => Preferences.Get(ApiKeyPreferenceKey, DefaultApiKey);
        set
        {
            Preferences.Set(ApiKeyPreferenceKey, value?.Trim() ?? string.Empty);
            OnPropertyChanged();
        }
    }

    public bool UseGrpc
    {
        get => Preferences.Get(SyncProtocolPreferenceKey, false);
        set
        {
            Preferences.Set(SyncProtocolPreferenceKey, value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(SyncProtocolLabel));
        }
    }

    public string SyncProtocolLabel => UseGrpc ? "gRPC-Web" : "REST";

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (_isBusy == value)
            {
                return;
            }

            _isBusy = value;
            OnPropertyChanged();
        }
    }

    public string SyncStatus
    {
        get => _syncStatus;
        private set
        {
            if (_syncStatus == value)
            {
                return;
            }

            _syncStatus = value;
            OnPropertyChanged();
        }
    }

    public decimal TotalAmount
    {
        get => _totalAmount;
        private set
        {
            if (_totalAmount == value)
            {
                return;
            }

            _totalAmount = value;
            OnPropertyChanged();
        }
    }

    public string TotalAmountText
    {
        get => _totalAmountText;
        private set
        {
            if (_totalAmountText == value)
            {
                return;
            }

            _totalAmountText = value;
            OnPropertyChanged();
        }
    }

    public int PendingMutations
    {
        get => _pendingMutations;
        private set
        {
            if (_pendingMutations == value)
            {
                return;
            }

            _pendingMutations = value;
            OnPropertyChanged();
        }
    }

    public Command<Guid> DeleteExpenseCommand => _deleteExpenseCommand ??= new Command<Guid>(async expenseId =>
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _expenseRepository.DeleteExpenseAsync(expenseId);
            SyncStatus = "Expense marked for delete (pending sync)";
            await RefreshAsync();
        }
        catch (Exception exception)
        {
            SyncStatus = $"Delete failed: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    });

    public async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        await RefreshAsync();
    }

    public async Task AddExpenseAsync(
        decimal amount,
        string currency,
        string category,
        string note,
        DateTime date)
    {
        if (amount <= 0)
        {
            throw new ArgumentException("Amount must be greater than zero.");
        }

        IsBusy = true;
        try
        {
            await _expenseRepository.AddExpenseAsync(amount, currency, category, note, date);
            SyncStatus = "Expense saved locally (pending sync)";
            await RefreshAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task SyncAsync()
    {
        IsBusy = true;
        try
        {
            var response = await _expenseRepository.SyncAsync(ApiBaseUrl);

            if (response.Conflicts.Count > 0)
            {
                SyncStatus =
                    $"Sync completed with {response.Conflicts.Count} conflict(s) at {response.ServerTimestampUtc:HH:mm:ss} UTC";
            }
            else
            {
                SyncStatus = $"Sync successful at {response.ServerTimestampUtc:HH:mm:ss} UTC";
            }

            await RefreshAsync();
        }
        catch (Exception exception)
        {
            SyncStatus = $"Sync failed: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RefreshAsync()
    {
        var snapshot = await _expenseRepository.LoadSnapshotAsync();
        var activeExpenses = snapshot.Expenses
            .Where(x => !x.IsDeleted)
            .OrderByDescending(x => x.SpentAtUtc)
            .ThenByDescending(x => x.UpdatedAtUtc)
            .ToArray();

        Expenses.Clear();

        foreach (var expense in activeExpenses)
        {
            Expenses.Add(new ExpenseListItemView
            {
                Id = expense.Id,
                Category = expense.Category,
                Note = expense.Note,
                AmountText = $"{expense.Amount:0.00} {expense.Currency}",
                DateText = expense.SpentAtUtc.ToLocalTime().ToString("dd MMM yyyy"),
                PendingSync = expense.PendingOperation != PendingOperation.None
            });
        }

        TotalAmount = activeExpenses.Sum(x => x.Amount);

        var currencyTotals = activeExpenses
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Currency) ? ExpenseRepository.DefaultCurrency : x.Currency)
            .OrderBy(g => g.Key)
            .Select(g => $"{g.Sum(x => x.Amount):0.00} {g.Key}")
            .ToArray();

        TotalAmountText = currencyTotals.Length > 0
            ? string.Join("  |  ", currencyTotals)
            : "0.00";

        PendingMutations = snapshot.Expenses.Count(x => x.PendingOperation != PendingOperation.None);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private static void EnsureSyncDefaults()
    {
        var currentBaseUrl = Preferences.Get(BaseUrlPreferenceKey, string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(currentBaseUrl) ||
            currentBaseUrl.Equals(LegacyBaseUrl, StringComparison.OrdinalIgnoreCase))
        {
            Preferences.Set(BaseUrlPreferenceKey, DefaultBaseUrl);
        }

        var currentApiKey = Preferences.Get(ApiKeyPreferenceKey, string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(currentApiKey) && !string.IsNullOrWhiteSpace(DefaultApiKey))
        {
            Preferences.Set(ApiKeyPreferenceKey, DefaultApiKey);
        }
    }
}
