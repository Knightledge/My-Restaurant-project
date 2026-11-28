using UnityEngine;

/// <summary>
/// Shared end-of-session state. DinerManager sets this when the timer expires;
/// gameplay scripts check it so the player cannot keep cooking, moving, or
/// serving behind the results panel.
/// </summary>
public static class GameSession
{
    public static bool Ended { get; private set; }

    /// <summary>Locks gameplay and freezes the simulation.</summary>
    public static void SetEnded(bool ended)
    {
        Ended = ended;
        Time.timeScale = ended ? 0f : 1f;
    }

    /// <summary>Called on scene start/restart so a previous run cannot leak.</summary>
    public static void Reset()
    {
        Ended = false;
        Time.timeScale = 1f;
    }
}
