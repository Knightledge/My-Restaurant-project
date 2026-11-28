using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A diner customer. Spawned by DinerManager from an FBX model, then walked in
/// a straight line from the entrance to its assigned seat. Each customer owns
/// one order and shows it on a floating TextMeshPro label that billboards to
/// the active camera. After being served it walks back out and destroys itself.
/// </summary>
public class Customer : MonoBehaviour
{
    [Header("Movement")]
    [Tooltip("Metres per second while walking to the seat.")]
    [SerializeField, Min(0.1f)] private float walkSpeed = 3f;

    [Tooltip("Metres per second while walking back out after being served.")]
    [SerializeField, Min(0.1f)] private float leaveSpeed = 4f;

    [Tooltip("How close the customer must get before it counts as seated or gone.")]
    [SerializeField, Min(0.05f)] private float arriveDistance = 0.18f;

    [Tooltip("Extra height added when the customer reaches the seat, so they sit above the floor.")]
    [SerializeField] private float seatedHeightOffset = 0.2f;

    [Header("Order Marker")]
    [Tooltip("Height of the floating order label/icon above the customer root.")]
    [SerializeField] private float labelHeight = 2.2f;

    [Tooltip("Scale applied to the floating text label. TMP text is authored large, then scaled down.")]
    [SerializeField] private float labelScale = 0.1f;

    [Tooltip("Base world-space size of the floating dish icon before the scale multiplier.")]
    [SerializeField] private float iconSize = 0.9f;

    [Tooltip("Multiplier applied to Icon Size at runtime. Raises the icon on existing prefabs without needing to edit them.")]
    [SerializeField, Min(0.01f)] private float iconScaleMultiplier = 1.8f;

    [Tooltip("Optional explicit font for the text fallback. Liberation Sans SDF is used by default.")]
    [SerializeField] private TMP_FontAsset labelFont;

    private DinerManager manager;
    private DinerTable table;
    private Transform seat;
    private string orderName = string.Empty;
    private TextMeshPro label;
    private RawImage orderIcon;
    private GameObject orderIconRoot;
    private bool seated;
    private bool served;

    /// <summary>Fired once when this customer is destroyed or walks out.</summary>
    public event System.Action<Customer> Left;

    /// <summary>The single dish this customer ordered.</summary>
    public string OrderName { get { return orderName; } }

    /// <summary>True after the customer's order has been satisfied.</summary>
    public bool Served { get { return served; } }

    private void Update()
    {
        if (served)
        {
            Vector3 exit = manager != null ? manager.EntrancePosition : transform.position;
            if (WalkTowards(exit, leaveSpeed, arriveDistance))
            {
                Destroy(gameObject);
            }
            return;
        }

        if (seated) return;

        Vector3 target = seat != null ? seat.position : transform.position;
        if (WalkTowards(target, walkSpeed, arriveDistance))
        {
            seated = true;

            // Lift the customer slightly so they sit on the chair instead of the floor.
            Vector3 seatedPosition = transform.position;
            seatedPosition.y = target.y + Mathf.Max(0f, seatedHeightOffset);
            transform.position = seatedPosition;

            Face(table != null ? table.transform.position : transform.position);
        }
    }

    private void LateUpdate()
    {
        Camera camera = FindActiveCamera();
        if (camera == null) return;

        // World-space UI/TMP fronts face their local -Z. Copying the camera's
        // rotation keeps the marker parallel to the screen and facing the lens,
        // including when camera-trigger cameras swap during play.
        Quaternion facing = camera.transform.rotation;

        if (orderIconRoot != null)
        {
            orderIconRoot.transform.rotation = facing;
        }
        else if (label != null)
        {
            label.transform.rotation = facing;
        }
    }

    private void OnDestroy()
    {
        if (label != null)
        {
            Destroy(label.gameObject);
            label = null;
        }

        if (orderIconRoot != null)
        {
            Destroy(orderIconRoot);
            orderIconRoot = null;
            orderIcon = null;
        }

        if (Left != null)
        {
            Left(this);
            Left = null;
        }
    }

