using ExpenseTracker.App.ViewModels;

namespace ExpenseTracker.App;

public partial class MainPage : ContentPage
{
    private readonly MainPageViewModel _viewModel;
    private bool _loaded;

    public MainPage(MainPageViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = _viewModel;
        SpentAtPicker.Date = DateTime.Today;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        if (_loaded)
        {
            return;
        }

        _loaded = true;
        await _viewModel.InitializeAsync();
    }

    private async void OnAddExpenseClicked(object sender, EventArgs e)
    {
        if (!decimal.TryParse(AmountEntry.Text, out var amount) || amount <= 0)
        {
            await DisplayAlertAsync("Invalid amount", "Please enter a valid positive amount.", "OK");
            return;
        }

        try
        {
            await _viewModel.AddExpenseAsync(
                amount,
                CurrencyEntry.Text ?? "RSD",
                CategoryEntry.Text ?? "General",
                NoteEntry.Text ?? string.Empty,
                SpentAtPicker.Date ?? DateTime.Today);

            AmountEntry.Text = string.Empty;
            CategoryEntry.Text = string.Empty;
            NoteEntry.Text = string.Empty;
            CurrencyEntry.Text = "RSD";
            SpentAtPicker.Date = DateTime.Today;
        }
        catch (ArgumentException exception)
        {
            await DisplayAlertAsync("Validation", exception.Message, "OK");
        }
        catch (Exception exception)
        {
            await DisplayAlertAsync("Error", exception.Message, "OK");
        }
    }

    private async void OnSyncClicked(object sender, EventArgs e)
    {
        _viewModel.ApiBaseUrl = ApiBaseUrlEntry.Text ?? string.Empty;
        await _viewModel.SyncAsync();
    }
}

