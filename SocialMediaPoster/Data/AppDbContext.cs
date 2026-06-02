using Microsoft.EntityFrameworkCore;
using SocialMediaPoster.Models;
using System.IO;

namespace SocialMediaPoster.Data;

public class AppDbContext : DbContext
{
    public DbSet<ScheduledPostModel> ScheduledPosts => Set<ScheduledPostModel>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string folder = Path.Combine(appData, "SocialMediaPoster");
        Directory.CreateDirectory(folder);

        string dbPath = Path.Combine(folder, "socialmedia.db");
        optionsBuilder.UseSqlite($"Data Source={dbPath}");
    }
}
