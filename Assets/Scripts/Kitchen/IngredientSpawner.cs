using UnityEngine;

/// <summary>
/// Spawns ingredient prefabs onto a conveyor belt on a timer. Attach to an
/// empty child of the belt object placed at the belt's start point - this
/// object's position is where ingredients appear.
///
/// Spawning pauses while the belt is full (queue backed up to the start) or
/// while Max Alive Items is reached, then retries shortly after.
/// </summary>
public class IngredientSpawner : MonoBehaviour
{
    [Tooltip("Ingredient prefabs to spawn. One is picked at random each time.")]
    [SerializeField] private GameObject[] ingredientPrefabs;

    [Tooltip("Seconds between spawns.")]
    [SerializeField] private float spawnInterval = 3f;

    [Tooltip("Delay before the very first spawn after pressing Play.")]
    [SerializeField] private float firstSpawnDelay = 1f;

    [Tooltip("Stop spawning while this many items ride the belt (0 = unlimited).")]
    [SerializeField] private int maxAliveItems = 10;

    [Tooltip("Random sideways jitter so items don't spawn in a perfect single file.")]
    [SerializeField] private float spawnJitter = 0.05f;

    private ConveyorBelt belt;
    private float timer;
    private bool warnedEmpty;

    private void Awake()
    {
        belt = GetComponentInParent<ConveyorBelt>();
        if (belt == null)
        {
            Debug.LogError("IngredientSpawner: No ConveyorBelt found on this object or its parents. Make the spawner a child of the belt object, or the belt is missing its ConveyorBelt component.", this);
            enabled = false;
            return;
        }

        timer = Mathf.Max(0.5f, firstSpawnDelay);
    }

    private void Update()
    {
        timer -= Time.deltaTime;
        if (timer > 0f) return;

        // Retry quickly instead of waiting a whole interval when blocked.
        timer = TrySpawn() ? spawnInterval : 0.5f;
    }

    private bool TrySpawn()
    {
        if (ingredientPrefabs == null || ingredientPrefabs.Length == 0)
        {
            if (!warnedEmpty)
            {
                Debug.LogError("IngredientSpawner: The Ingredient Prefabs list is empty - assign ingredient prefabs in the Inspector.", this);
                warnedEmpty = true;
            }
            return false;
        }

        if (maxAliveItems > 0 && belt.ItemCount >= maxAliveItems) return false;
        if (!belt.HasRoomAtStart) return false;

        GameObject prefab = ingredientPrefabs[Random.Range(0, ingredientPrefabs.Length)];

        // Slight sideways jitter + random facing for variety.
        Vector2 jitter = Random.insideUnitCircle * spawnJitter;
        Vector3 position = transform.position + new Vector3(jitter.x, 0f, jitter.y);
        // Preserve the prefab's authored tilt and add a random world yaw.
        Quaternion rotation = prefab.transform.rotation * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

        GameObject instance = Instantiate(prefab, position, rotation);
        belt.RegisterItem(instance.transform);
        return true;
    }
}
