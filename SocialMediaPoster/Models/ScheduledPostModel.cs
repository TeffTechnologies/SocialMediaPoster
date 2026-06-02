using System;

namespace SocialMediaPoster.Models;

public class ScheduledPostModel
{
    public int Id { get; set; }
    public string MessageText { get; set; } = string.Empty;
    public string? MediaFilePath { get; set; } // Ready for future media features
    public string PlatformName { get; set; } = string.Empty;
    public DateTime ScheduledTime { get; set; }
    public bool IsPublished { get; set; }
}
