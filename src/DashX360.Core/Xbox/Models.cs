namespace DashX360.Core.Xbox;

public sealed record XboxProfile(string Xuid, string Gamertag, int Gamerscore, string? PictureUrl);

public sealed record XboxTitle(
    string TitleId, string Name, bool IsXbox360, string? ImageUrl,
    int EarnedAchievements, int TotalAchievements, int EarnedGamerscore, int TotalGamerscore,
    DateTimeOffset? LastPlayed);

public sealed record XboxAchievement(
    string Id, string Name, string Description, bool Unlocked, DateTimeOffset? UnlockedAt, int Gamerscore, string? ImageUrl);

public sealed record XboxFriend(
    string Xuid, string Gamertag, int Gamerscore, bool IsOnline, string PresenceText, string? PictureUrl, bool IsFavorite);

public enum XboxErrorKind { InvalidKey, RateLimited, Unavailable }

public sealed class XboxException(XboxErrorKind kind, string message, Exception? inner = null) : Exception(message, inner)
{
    public XboxErrorKind Kind { get; } = kind;
}
