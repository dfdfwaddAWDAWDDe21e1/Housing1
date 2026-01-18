using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HouseApp.Models;
using HouseApp.Services;
using System.Collections.ObjectModel;

namespace HouseApp.ViewModels;

public partial class HomeViewModel : ObservableObject
{
    private readonly AuthService _authService;
    private readonly HouseService _houseService;
    private readonly PaymentService _paymentService;

    [ObservableProperty]
    private string dayName = DateTime.Now.ToString("dddd");

    [ObservableProperty]
    private string fullDate = DateTime.Now.ToString("d MMMM yyyy");

    [ObservableProperty]
    private House? currentHouse;

    [ObservableProperty]
    private ObservableCollection<Payment> payments = new();

    [ObservableProperty]
    private Payment? nextPayment;

    // Notify UI when NextPayment changes
    partial void OnNextPaymentChanged(Payment? value)
    {
        OnPropertyChanged(nameof(HasNextPayment));
        OnPropertyChanged(nameof(HasNoNextPayment));
        OnPropertyChanged(nameof(NextPaymentAmount));
        OnPropertyChanged(nameof(NextPaymentStatus));
        OnPropertyChanged(nameof(NextPaymentDueDate));
        OnPropertyChanged(nameof(DaysUntilDue));
        OnPropertyChanged(nameof(IsOverdue));
        OnPropertyChanged(nameof(DaysUntilDueText));
        OnPropertyChanged(nameof(StatusColor));
        OnPropertyChanged(nameof(StatusText));
    }

    [ObservableProperty]
    private decimal totalDue;

    [ObservableProperty]
    private bool isLoading;

    // Helper properties for UI bindings
    public bool HasNextPayment => NextPayment != null;
    public bool HasNoNextPayment => NextPayment == null;
    public string NextPaymentAmount => NextPayment != null ? $"€{NextPayment.Amount:N2}" : "€0.00";
    public string NextPaymentStatus => NextPayment?.Status.ToString() ?? "No Payment";
    public string NextPaymentDueDate => NextPayment != null ? $"Due: {NextPayment.DueDate:MMM dd}" : "No due date";
    
    // New computed properties for days until due
    public int DaysUntilDue => NextPayment != null 
        ? (NextPayment.DueDate.Date - DateTime.Now.Date).Days 
        : 0;

    public bool IsOverdue => NextPayment != null 
        && NextPayment.DueDate.Date < DateTime.Now.Date 
        && NextPayment.Status == PaymentStatus.Pending;

    public string DaysUntilDueText => NextPayment == null 
        ? "" 
        : IsOverdue 
            ? $"Overdue by {Math.Abs(DaysUntilDue)} days" 
            : DaysUntilDue == 0 
                ? "Due today" 
                : $"Due in {DaysUntilDue} days";

    public Color StatusColor => NextPayment == null 
        ? Colors.Gray 
        : NextPayment.Status == PaymentStatus.Completed 
            ? Color.FromArgb("#10B981") // Green
            : IsOverdue 
                ? Color.FromArgb("#EF4444") // Red
                : Color.FromArgb("#F59E0B"); // Orange/Yellow

    public string StatusText => NextPayment == null 
        ? "No Payment" 
        : NextPayment.Status == PaymentStatus.Completed 
            ? "Paid" 
            : IsOverdue 
                ? "Overdue" 
                : "Pending";

    public HomeViewModel(AuthService authService, HouseService houseService, PaymentService paymentService)
    {
        _authService = authService;
        _houseService = houseService;
        _paymentService = paymentService;
    }

    public async Task InitializeAsync()
    {
        await LoadDataAsync();
    }

    [RelayCommand]
    private async Task LoadDataAsync()
    {
        IsLoading = true;

        try
        {
            var studentId = await _authService.GetCurrentUserIdAsync();
            System.Diagnostics.Debug.WriteLine($"[HomePage] Loading data for student ID: {studentId}");
            
            CurrentHouse = await _houseService.GetStudentHouseAsync(studentId);
            System.Diagnostics.Debug.WriteLine($"[HomePage] Current house: {CurrentHouse?.Name ?? "None"}");
            
            var paymentsList = await _paymentService.GetStudentPaymentsAsync(studentId);
            System.Diagnostics.Debug.WriteLine($"[HomePage] Total payments received: {paymentsList?.Count() ?? 0}");
            
            Payments.Clear();
            foreach (var payment in paymentsList)
            {
                System.Diagnostics.Debug.WriteLine($"[HomePage] Payment: ID={payment.Id}, Amount={payment.Amount}, Status={payment.Status}, DueDate={payment.DueDate}");
                
                // Include all payments, not just pending ones
                Payments.Add(payment);
            }

            // Get next payment (prioritize pending, then upcoming)
            NextPayment = Payments
                .Where(p => p.Status == PaymentStatus.Pending)
                .OrderBy(p => p.DueDate)
                .FirstOrDefault();
            
            if (NextPayment == null)
            {
                // If no pending, show next completed payment as reference
                NextPayment = Payments
                    .OrderByDescending(p => p.DueDate)
                    .FirstOrDefault();
            }
            
            System.Diagnostics.Debug.WriteLine($"[HomePage] Next payment: {NextPayment?.Id ?? 0}, Amount: {NextPayment?.Amount ?? 0}, Status: {NextPayment?.Status}");
            
            TotalDue = Payments.Where(p => p.Status == PaymentStatus.Pending).Sum(p => p.Amount);
            System.Diagnostics.Debug.WriteLine($"[HomePage] Total due: {TotalDue}");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[HomePage] Error loading data: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"[HomePage] Stack trace: {ex.StackTrace}");
            await Application.Current!.MainPage!.DisplayAlert("Error", $"Failed to load data: {ex.Message}", "OK");
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task NavigateToPayment()
    {
        if (NextPayment != null)
        {
            await Shell.Current.GoToAsync($"payment?paymentId={NextPayment.Id}");
        }
    }
}
