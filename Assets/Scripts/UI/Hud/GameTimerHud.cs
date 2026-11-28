using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Runtime-built countdown display. Created automatically by DinerManager when
/// no Timer Text is assigned, so the shift timer is visible without needing to
/// build or wire up UI in the scene.
/// </summary>
public class GameTimerHud : MonoBehaviour
{
    private Text timerLabel;
    private Text scoreLabel;

    /// <summary>Returns an existing HUD or creates one at the top of the screen.</summary>
    public static GameTimerHud Ensure()
    {
        GameTimerHud existing = FindAnyObjectByType<GameTimerHud>();
        if (existing != null) return existing;

        GameObject root = new GameObject("Game Timer HUD");
        return root.AddComponent<GameTimerHud>();
    }

    private void Awake()
    {
        if (timerLabel == null) BuildUi();
    }

    /// <summary>Sets the displayed countdown, e.g. "05:00".</summary>
    public void SetTime(string value)
    {
        if (timerLabel != null && timerLabel.text != value) timerLabel.text = value;
    }

    /// <summary>Sets the live score shown underneath the countdown.</summary>
    public void SetScore(int score)
    {
        string value = "Score: " + score;
        if (scoreLabel != null && scoreLabel.text != value) scoreLabel.text = value;
    }

    private void BuildUi()
    {
        GameObject canvasObject = new GameObject("Timer Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 2000;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject background = new GameObject("Timer Background", typeof(RectTransform), typeof(Image));
        background.transform.SetParent(canvasObject.transform, false);

        RectTransform backgroundRect = background.GetComponent<RectTransform>();
        backgroundRect.anchorMin = new Vector2(1f, 1f);
        backgroundRect.anchorMax = new Vector2(1f, 1f);
        backgroundRect.pivot = new Vector2(1f, 1f);
        backgroundRect.anchoredPosition = new Vector2(-18f, -18f);
        backgroundRect.sizeDelta = new Vector2(220f, 64f);

        Image backgroundImage = background.GetComponent<Image>();
        backgroundImage.color = new Color(0.04f, 0.04f, 0.04f, 0.78f);
        backgroundImage.raycastTarget = false;

        GameObject labelObject = new GameObject("Timer Text", typeof(RectTransform), typeof(Text));
        labelObject.transform.SetParent(background.transform, false);

        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(8f, 4f);
        labelRect.offsetMax = new Vector2(-8f, -4f);

        timerLabel = labelObject.GetComponent<Text>();
        timerLabel.font = ResolveFont();
        timerLabel.fontSize = 42;
        timerLabel.fontStyle = FontStyle.Bold;
        timerLabel.alignment = TextAnchor.MiddleCenter;
        timerLabel.color = Color.white;
        timerLabel.raycastTarget = false;
        timerLabel.supportRichText = false;
        timerLabel.text = "05:00";

        GameObject scoreBackground = new GameObject("Score Background", typeof(RectTransform), typeof(Image));
        scoreBackground.transform.SetParent(canvasObject.transform, false);

        RectTransform scoreBackgroundRect = scoreBackground.GetComponent<RectTransform>();
        scoreBackgroundRect.anchorMin = new Vector2(1f, 1f);
        scoreBackgroundRect.anchorMax = new Vector2(1f, 1f);
        scoreBackgroundRect.pivot = new Vector2(1f, 1f);
        scoreBackgroundRect.anchoredPosition = new Vector2(-18f, -90f);
        scoreBackgroundRect.sizeDelta = new Vector2(220f, 44f);

        Image scoreBackgroundImage = scoreBackground.GetComponent<Image>();
        scoreBackgroundImage.color = new Color(0.04f, 0.04f, 0.04f, 0.78f);
        scoreBackgroundImage.raycastTarget = false;

        GameObject scoreObject = new GameObject("Score Text", typeof(RectTransform), typeof(Text));
        scoreObject.transform.SetParent(scoreBackground.transform, false);

        RectTransform scoreRect = scoreObject.GetComponent<RectTransform>();
        scoreRect.anchorMin = Vector2.zero;
        scoreRect.anchorMax = Vector2.one;
        scoreRect.offsetMin = new Vector2(8f, 2f);
        scoreRect.offsetMax = new Vector2(-8f, -2f);

        scoreLabel = scoreObject.GetComponent<Text>();
        scoreLabel.font = ResolveFont();
        scoreLabel.fontSize = 26;
        scoreLabel.fontStyle = FontStyle.Bold;
        scoreLabel.alignment = TextAnchor.MiddleCenter;
        scoreLabel.color = new Color(1f, 0.85f, 0.35f, 1f);
        scoreLabel.raycastTarget = false;
        scoreLabel.supportRichText = false;
        scoreLabel.text = "Score: 0";
    }

    private static Font ResolveFont()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font != null) return font;

        // Older Unity versions used Arial.ttf as the built-in UI font.
        return Resources.GetBuiltinResource<Font>("Arial.ttf");
    }
}
