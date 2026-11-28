using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Moves ingredients along the belt from Start Point to End Point at a fixed
/// speed. Items stack up behind each other with Item Spacing between them.
///
/// End Behavior:
///   QueueUp  - the front item stops at the end of the belt and waits
///              (ready to be picked up by the player later).
///   Despawn  - items are destroyed shortly after passing the end.
///
/// Attach to the conveyor belt object. Create two empty child objects on the
/// belt surface (one at each end) and assign them to Start Point / End Point.
/// Items do NOT need colliders or rigidbodies - the belt moves them directly.
/// </summary>
public class ConveyorBelt : MonoBehaviour
{
    public enum EndBehaviorMode { QueueUp, Despawn }

    [Tooltip("Where items enter the belt (empty child on the belt surface).")]
    [SerializeField] private Transform startPoint;
    [Tooltip("Where items ride to (empty child on the belt surface).")]
    [SerializeField] private Transform endPoint;

    [Tooltip("Belt speed in units per second.")]
    [SerializeField] private float speed = 1.5f;

    [Tooltip("Gap kept between items stacked on the belt.")]
    [SerializeField] private float itemSpacing = 0.5f;

    [Tooltip("What happens when the front item reaches the far end.")]
    [SerializeField] private EndBehaviorMode endBehavior = EndBehaviorMode.QueueUp;

    [Tooltip("Despawn mode only: extra distance travelled past the end before an item is destroyed.")]
    [SerializeField] private float despawnOvershoot = 0.3f;

    // Items ride from their spawn position along 'direction'. Index 0 is the
    // item closest to the far end (front of the queue).
    private readonly List<Transform> items = new List<Transform>();
    private readonly List<Vector3> startPositions = new List<Vector3>();
    private readonly List<float> distances = new List<float>();

    private Vector3 direction;
    private float length;

    public int ItemCount
    {
        get { return items.Count; }
    }

    /// <summary>True when there is room to drop another item at the start
    /// (no item still sitting within one spacing of the spawn point).</summary>
    public bool HasRoomAtStart
    {
        get
        {
            PruneDestroyed();
            return items.Count == 0 || distances[distances.Count - 1] >= itemSpacing;
        }
    }

    private void Awake()
    {
        if (startPoint == null || endPoint == null)
        {
            Debug.LogError("ConveyorBelt: Start Point / End Point are not assigned. Create two empty children on the belt surface (one at each end) and assign them.", this);
            enabled = false;
            return;
        }

        direction = endPoint.position - startPoint.position;
        length = direction.magnitude;
        direction.Normalize();

        if (length < 0.1f)
        {
            Debug.LogError("ConveyorBelt: Start Point and End Point are (nearly) the same place - the belt has no length.", this);
            enabled = false;
            return;
        }

        Debug.Log("ConveyorBelt: starting in " + endBehavior + " mode, length " + length.ToString("0.00") + ", speed " + speed + ".", this);
    }

    private void Start()
    {
        IgnorePlayerCollisions();
    }

    /// <summary>Keeps the belt's solid collider for dropped items while letting
    /// the dog walk through the belt area without being blocked.</summary>
    private void IgnorePlayerCollisions()
    {
        GameObject player = null;

        MovementController mover = FindAnyObjectByType<MovementController>();
        if (mover != null) player = mover.gameObject;

        if (player == null)
        {
            PlayerInteractor interactor = FindAnyObjectByType<PlayerInteractor>();
            if (interactor != null) player = interactor.gameObject;
        }

        if (player == null)
        {
            Debug.LogWarning("ConveyorBelt: no player found - belt collider was not set to ignore the player.", this);
            return;
        }

        Collider[] beltColliders = GetComponentsInChildren<Collider>(true);
        Collider[] playerColliders = player.GetComponentsInChildren<Collider>(true);

        for (int i = 0; i < beltColliders.Length; i++)
        {
            if (beltColliders[i] == null) continue;

            for (int j = 0; j < playerColliders.Length; j++)
            {
                if (playerColliders[j] == null) continue;
                Physics.IgnoreCollision(beltColliders[i], playerColliders[j], true);
            }
        }
    }

    private void Update()
    {
        PruneDestroyed();

        float dt = Time.deltaTime;

        // Move items front-to-back: the front item advances first, freeing
        // space for the one behind it in the same frame.
        for (int i = 0; i < items.Count; i++)
        {
            float current = distances[i];
            float target;

            if (i == 0)
            {
                // Front item: rides to the end of the belt (and a bit past it
                // in Despawn mode).
                target = (endBehavior == EndBehaviorMode.Despawn)
                    ? length + despawnOvershoot
                    : length;
            }
            else
            {
                // Follow the item ahead, keeping one spacing gap.
                target = distances[i - 1] - itemSpacing;
            }

            // Never move backwards (e.g. when the queue is jammed).
            float next = current + speed * dt;
            if (next > target) next = target;
            if (next < current) next = current;

            // Despawn mode: the front item is destroyed the frame it arrives
            // at the despawn point (just past the end of the belt).
            if (i == 0 && endBehavior == EndBehaviorMode.Despawn && next >= target)
            {
                Destroy(items[i].gameObject);
                RemoveAt(i);
                i--;
                continue;
            }

            distances[i] = next;
            items[i].position = startPositions[i] + direction * next;
        }
    }

    /// <summary>Hands a newly spawned item to the belt. Call right after
    /// instantiating it at the spawn point.</summary>
    public void RegisterItem(Transform item)
    {
        if (item == null) return;
        AddItemAt(item, item.position, 0f, FindInsertIndex(0f));
        WireItemInteractions(item);
    }

