using HouseApp.ViewModels;
using HouseApp.Services;

namespace HouseApp.Views;

public partial class HouseSearchPage : ContentPage
{
    private readonly AuthService _authService;
    private readonly IServiceProvider _serviceProvider;
    
    public HouseSearchPage(HouseSearchViewModel viewModel, AuthService authService, IServiceProvider serviceProvider)
    {
        InitializeComponent();
        BindingContext = viewModel;
        _authService = authService;
        _serviceProvider = serviceProvider;
    }

    private async void OnBackButtonClicked(object sender, EventArgs e)
    {
        var result = await DisplayAlert("Logout", "Are you sure you want to logout?", "Yes", "No");
        if (!result) return;
        
        // Logout the user
        await _authService.LogoutAsync();
        
        // Switch back to the main AppShell (login shell)
        var appShell = _serviceProvider.GetService<AppShell>();
        if (appShell != null)
        {
            Application.Current!.MainPage = appShell;
            await Shell.Current.GoToAsync("//login");
        }
    }
}
