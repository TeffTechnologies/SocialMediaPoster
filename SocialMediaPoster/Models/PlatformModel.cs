using SocialMediaPoster.Services;

namespace SocialMediaPoster.Models;

public record PlatformModel(ISocialMediaService Service, string DisplayName);