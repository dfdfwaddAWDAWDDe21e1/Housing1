using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HouseApp.Services;
using HouseApp.Models;
using HouseApp.DTOs;
using System.Collections.ObjectModel;

namespace HouseApp.ViewModels;

public partial class ChatViewModel : ObservableObject
{
    private readonly ChatService _chatService;
    private readonly ApiService _apiService;
    private int _currentHouseId;
    private int _currentUserId;

    [ObservableProperty]
    private ObservableCollection<ChatMessageViewModel> messages = new();

    [ObservableProperty]
    private string newMessage = string.Empty;

    [ObservableProperty]
    private string connectionStatus = "Connecting...";

    [ObservableProperty]
    private bool isConnected;

    [ObservableProperty]
    private string houseName = string.Empty;

    [ObservableProperty]
    private bool hasNoMessages = true;

    public ChatViewModel(ChatService chatService, ApiService apiService)
    {
        _chatService = chatService;
        _apiService = apiService;
        
        // Don't subscribe in constructor - do it in InitializeChat after we have the user ID
        
        _ = InitializeChat();
    }

    private async Task InitializeChat()
    {
        try
        {
            // Get current user ID FIRST
            var userIdString = await SecureStorage.GetAsync(Constants.UserIdKey);
            _currentUserId = int.Parse(userIdString ?? "0");

            System.Diagnostics.Debug.WriteLine($"[Chat] Initializing chat for user ID: {_currentUserId}");

            if (_currentUserId == 0)
            {
                ConnectionStatus = "Not logged in";
                System.Diagnostics.Debug.WriteLine("[Chat] User ID is 0 - not logged in");
                return;
            }

            // NOW subscribe to events after we have the correct user ID
            _chatService.MessageReceived -= OnMessageReceived; // Unsubscribe first to avoid duplicates
            _chatService.ConnectionStatusChanged -= HandleConnectionStatusChanged;
            
            _chatService.MessageReceived += OnMessageReceived;
            _chatService.ConnectionStatusChanged += HandleConnectionStatusChanged;

            // Get user's house
            try
            {
                System.Diagnostics.Debug.WriteLine($"[Chat] Fetching house for student {_currentUserId}");
                var houseTenant = await _apiService.GetAsync<HouseTenantDto>($"/api/houses/student/{_currentUserId}/house");
                
                if (houseTenant != null && houseTenant.HouseId > 0)
                {
                    _currentHouseId = houseTenant.HouseId;
                    HouseName = houseTenant.HouseName;

                    System.Diagnostics.Debug.WriteLine($"[Chat] House found - ID: {_currentHouseId}, Name: {HouseName}");

                    // Connect to SignalR
                    System.Diagnostics.Debug.WriteLine("[Chat] Connecting to SignalR...");
                    await _chatService.InitializeAsync();
                    
                    if (_chatService.IsConnected)
                    {
                        System.Diagnostics.Debug.WriteLine($"[Chat] Connected to SignalR. Joining house {_currentHouseId} chat...");
                        await _chatService.JoinHouseChat(_currentHouseId);
                        System.Diagnostics.Debug.WriteLine($"[Chat] Successfully joined house {_currentHouseId} chat group");
                        
                        // Load previous messages from database
                        await LoadPreviousMessages();
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine("[Chat] Failed to connect to SignalR");
                        ConnectionStatus = "Connection failed";
                        IsConnected = false;
                    }
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("[Chat] User is not assigned to a house");
                    ConnectionStatus = "Not assigned to a house";
                    IsConnected = false;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Chat] Error getting house: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"[Chat] Stack trace: {ex.StackTrace}");
                ConnectionStatus = "Not assigned to a house";
                IsConnected = false;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Chat] Initialization error: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"[Chat] Stack trace: {ex.StackTrace}");
            ConnectionStatus = $"Error: {ex.Message}";
            IsConnected = false;
        }
    }

    [RelayCommand]
    private async Task LoadPreviousMessages()
    {
        if (_currentHouseId <= 0) return;

        try
        {
            System.Diagnostics.Debug.WriteLine($"Loading messages for house {_currentHouseId}");

            var messagesList = await _apiService.GetAsync<List<MessageDto>>($"/api/houses/{_currentHouseId}/messages");
            
            System.Diagnostics.Debug.WriteLine($"Loaded {messagesList?.Count ?? 0} messages");

            if (messagesList != null && messagesList.Any())
            {
                Messages.Clear();
                
                foreach (var msg in messagesList.OrderBy(m => m.Timestamp))
                {
                    System.Diagnostics.Debug.WriteLine($"Message: {msg.SenderName}: {msg.MessageText}");
                    
                    Messages.Add(new ChatMessageViewModel
                    {
                        Id = msg.Id,
                        SenderId = msg.SenderId,
                        SenderName = msg.SenderName,
                        MessageText = msg.MessageText,
                        Timestamp = msg.Timestamp,
                        IsFromCurrentUser = msg.SenderId == _currentUserId
                    });
                }

                HasNoMessages = false;
            }
            else
            {
                Messages.Clear();
                HasNoMessages = true;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error loading messages: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"Stack trace: {ex.StackTrace}");
        }
    }

    private void OnMessageReceived(ChatMessage message)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            System.Diagnostics.Debug.WriteLine($"[Chat] Message received via SignalR:");
            System.Diagnostics.Debug.WriteLine($"  - ID: {message.Id}");
            System.Diagnostics.Debug.WriteLine($"  - Sender ID: {message.SenderId}");
            System.Diagnostics.Debug.WriteLine($"  - Sender Name: {message.SenderName}");
            System.Diagnostics.Debug.WriteLine($"  - Text: {message.MessageText}");
            System.Diagnostics.Debug.WriteLine($"  - Stored Current User ID: {_currentUserId}");
            System.Diagnostics.Debug.WriteLine($"  - Comparison result: {message.SenderId} == {_currentUserId} = {message.SenderId == _currentUserId}");

            // Check if message already exists (avoid duplicates)
            var existingMessage = Messages.FirstOrDefault(m => m.Id == message.Id && message.Id > 0);
            if (existingMessage != null)
            {
                System.Diagnostics.Debug.WriteLine($"[Chat] Message {message.Id} already exists, skipping duplicate");
                return;
            }

            bool isFromMe = message.SenderId == _currentUserId;
            System.Diagnostics.Debug.WriteLine($"[Chat] IsFromCurrentUser will be set to: {isFromMe}");

            var newMessage = new ChatMessageViewModel
            {
                Id = message.Id,
                SenderId = message.SenderId,
                SenderName = message.SenderName,
                MessageText = message.MessageText,
                Timestamp = message.Timestamp,
                IsFromCurrentUser = isFromMe
            };

            Messages.Add(newMessage);
            System.Diagnostics.Debug.WriteLine($"[Chat] Added message to UI. Total messages: {Messages.Count}");
            System.Diagnostics.Debug.WriteLine($"[Chat] Message UI properties - SenderID: {newMessage.SenderId}, IsFromCurrentUser: {newMessage.IsFromCurrentUser}");

            HasNoMessages = false;
        });
    }

    private void HandleConnectionStatusChanged(string status)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            ConnectionStatus = status;
            IsConnected = status == "Connected";
            System.Diagnostics.Debug.WriteLine($"Connection status: {status}");
        });
    }

    [RelayCommand]
    private async Task SendMessage()
    {
        if (string.IsNullOrWhiteSpace(NewMessage))
        {
            System.Diagnostics.Debug.WriteLine("[Chat] Cannot send empty message");
            return;
        }

        if (!_chatService.IsConnected)
        {
            System.Diagnostics.Debug.WriteLine("[Chat] Not connected to SignalR");
            await Shell.Current.DisplayAlert("Error", "Not connected to chat. Please wait...", "OK");
            return;
        }

        if (_currentHouseId <= 0)
        {
            System.Diagnostics.Debug.WriteLine("[Chat] No house ID available");
            await Shell.Current.DisplayAlert("Error", "You are not assigned to a house yet.", "OK");
            return;
        }

        var messageText = NewMessage;
        
        try
        {
            NewMessage = string.Empty; // Clear input immediately

            System.Diagnostics.Debug.WriteLine($"[Chat] Sending message:");
            System.Diagnostics.Debug.WriteLine($"  - User ID: {_currentUserId}");
            System.Diagnostics.Debug.WriteLine($"  - House ID: {_currentHouseId}");
            System.Diagnostics.Debug.WriteLine($"  - Text: {messageText}");

            await _chatService.SendMessageAsync(_currentHouseId, messageText);
            
            System.Diagnostics.Debug.WriteLine("[Chat] Message sent successfully via SignalR");
            System.Diagnostics.Debug.WriteLine("[Chat] Waiting for ReceiveMessage callback from server...");
            
            // Message will be received via SignalR callback
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Chat] Error sending message: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"[Chat] Stack trace: {ex.StackTrace}");
            await Shell.Current.DisplayAlert("Error", $"Failed to send: {ex.Message}", "OK");
            
            // Only restore if user hasn't typed a new message
            if (string.IsNullOrEmpty(NewMessage))
            {
                NewMessage = messageText;
            }
        }
    }
}

// Message ViewModel for UI binding
public partial class ChatMessageViewModel :  ObservableObject
{
    [ObservableProperty]
    private int id;

    [ObservableProperty]
    private int senderId;

    [ObservableProperty]
    private string senderName = string.Empty;

    [ObservableProperty]
    private string messageText = string.Empty;

    [ObservableProperty]
    private DateTime timestamp;

    [ObservableProperty]
    private bool isFromCurrentUser;
}