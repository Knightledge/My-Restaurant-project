using UnityEngine;

/// <summary>
/// Toggles between two cameras each time the player walks into this trigger.
/// First pass: switches to this trigger's camera. Next pass: switches back.
/// Leaving the zone does NOT change the camera - only walking in again does.
/// Attach to a GameObject with a Collider set to "Is Trigger".
/// </summary>
[RequireComponent(typeof(Collider))]
public class CameraTrigger : MonoBehaviour
{
    [Tooltip("The camera to switch to when the player walks into this trigger.")]
    [SerializeField] private Camera triggerCamera;

    private MovementController player;
    private Camera defaultCamera;
    private int collidersInside;

    private void Reset()
    {
        // Convenience: make the collider a trigger when this component is added.
        GetComponent<Collider>().isTrigger = true;
    }

    private void Awake()
    {
        // Safety net: trigger callbacks only fire on colliders marked as triggers.
        GetComponent<Collider>().isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        MovementController entering = other.GetComponentInParent<MovementController>();
        if (entering == null) return; // Not the player.

        if (player == null)
        {
            player = entering;
        }
        else if (entering != player)
        {
            return; // A different character with movement - ignore.
        }

        // Count colliders so extra colliders on the player (children, etc.)
        // don't fire the toggle more than once per pass through the zone.
        collidersInside++;
        if (collidersInside != 1) return;

        // Remember which camera was active before the first toggle.
        if (defaultCamera == null)
        {
            defaultCamera = player.CurrentCamera;
        }

        // Toggle: if we're currently on the trigger camera, go back; otherwise switch to it.
        Camera target = (player.CurrentCamera == triggerCamera) ? defaultCamera : triggerCamera;
        if (target != null && target != player.CurrentCamera)
        {
            SwitchCamera(target);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (player == null) return;
        if (other.GetComponentInParent<MovementController>() != player) return;

        // Leaving the zone only decrements the counter - no camera change.
        collidersInside = Mathf.Max(0, collidersInside - 1);
    }

    private void SwitchCamera(Camera toCamera)
    {
        Camera fromCamera = player.CurrentCamera;
        if (toCamera == fromCamera) return;

        if (fromCamera != null)
        {
            fromCamera.gameObject.SetActive(false);
        }
        toCamera.gameObject.SetActive(true);
        player.SetCamera(toCamera);
    }
}
