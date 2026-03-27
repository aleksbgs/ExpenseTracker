using System.Text.Json;
using ExpenseTracker.App.Models;
using Microsoft.Maui.Storage;

namespace ExpenseTracker.App.Services;

public sealed class FileLocalExpenseStore : ILocalExpenseStore
{
    private readonly string _filePath;
    private readonly JsonSerializerOptions _jsonSerializerOptions;
    private readonly SemaphoreSlim _mutex = new(1, 1);

    public FileLocalExpenseStore()
    {
        _filePath = Path.Combine(FileSystem.AppDataDirectory, "expense-state.json");
        _jsonSerializerOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = true
        };
    }

    public async Task<LocalStoreSnapshot> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _mutex.WaitAsync(cancellationToken);

        try
        {
            if (!File.Exists(_filePath))
            {
                return CreateDefaultSnapshot();
            }

            var json = await File.ReadAllTextAsync(_filePath, cancellationToken);
            var snapshot = JsonSerializer.Deserialize<LocalStoreSnapshot>(json, _jsonSerializerOptions);

            return NormalizeSnapshot(snapshot);
        }
        catch
        {
            return CreateDefaultSnapshot();
        }
        finally
        {
            _mutex.Release();
        }
    }

    public async Task SaveAsync(LocalStoreSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeSnapshot(snapshot);
        var json = JsonSerializer.Serialize(normalized, _jsonSerializerOptions);
        var directoryPath = Path.GetDirectoryName(_filePath);

        if (!string.IsNullOrWhiteSpace(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        await _mutex.WaitAsync(cancellationToken);

        try
        {
            await File.WriteAllTextAsync(_filePath, json, cancellationToken);
        }
        finally
        {
            _mutex.Release();
        }
    }

    private static LocalStoreSnapshot NormalizeSnapshot(LocalStoreSnapshot? snapshot)
    {
        var safeSnapshot = snapshot ?? CreateDefaultSnapshot();

        if (string.IsNullOrWhiteSpace(safeSnapshot.UserId))
        {
            safeSnapshot.UserId = GetOrCreateUserId();
        }

        safeSnapshot.Expenses ??= new List<LocalExpenseItem>();

        return safeSnapshot;
    }

    private static LocalStoreSnapshot CreateDefaultSnapshot()
    {
        return new LocalStoreSnapshot
        {
            UserId = GetOrCreateUserId(),
            Expenses = new List<LocalExpenseItem>()
        };
    }

    private static string GetOrCreateUserId()
    {
        const string key = "expense_tracker_user_id";
        var userId = Preferences.Get(key, string.Empty);

        if (!string.IsNullOrWhiteSpace(userId))
        {
            return userId;
        }

        userId = $"user-{Guid.NewGuid():N}";
        Preferences.Set(key, userId);

        return userId;
    }
}
