using System.Windows;
using dotenv.net;
using SocialMediaPoster.Data;

namespace SocialMediaPoster;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Load Environmental Variables
        DotEnv.Load();

        base.OnStartup(e);

        using AppDbContext db = new();
        db.Database.EnsureCreated(); // Cold boots SQLite database storage upon app launch
    }
}