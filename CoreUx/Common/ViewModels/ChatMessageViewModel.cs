using Avalonia.Media;

namespace HawkNet.CoreUx.Common.ViewModels;

public sealed class ChatMessageViewModel
{
    private static readonly IBrush _adminBrush = new SolidColorBrush(Color.Parse("#F59E0B"));
    private static readonly string[] _playerColors =
    [
        "#38BDF8",
        "#34D399",
        "#A78BFA",
        "#F472B6",
        "#FBBF24",
        "#2DD4BF",
        "#FB7185",
        "#60A5FA"
    ];

    /// <summary>Creates a displayed chat entry with its sender, timestamp, and message.</summary>
    public ChatMessageViewModel(int playerId, string displayName, DateTime timestampUtc, string message)
    {
        PlayerId = playerId;
        DisplayName = displayName;
        TimestampUtc = timestampUtc;
        Message = message;
        SenderBrush = CreateSenderBrush(playerId);
    }

    public int PlayerId { get; }

    public string DisplayName { get; }

    public string SenderLabel => PlayerId == 0 ? "Admin" : $"[{PlayerId}][{DisplayName}]";

    public IBrush SenderBrush { get; }

    public DateTime TimestampUtc { get; }

    public string Message { get; }

    public string TimestampText => TimestampUtc.ToLocalTime().ToString("h:mm tt");

    private static IBrush CreateSenderBrush(int playerId)
    {
        if (playerId == 0)
        {
            return _adminBrush;
        }

        int colorIndex = Math.Abs(playerId.GetHashCode()) % _playerColors.Length;
        return new SolidColorBrush(Color.Parse(_playerColors[colorIndex]));
    }
}