    /// <summary>Called by DinerManager right after instantiation.</summary>
    public void Initialize(DinerManager dinerManager, DinerTable dinerTable, Transform seatPoint,
        Vector3 entrancePosition, string dishOrderName)
    {
        manager = dinerManager;
        table = dinerTable;
        seat = seatPoint;
        orderName = dishOrderName ?? string.Empty;
        seated = false;
        served = false;

        transform.position = entrancePosition;
        Face(seat != null ? seat.position : transform.position);
        CreateOrderMarker();
    }

    /// <summary>Marks the order satisfied: label changes and the customer leaves.</summary>
    public void MarkServed()
    {
        if (served) return;
        served = true;
        seated = false;

        // Step back down to floor height before walking out.
        Vector3 standingPosition = transform.position;
        standingPosition.y = manager != null
            ? manager.EntrancePosition.y
            : standingPosition.y - Mathf.Max(0f, seatedHeightOffset);
        transform.position = standingPosition;

        if (label != null)
        {
            label.text = "Served!";
            label.color = new Color(0.55f, 1f, 0.55f, 1f);
        }
        if (orderIcon != null)
        {
            orderIcon.color = new Color(0.55f, 1f, 0.55f, 1f);
        }
    }

    private bool WalkTowards(Vector3 target, float speed, float stoppingDistance)
    {
        Vector3 toTarget = target - transform.position;
        toTarget.y = 0f;
        float distance = toTarget.magnitude;
        if (distance <= stoppingDistance) return true;

        Face(target);
        Vector3 step = toTarget.normalized * Mathf.Min(speed * Time.deltaTime, distance);
        transform.position += step;
        return false;
    }

    private void Face(Vector3 target)
    {
        Vector3 direction = target - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) return;
        transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
    }

    private void CreateOrderMarker()
    {
        Texture icon = manager != null ? manager.GetDishIcon(orderName) : null;
        if (icon != null)
        {
            CreateOrderIcon(icon);
        }
        else
        {
            CreateLabel();
        }
    }

    private void CreateOrderIcon(Texture icon)
    {
        orderIconRoot = new GameObject("OrderIcon");
        orderIconRoot.transform.SetParent(transform, false);
        orderIconRoot.transform.localPosition = new Vector3(0f, labelHeight, 0f);

        RectTransform canvasRect = orderIconRoot.AddComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(100f, 100f);
        float worldSize = Mathf.Max(0.01f, iconSize) * Mathf.Max(0.01f, iconScaleMultiplier);
        orderIconRoot.transform.localScale = Vector3.one * (worldSize / 100f);

        Canvas canvas = orderIconRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 50;

        GameObject imageObject = new GameObject("Icon");
        imageObject.transform.SetParent(orderIconRoot.transform, false);
        RectTransform imageRect = imageObject.AddComponent<RectTransform>();
        imageRect.anchorMin = Vector2.zero;
        imageRect.anchorMax = Vector2.one;
        imageRect.offsetMin = Vector2.zero;
        imageRect.offsetMax = Vector2.zero;

        orderIcon = imageObject.AddComponent<RawImage>();
        orderIcon.texture = icon;
        orderIcon.color = Color.white;
        orderIcon.raycastTarget = false;
    }

    private void CreateLabel()
    {
        GameObject labelObject = new GameObject("OrderLabel");
        labelObject.transform.SetParent(transform, false);
        labelObject.transform.localPosition = new Vector3(0f, labelHeight, 0f);
        labelObject.transform.localScale = Vector3.one * Mathf.Max(0.001f, labelScale);

        label = labelObject.AddComponent<TextMeshPro>();
        if (labelFont == null) labelFont = TMP_Settings.defaultFontAsset;
        if (labelFont == null)
        {
            labelFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        }
        if (labelFont != null) label.font = labelFont;

        label.text = orderName;
        label.fontSize = 36f;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.color = Color.white;
        label.raycastTarget = false;

        RectTransform rect = label.rectTransform;
        rect.sizeDelta = new Vector2(24f, 4f);
    }

    private static Camera FindActiveCamera()
    {
        if (Camera.main != null) return Camera.main;

        Camera[] cameras = Camera.allCameras;
        for (int i = 0; i < cameras.Length; i++)
        {
            if (cameras[i] != null && cameras[i].gameObject.activeInHierarchy) return cameras[i];
        }
        return null;
    }
}
