using UnityEngine;

/// <summary>
/// Scripted fall for an item dropped from the player's inventory. The item is
/// placed at the drop point, then falls straight down under fake gravity until
/// a raycast finds a surface below it - floor, table, counter, etc. No
/// Rigidbody is needed, so it works with the existing ingredient prefabs.
///
/// A BoxCollider is added to the item if it has none, so it has a physical
/// presence after landing. The table/floor being landed on still needs its own
/// collider.
/// </summary>
public class DroppedItem : MonoBehaviour
{
    [Tooltip("Fake gravity applied while falling.")]
    [SerializeField] private float gravity = 14f;

    [Tooltip("Small gap left between the item and the surface it lands on.")]
    [SerializeField] private float groundClearance = 0.02f;

    [Tooltip("Safety limit: stop falling after dropping this far, even if no surface is found.")]
    [SerializeField] private float maxDropDistance = 30f;

    private Transform ignoreRoot;       // the player - don't land on the dog
    private Collider itemCollider;
    private float bottomOffset;         // distance from pivot to bottom of item
    private float velocity;
    private float startY;
    private bool falling;

    /// <summary>Starts the fall. Call once after taking the item out of the
    /// inventory and reactivating it.</summary>
    public void BeginDrop(Transform ignoreRoot, Vector3 startPosition, Quaternion startRotation)
    {
        this.ignoreRoot = ignoreRoot;

        transform.SetParent(null, true);
        transform.position = startPosition;
        transform.rotation = startRotation;

        // The item may have had its colliders disabled while it was carried.
        // Re-enable them now so it can land on the floor, then make sure the
        // new collider can never shove the player through the floor.
        SetCollidersEnabled(true);
        EnsureCollider();
        IgnorePlayerCollisions();
        bottomOffset = CalculateBottomOffset();

        velocity = 0f;
        startY = startPosition.y;
        falling = true;
        enabled = true;
    }

    private void Update()
    {
        if (!falling) return;

        velocity += gravity * Time.deltaTime;
        Vector3 next = transform.position + Vector3.down * (velocity * Time.deltaTime);

        float bottomY = transform.position.y - bottomOffset;
        float nextBottomY = next.y - bottomOffset;

        // Start just above the item's bottom and look far enough to cover this
        // frame's step. Skipping the item itself and the player prevents the
        // ray from hitting the dropped item or the dog it fell off.
        Vector3 rayOrigin = new Vector3(transform.position.x, bottomY + 0.05f, transform.position.z);
        float rayDistance = Mathf.Max(0.05f, bottomY - nextBottomY + 0.1f);

        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, rayDistance, ~0, QueryTriggerInteraction.Ignore);
        float surfaceY = float.NegativeInfinity;
        Collider surfaceCollider = null;

        for (int i = 0; i < hits.Length; i++)
        {
            if (ShouldIgnore(hits[i].collider)) continue;
            if (hits[i].point.y > surfaceY)
            {
                surfaceY = hits[i].point.y;
                surfaceCollider = hits[i].collider;
            }
        }

        if (surfaceY > float.NegativeInfinity && nextBottomY <= surfaceY + groundClearance)
        {
            transform.position = new Vector3(transform.position.x, surfaceY + bottomOffset + groundClearance, transform.position.z);
            RegisterOnBeltIfApplicable(surfaceCollider);
            falling = false;
            return;
        }

        transform.position = next;

        if (transform.position.y < startY - maxDropDistance)
        {
            falling = false; // nothing below - don't fall forever
        }
    }

    private void RegisterOnBeltIfApplicable(Collider surfaceCollider)
    {
        if (surfaceCollider == null) return;

        // The belt script may be on the root while the collider is on a child
        // surface object, so search upward from the collider.
        ConveyorBelt belt = surfaceCollider.GetComponentInParent<ConveyorBelt>();
        if (belt != null) belt.RegisterDroppedItem(transform);
    }

    private bool ShouldIgnore(Collider collider)
    {
        if (collider == null || collider.isTrigger) return true;
        if (collider.transform.IsChildOf(transform)) return true;
        if (ignoreRoot != null && collider.transform.IsChildOf(ignoreRoot)) return true;
        return false;
    }

    private void EnsureCollider()
    {
        Collider[] existing = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < existing.Length; i++)
        {
            if (!existing[i].isTrigger)
            {
                itemCollider = existing[i];
                return;
            }
        }
        if (existing.Length > 0)
        {
            itemCollider = existing[0];
            return;
        }

        // Auto-size a box from the model's renderers. Convert the world-space
        // renderer bounds into this object's LOCAL space: dividing by lossyScale
        // component-by-component breaks on rotated prefabs (the pizza is -90 X),
        // producing a tall collider that shoves the player out of the room.
        Bounds localBounds = new Bounds(Vector3.zero, Vector3.zero);
        bool found = false;

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled) continue;

            Vector3 center = transform.InverseTransformPoint(renderer.bounds.center);
            Vector3 extents = transform.InverseTransformVector(renderer.bounds.extents);
            extents = new Vector3(Mathf.Abs(extents.x), Mathf.Abs(extents.y), Mathf.Abs(extents.z));

            Bounds rendererLocal = new Bounds(center, extents * 2f);
            if (!found)
            {
                localBounds = rendererLocal;
                found = true;
            }
            else
            {
                localBounds.Encapsulate(rendererLocal);
            }
        }

        Vector3 size = localBounds.size;
        if (size.sqrMagnitude < 0.000001f) size = Vector3.one * 0.2f;

        BoxCollider box = gameObject.AddComponent<BoxCollider>();
        box.center = localBounds.center;
        box.size = new Vector3(
            Mathf.Max(0.01f, size.x),
            Mathf.Max(0.01f, size.y),
            Mathf.Max(0.01f, size.z));
        itemCollider = box;
    }

    private void SetCollidersEnabled(bool enabled)
    {
        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = enabled;
        }
    }

    /// <summary>
    /// Dropped items are spawned at the player's drop point, so their collider
    /// can overlap the dog on the first frame. Without this, Unity's collision
    /// recovery can push the player down through the floor.
    /// </summary>
    private void IgnorePlayerCollisions()
    {
        if (ignoreRoot == null) return;

        Collider[] playerColliders = ignoreRoot.GetComponentsInChildren<Collider>(true);
        Collider[] itemColliders = GetComponentsInChildren<Collider>(true);
        if (playerColliders.Length == 0 || itemColliders.Length == 0) return;

        for (int i = 0; i < itemColliders.Length; i++)
        {
            for (int j = 0; j < playerColliders.Length; j++)
            {
                Physics.IgnoreCollision(itemColliders[i], playerColliders[j], true);
            }
        }
    }

    private float CalculateBottomOffset()
    {
        if (itemCollider != null) return itemCollider.bounds.extents.y;

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        Bounds bounds = new Bounds(transform.position, Vector3.zero);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i].enabled) bounds.Encapsulate(renderers[i].bounds);
        }
        return Mathf.Max(0.01f, bounds.extents.y);
    }
}
