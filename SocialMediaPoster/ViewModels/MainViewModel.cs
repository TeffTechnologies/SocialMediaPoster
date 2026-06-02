using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SocialMediaPoster.Data;
using SocialMediaPoster.Models;
using SocialMediaPoster.Services;

namespace SocialMediaPoster.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly PostSchedulerEngine _scheduler;

    public ObservableCollection<PlatformModel> AvailablePlatforms { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectPlatformCommand))]
    private PlatformModel? _selectedPlatform;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SchedulePostCommand))]
    private string _postText = string.Empty;

    [ObservableProperty]
    private DateTime _selectedDate = DateTime.Now;

    [ObservableProperty]
    private string _statusMessage = "Ready";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectPlatformCommand))]
    [NotifyCanExecuteChangedFor(nameof(SchedulePostCommand))]
    private bool _isBusy;

    public MainViewModel()
    {
        XPlatformService xService = new();

        // .NET 10 collection expressions syntax []
        AvailablePlatforms.Add(new PlatformModel(xService, "X (Twitter)"));
        SelectedPlatform = AvailablePlatforms[0];

        _scheduler = new PostSchedulerEngine(xService);
        _scheduler.Start();
    }

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectPlatformAsync()
    {
        if (SelectedPlatform is null) return;
        IsBusy = true;
        StatusMessage = "Opening default system browser for secure authentication...";

        bool result = await SelectedPlatform.Service.ConnectAsync();

        IsBusy = false;
        StatusMessage = result ? $"Connected to {SelectedPlatform.DisplayName}!" : "Authentication failed.";
        SchedulePostCommand.NotifyCanExecuteChanged();
    }
    private bool CanConnect() => SelectedPlatform is not null && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanSchedule))]
    private async Task SchedulePostAsync()
    {
        if (SelectedPlatform is null) return;
        IsBusy = true;
        StatusMessage = "Saving entry to SQLite database layer...";

        ScheduledPostModel newPost = new()
        {
            MessageText = PostText,
            PlatformName = SelectedPlatform.Service.PlatformName,
            ScheduledTime = SelectedDate,
            IsPublished = false
        };

        using (AppDbContext db = new())
        {
            db.ScheduledPosts.Add(newPost);
            await db.SaveChangesAsync();
        }

        IsBusy = false;
        StatusMessage = $"Post successfully scheduled for {SelectedDate:g}!";
        PostText = string.Empty;
    }
    private bool CanSchedule() =>
        SelectedPlatform is not null &&
        SelectedPlatform.Service.IsConnected &&
        !string.IsNullOrWhiteSpace(PostText) &&
        !IsBusy;
}