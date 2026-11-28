/// <summary>
/// Implemented by interactables that want PlayerInteractor to display a
/// fill/drain progress bar beneath the normal interaction prompt.
/// </summary>
public interface IProgressPrompt
{
    /// <summary>Should the bar be visible right now?</summary>
    bool ShowProgress { get; }

    /// <summary>Fill amount from 0 to 1.</summary>
    float Progress01 { get; }
}