    /// <summary>Registers an item that was dropped onto the belt partway along
    /// its length. The landing point is projected onto the belt axis, then the
    /// normal belt movement/end behavior applies.</summary>
    public void RegisterDroppedItem(Transform item)
    {
        if (item == null || !enabled || startPoint == null || endPoint == null) return;
        if (length < 0.1f) return;

        PruneDestroyed();
        if (items.Contains(item)) return;

        float maxDistance = (endBehavior == EndBehaviorMode.Despawn)
            ? length + despawnOvershoot
            : length;

        float distance = Vector3.Dot(item.position - startPoint.position, direction);
        distance = Mathf.Clamp(distance, 0f, maxDistance);

        // Keep the item from landing directly on top of another item.
        int insertIndex = FindInsertIndex(distance);
        if (insertIndex > 0)
        {
            distance = Mathf.Min(distance, distances[insertIndex - 1] - itemSpacing);
        }
        if (insertIndex < distances.Count)
        {
            distance = Mathf.Max(distance, distances[insertIndex] + itemSpacing);
        }
        distance = Mathf.Clamp(distance, 0f, maxDistance);
        insertIndex = FindInsertIndex(distance);

        // Express the landing position as laneStart + direction * distance so
        // Update can keep the item's lateral offset and height while moving it.
        Vector3 laneStart = item.position - direction * distance;
        AddItemAt(item, laneStart, distance, insertIndex);
        WireItemInteractions(item);
    }

    private int FindInsertIndex(float distance)
    {
        // Queue is front-first (largest distance at index 0), so insert after
        // everything that is already ahead of this distance.
        for (int i = 0; i < distances.Count; i++)
        {
            if (distances[i] < distance) return i;
        }
        return distances.Count;
    }

    private void AddItemAt(Transform item, Vector3 laneStart, float distance, int insertIndex)
    {
        insertIndex = Mathf.Clamp(insertIndex, 0, items.Count);
        items.Insert(insertIndex, item);
        startPositions.Insert(insertIndex, laneStart);
        distances.Insert(insertIndex, distance);
    }

    private void WireItemInteractions(Transform item)
    {
        // If the item itself is interactable (Interactable on the prefab),
        // pressing E on it releases it from the belt so the player can carry
        // it away. The prefab's own On Interact event can't reference this
        // belt (scene object), so this is wired in code instead.
        Interactable interactable = item.GetComponent<Interactable>();
        if (interactable == null) interactable = item.GetComponentInChildren<Interactable>(true);
        if (interactable == null) return;

        interactable.Carryable = true; // belt items can be picked up into the inventory
        Transform captured = item;
        interactable.Interacted += interactor => ReleaseItem(captured);
    }

    /// <summary>Removes an item from the belt (e.g. the player picked it up).
    /// The queue behind it advances automatically.</summary>
    public void RemoveItem(Transform item)
    {
        int index = items.IndexOf(item);
        if (index >= 0)
        {
            RemoveAt(index);
        }
    }

    /// <summary>Releases an item from the belt WITHOUT destroying it, so the
    /// player can pick it up and carry it away. The queue behind it advances
    /// automatically. Riding items with an Interactable component call this
    /// when the player interacts with them - their inventory takes the item
    /// from there.</summary>
    public void ReleaseItem(Transform item)
    {
        RemoveItem(item);
    }

    /// <summary>Takes an item off the belt (any item, not just the front one)
    /// and destroys it - i.e. it is consumed on the spot. The queue behind it
    /// advances automatically. Use for zone-style wiring (RemoveFrontItem) or
    /// when no inventory should carry the item.</summary>
    public void TakeItem(Transform item)
    {
        if (item == null) return;
        RemoveItem(item);
        Destroy(item.gameObject);
    }

    /// <summary>UnityEvent-friendly take of the front item: removes the item
    /// closest to the far end from the belt and destroys it. Wire this to an
    /// Interactable's On Interact event. Does nothing when the belt is empty.
    /// (For now taken items simply disappear - swap the Destroy for parenting
    /// to the player once a proper carry/inventory system exists.)</summary>
    public void RemoveFrontItem()
    {
        PruneDestroyed();
        if (items.Count == 0) return;
        TakeItem(items[0]);
    }

    private void RemoveAt(int index)
    {
        items.RemoveAt(index);
        startPositions.RemoveAt(index);
        distances.RemoveAt(index);
    }

    /// <summary>Drops destroyed items (e.g. removed by other systems).</summary>
    private void PruneDestroyed()
    {
        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (items[i] == null)
            {
                RemoveAt(i);
            }
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (startPoint == null || endPoint == null) return;

        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(startPoint.position, endPoint.position);
        Gizmos.DrawWireSphere(startPoint.position, 0.1f);
        Gizmos.DrawWireSphere(endPoint.position, 0.1f);

        // Arrow showing the direction of travel.
        Vector3 mid = (startPoint.position + endPoint.position) * 0.5f;
        Vector3 dir = (endPoint.position - startPoint.position).normalized;
        Vector3 cross = Vector3.Cross(dir, Vector3.up);
        if (cross.sqrMagnitude < 0.001f) cross = Vector3.right; // vertical belt: draw a flat arrow anyway
        cross.Normalize();
        Gizmos.DrawLine(mid - dir * 0.25f, mid + dir * 0.25f);
        Gizmos.DrawLine(mid + dir * 0.25f, mid + dir * 0.1f + cross * 0.1f);
        Gizmos.DrawLine(mid + dir * 0.25f, mid + dir * 0.1f - cross * 0.1f);
    }
}
