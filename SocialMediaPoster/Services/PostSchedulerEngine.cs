using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SocialMediaPoster.Data;

namespace SocialMediaPoster.Services;

// .NET 10 Primary Constructor syntax optimizes dependency injection
public class PostSchedulerEngine(ISocialMediaService xService)
{
    private Timer? _timer;

    public void Start()
    {
        _timer = new Timer(async _ => await CheckAndPublishPostsAsync(), null, TimeSpan.Zero, TimeSpan.FromSeconds(5));
    }

    private async Task CheckAndPublishPostsAsync()
    {
        using var db = new AppDbContext();

        var pendingPosts = await db.ScheduledPosts
            .Where(p => p.ScheduledTime <= DateTime.Now && !p.IsPublished)
            .ToListAsync();

        foreach (var post in pendingPosts)
        {
            bool success = false;

            if (post.PlatformName == xService.PlatformName && xService.IsConnected)
            {
                success = await xService.PostMessageAsync(post.MessageText, post.MediaFilePath);
            }

            if (success)
            {
                post.IsPublished = true;
            }
        }

        if (pendingPosts.Count > 0)
        {
            await db.SaveChangesAsync();
        }
    }
}