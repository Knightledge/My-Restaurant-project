using UnityEngine;

/// <summary>
/// Implemented by scene objects that should prevent the player dropping items
/// nearby, e.g. a chopping board where dropped items become hard to pick up.
/// </summary>
public interface IDropBlocker
{
    /// <summary>True when this object blocks dropping at the given player position.</summary>
    bool BlocksDrop(Vector3 playerPosition);
}
