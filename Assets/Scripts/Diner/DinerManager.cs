using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Diner system entry point.
///
/// Attach to a DinerManager GameObject, assign the entrance Transform and the
/// five DinerTable components, then set how often groups arrive. Every group is
/// seated at one free table (up to four customers), each with its own random
/// order from the dish catalogue. Serving happens by interacting with the
/// table, which checks the selected hotbar item against that table's orders.
/// </summary>
public class DinerManager : MonoBehaviour
{
    [Header("Setup")]
    [Tooltip("Where customer groups appear before walking to a table.")]
    [SerializeField] private Transform entrance;

    [Tooltip("The five diner tables. Leave empty to auto-find all DinerTables.")]
    [SerializeField] private DinerTable[] tables;

    [Tooltip("Resources paths for customer models. Bear and Duck are included.")]
    [SerializeField] private string[] customerResourcePaths =
    {
        "Bear/fbx/character_bear",
        "Duck/fbx/character_duck",
    };

    [Header("Timing")]
    [Tooltip("Seconds between group spawns, only when a table is free.")]
    [SerializeField, Min(1f)] private float spawnInterval = 20f;

    [Tooltip("Delay before the first group arrives.")]
    [SerializeField, Min(0f)] private float firstSpawnDelay = 5f;

    [Header("Game Timer")]
    [Tooltip("Length of one restaurant shift, in seconds. 300 = 5 minutes.")]
    [SerializeField, Min(1f)] private float sessionSeconds = 300f;

    [Tooltip("Optional TMP text that shows the countdown. Leave empty if you do not have a timer HUD.")]
    [SerializeField] private TMP_Text timerText;

    [Tooltip("Optional results panel controller. Leave empty to auto-find one in the scene.")]
    [SerializeField] private GameResultsUI resultsUI;

    [Header("Scoring")]
    [SerializeField, Min(0)] private int pointsPerDish = 10;
    [SerializeField, Min(0)] private int pointsPerTable = 50;

    [Header("Dish Catalogue")]
    [Tooltip("Display names and the item names that satisfy each order. Edit accepted names after assigning your result prefabs.")]
    [SerializeField] private DishEntry[] dishes =
    {
        new DishEntry("Burger", new[] { "food_burger" }),
        new DishEntry("Pizza", new[] { "food_pizza", "Pizza" }),
        new DishEntry("Meat Pie", new[] { "SM_Food_General_03", "Meat Pie", "food_meat_pie" }),
        new DishEntry("Fries", new[] { "food_ingredient_fries", "French_Fries", "fries" }),
        new DishEntry("Tomato Soup", new[] { "Tomato Soup", "Soup_Vegetable" }),
        new DishEntry("Potato Soup", new[] { "Potato Soup", "Lentil_Soup" }),
    };

    private readonly List<GameObject> customerPrefabs = new List<GameObject>();
    private float nextSpawnTime;

    /// <summary>Total dishes served correctly.</summary>
    public int Score { get; private set; }

    /// <summary>Alias for Score, used by the results panel.</summary>
    public int DishesServed { get { return Score; } }

    /// <summary>Table groups where every customer was served.</summary>
    public int TablesServed { get; private set; }

    /// <summary>Final score: points per dish plus a bonus per completed table.</summary>
    public int Points { get { return DishesServed * pointsPerDish + TablesServed * pointsPerTable; } }

    /// <summary>Seconds left in the shift.</summary>
    public float TimeRemaining { get { return Mathf.Max(0f, timeRemaining); } }

    /// <summary>True once the shift timer has expired.</summary>
    public bool GameEnded { get; private set; }

    private float timeRemaining;
    private GameTimerHud autoTimerHud;

    /// <summary>World position customers walk in from and leave to.</summary>
    public Vector3 EntrancePosition
    {
        get { return entrance != null ? entrance.position : transform.position; }
    }

    /// <summary>Diner tables in the order used for HUD numbering.</summary>
    public IReadOnlyList<DinerTable> Tables
    {
        get { return tables ?? (IReadOnlyList<DinerTable>)System.Array.Empty<DinerTable>(); }
    }

