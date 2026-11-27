using HawkNet.CoreUx.Common.Services;

namespace HawkNet.CoreUx.Common.ViewModels;

public sealed class LoadingScreenViewModel
{
    /// <summary>Initializes the loading screen text and optional image.</summary>
    public LoadingScreenViewModel(LoadingTransitionContext context)
        : this(context.HeaderText, context.ContentText, context.ImageKey)
    {
    }

    /// <summary>Initializes the loading screen text and optional image.</summary>
    public LoadingScreenViewModel(string headerText, string contentText, string? imageKey = null)
    {
        HeaderText = headerText;
        ContentText = contentText;
        ImageKey = imageKey;
    }

    public string HeaderText { get; }

    public string ContentText { get; }

    public string? ImageKey { get; }

    public bool HasImage => !string.IsNullOrWhiteSpace(ImageKey);
}
