using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Results overlay shown when the diner timer expires. Put this on an always
/// active object (or directly on the panel) and assign the text fields. The
/// panel can be left inactive in the scene; ShowResults turns it on.
///
/// The restart button and restart key both reload the current scene.
/// </summary>
public class GameResultsUI : MonoBehaviour
{
    [Tooltip("Panel to activate when results are ready. Leave empty to use this GameObject.")]
    [SerializeField] private GameObject panelRoot;

    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text tablesServedText;
    [SerializeField] private TMP_Text dishesServedText;
    [SerializeField] private TMP_Text pointsText;

    [Tooltip("Optional button that restarts the current scene.")]
    [SerializeField] private Button restartButton;

    [Tooltip("Keyboard shortcut used to restart the current scene.")]
    [SerializeField] private Key restartKey = Key.R;

    private bool shown;

    private void Awake()
    {
        if (panelRoot == null) panelRoot = gameObject;

        // Hide the panel at startup, but not if ShowResults was called while
        // this component was still inactive (Unity runs Awake on activation).
        if (!shown && panelRoot.activeSelf) panelRoot.SetActive(false);

        if (restartButton != null) restartButton.onClick.AddListener(Restart);
    }

    private void OnDestroy()
    {
        if (restartButton != null) restartButton.onClick.RemoveListener(Restart);
    }

    private void Update()
    {
        if (!shown) return;

        Keyboard kb = Keyboard.current;
        if (kb != null && kb[restartKey].wasPressedThisFrame) Restart();
    }

    /// <summary>Fills in the final stats and reveals the results panel.</summary>
    public void ShowResults(int tablesServed, int dishesServed, int points)
    {
        shown = true;

        if (titleText != null) titleText.text = "TIME'S UP!";
        if (tablesServedText != null) tablesServedText.text = "Tables served: " + tablesServed;
        if (dishesServedText != null) dishesServedText.text = "Dishes served: " + dishesServed;
        if (pointsText != null) pointsText.text = "Points: " + points;

        // Support a results component that was left inactive in the scene.
        if (!gameObject.activeSelf) gameObject.SetActive(true);

        if (panelRoot == null) panelRoot = gameObject;
        if (!panelRoot.activeSelf) panelRoot.SetActive(true);
    }

    /// <summary>Restarts the current scene with a clean session state.</summary>
    public void Restart()
    {
        shown = false;
        GameSession.Reset();

        Scene scene = SceneManager.GetActiveScene();
        if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
        else SceneManager.LoadScene(scene.name);
    }
}