    private void Awake()
    {
        GameSession.Reset();
        timeRemaining = Mathf.Max(1f, sessionSeconds);
        RefreshTimerText();

        if (tables == null || tables.Length == 0)
        {
            tables = FindObjectsByType<DinerTable>();
        }

        for (int i = 0; i < customerResourcePaths.Length; i++)
        {
            string path = customerResourcePaths[i];
            if (string.IsNullOrEmpty(path)) continue;

            GameObject prefab = Resources.Load<GameObject>(path);
            if (prefab != null)
            {
                customerPrefabs.Add(prefab);
            }
            else
            {
                Debug.LogWarning("DinerManager: no customer model at Resources/" + path, this);
            }
        }

        nextSpawnTime = Time.time + Mathf.Max(0f, firstSpawnDelay);
    }

    private void OnDestroy()
    {
        if (GameEnded) GameSession.Reset();
    }

    private void Update()
    {
        if (GameEnded) return;

        timeRemaining = Mathf.Max(0f, timeRemaining - Time.deltaTime);
        RefreshTimerText();

        if (timeRemaining <= 0f)
        {
            EndSession();
            return;
        }

        if (Time.time < nextSpawnTime) return;

        nextSpawnTime = Time.time + Mathf.Max(1f, spawnInterval);
        TrySpawnGroup();
    }

    /// <summary>Spawns one group at the first free table, if any.</summary>
    public void TrySpawnGroup()
    {
        if (GameEnded) return;

        DinerTable table = FindFreeTable();
        if (table == null) return;

        int groupSize = UnityEngine.Random.Range(1, 5); // 1..4 customers
        Vector3 entrancePosition = entrance != null ? entrance.position : transform.position;

        List<Customer> customers = new List<Customer>(groupSize);
        List<DinerOrder> orders = new List<DinerOrder>(groupSize);

        for (int i = 0; i < groupSize; i++)
        {
            DishEntry dish = RandomDish();

            Vector3 start = entrancePosition + new Vector3((i - (groupSize - 1) * 0.5f) * 0.7f, 0f, 0f);
            GameObject model = customerPrefabs.Count > 0
                ? Instantiate(customerPrefabs[UnityEngine.Random.Range(0, customerPrefabs.Count)], start, Quaternion.identity)
                : new GameObject("Customer");

            Customer customer = model.GetComponent<Customer>();
            if (customer == null) customer = model.AddComponent<Customer>();

            Transform seat = table.GetSeat(i);
            customer.Initialize(this, table, seat, start, dish.displayName);

            customers.Add(customer);
            orders.Add(new DinerOrder(dish.displayName, customer));
        }

        table.AssignGroup(customers, orders);
    }

    private DinerTable FindFreeTable()
    {
        if (tables == null) return null;

        for (int i = 0; i < tables.Length; i++)
        {
            if (tables[i] != null && !tables[i].IsOccupied) return tables[i];
        }
        return null;
    }

    /// <summary>Finds a dish entry whose accepted names include this item name.</summary>
    public DishEntry FindDish(string itemName)
    {
        string clean = CleanName(itemName);
        if (string.IsNullOrEmpty(clean) || dishes == null) return null;

        for (int i = 0; i < dishes.Length; i++)
        {
            DishEntry dish = dishes[i];
            if (dish == null || dish.acceptedNames == null) continue;

            for (int j = 0; j < dish.acceptedNames.Length; j++)
            {
                if (string.Equals(CleanName(dish.acceptedNames[j]), clean, StringComparison.OrdinalIgnoreCase))
                {
                    return dish;
                }
            }
        }
        return null;
    }

    /// <summary>Renders the hotbar-style icon for a menu dish, or null if that
    /// dish has no prefab assigned yet. The rendered texture is cached by
    /// ItemIconCache, so each dish is only rendered once.</summary>
    public Texture GetDishIcon(string dishName)
    {
        if (string.IsNullOrEmpty(dishName) || dishes == null) return null;

        for (int i = 0; i < dishes.Length; i++)
        {
            DishEntry dish = dishes[i];
            if (dish == null) continue;
            if (!string.Equals(dish.displayName, dishName, StringComparison.OrdinalIgnoreCase)) continue;

            // Prefer the exported PNG icons. Scene references to hidden dish
            // models can be lost when the scene is edited, but the exported
            // sprites are plain assets and always resolve by name.
            Texture2D exportedIcon = LoadExportedIcon(dish);
            if (exportedIcon != null) return exportedIcon;

            if (dish.iconPrefab == null) return null;

            // Fallback for older scenes: render the assigned dish prefab.
            GameObject source = Instantiate(dish.iconPrefab);
            source.SetActive(false);
            Texture icon = ItemIconCache.GetIcon(source.transform);
            Destroy(source);
            return icon;
        }
        return null;
    }

