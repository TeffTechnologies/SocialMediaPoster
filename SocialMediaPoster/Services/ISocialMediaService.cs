using System.Threading.Tasks;

namespace SocialMediaPoster.Services;

public interface ISocialMediaService
{
    string PlatformName { get; }
    bool IsConnected { get; }
    Task<bool> ConnectAsync();
    Task<bool> PostMessageAsync(string message, string? mediaPath = null);
}