    private static Texture2D LoadExportedIcon(DishEntry dish)
    {
        int acceptedCount = dish.acceptedNames != null ? dish.acceptedNames.Length : 0;
        string[] candidates = new string[acceptedCount + 1];
        candidates[0] = dish.displayName;
        if (acceptedCount > 0) Array.Copy(dish.acceptedNames, 0, candidates, 1, acceptedCount);

        for (int i = 0; i < candidates.Length; i++)
        {
            string file = IconFileName(candidates[i]);
            if (string.IsNullOrEmpty(file)) continue;

            string path = "UI/Icons/" + file;
            Sprite sprite = Resources.Load<Sprite>(path);
            if (sprite != null) return sprite.texture;

            Texture2D icon = Resources.Load<Texture2D>(path);
            if (icon != null) return icon;
        }
        return null;
    }

    private static string IconFileName(string name)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;

        string file = name.Replace("(Clone)", string.Empty).Trim().Replace(' ', '_');
        const string ingredientPrefix = "food_ingredient_";
        if (file.StartsWith(ingredientPrefix, StringComparison.OrdinalIgnoreCase))
        {
            file = file.Substring(ingredientPrefix.Length);
        }
        return file;
    }

    /// <summary>Called by a DinerTable when one order is served correctly.</summary>
    public void RegisterServed()
    {
        if (GameEnded) return;
        Score++;
    }

    /// <summary>Called once by a DinerTable when all of its orders are served.</summary>
    public void RegisterTableCompleted(DinerTable table)
    {
        if (GameEnded) return;
        TablesServed++;
    }

    private void EndSession()
    {
        if (GameEnded) return;

        GameEnded = true;
        timeRemaining = 0f;
        RefreshTimerText();

        if (resultsUI == null) resultsUI = FindResultsUi();
        if (resultsUI != null)
        {
            resultsUI.ShowResults(TablesServed, DishesServed, Points);
        }
        else
        {
            Debug.LogWarning("DinerManager: no GameResultsUI found. Add the script to your results panel or assign the Results UI field.", this);
        }

        GameSession.SetEnded(true);
    }

    private void RefreshTimerText()
    {
        int seconds = Mathf.CeilToInt(TimeRemaining);
        string formatted = (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");

        if (timerText != null)
        {
            timerText.text = formatted;
            return;
        }

        // No assigned TMP text: create a simple countdown HUD automatically.
        if (autoTimerHud == null) autoTimerHud = GameTimerHud.Ensure();
        autoTimerHud.SetTime(formatted);
        autoTimerHud.SetScore(Points);
    }

    private static GameResultsUI FindResultsUi()
    {
        // Include inactive panels so the results object can start hidden.
        GameResultsUI[] all = Resources.FindObjectsOfTypeAll<GameResultsUI>();
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].gameObject.scene.IsValid()) return all[i];
        }
        return null;
    }

    private DishEntry RandomDish()
    {
        if (dishes == null || dishes.Length == 0)
        {
            return new DishEntry("Unknown", new[] { "Unknown" });
        }
        return dishes[UnityEngine.Random.Range(0, dishes.Length)];
    }

    public static string CleanName(string name)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;

        string clean = name.Replace("(Clone)", string.Empty);
        // Scene prefabs are often renamed with underscores, e.g. "Meat_Pie".
        // Treat underscores as spaces so that matches "Meat Pie" in the menu.
        clean = clean.Replace('_', ' ');

        // Some stations use resource-style names, e.g.
        // "food_ingredient_french_fries" for the "French Fries" menu dish.
        // Ignore that prefix on both sides of the comparison.
        const string ingredientPrefix = "food ingredient ";
        if (clean.StartsWith(ingredientPrefix, StringComparison.OrdinalIgnoreCase))
        {
            clean = clean.Substring(ingredientPrefix.Length);
        }

        return clean.Trim();
    }

    [Serializable]
    public sealed class DishEntry
    {
        public string displayName;
        public string[] acceptedNames;

        [Tooltip("Optional fallback prefab for the floating order icon. The exported PNG in Resources/UI/Icons is used first.")]
        public GameObject iconPrefab;

        public DishEntry()
        {
        }

        public DishEntry(string displayName, string[] acceptedNames)
            : this(displayName, acceptedNames, null)
        {
        }

        public DishEntry(string displayName, string[] acceptedNames, GameObject iconPrefab)
        {
            this.displayName = displayName;
            this.acceptedNames = acceptedNames;
            this.iconPrefab = iconPrefab;
        }
    }
}
