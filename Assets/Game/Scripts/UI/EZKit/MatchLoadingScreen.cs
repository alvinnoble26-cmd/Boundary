using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Owned by the persistent GameManager. This view never advances the match,
// waits for an animation, or estimates network progress from elapsed time.
public sealed class MatchLoadingScreen : MonoBehaviour
{
    RectTransform photonRing;
    TMP_Text status;
    int step = -1, fighters = -1;
    bool practice;

    public static MatchLoadingScreen Create(string mode, bool local)
    {
        var root = new GameObject("EZ Match loading", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
            typeof(GraphicRaycaster), typeof(MatchLoadingScreen));
        DontDestroyOnLoad(root);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        var view = root.GetComponent<MatchLoadingScreen>();
        view.practice = local;
        view.Build(mode);
        view.Advance(0);
        return view;
    }

    void Build(string mode)
    {
        // Reuse the menu artwork without spawning a second live star field during scene loading.
        var sky = new GameObject("EZ Horizon", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        sky.transform.SetParent(transform, false);
        sky.texture = Resources.Load<Texture2D>("EntropyHorizon");
        sky.raycastTarget = true;
        var fit = sky.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fit.aspectRatio = 16f / 9f;

        RectTransform Layer(string name, Sprite sprite, float size, Color color)
        {
            var rect = EZ.Img(transform, name, sprite, color).rectTransform;
            EZ.Center(rect, Vector2.one * size, Vector2.zero);
            rect.anchorMin = rect.anchorMax = new Vector2(.73f, .5f);
            return rect;
        }

        Layer("EZ Disc Far", EZSprites.DiscHalf(true), 1260, Color.white);
        Layer("EZ Core", EZSprites.Disc, 173, Color.black);
        photonRing = Layer("EZ Photon Ring", EZSprites.RingThick, 439, EZTheme.Ink);
        Layer("EZ Disc Near", EZSprites.DiscHalf(false), 1260, Color.white);

        TMP_Text Caption(string text, float size, Color color, float y, bool title = false)
        {
            var label = EZ.Txt(transform, "EZ Caption", text, size, color, TextAlignmentOptions.Left, title);
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(.09f, .5f);
            rect.pivot = new Vector2(0, .5f);
            rect.sizeDelta = new Vector2(800, size * 1.5f);
            rect.anchoredPosition = new Vector2(0, y);
            return label;
        }

        Caption("ENTROPY", 96, EZTheme.Ink, 152, true).characterSpacing = 16;
        Caption("ZERO", 96, EZTheme.Accent, 50, true).characterSpacing = 46;
        Caption(mode, 36, EZTheme.Ink, -83, true);
        status = Caption("", 32, EZTheme.Muted, -141);
    }

    public void Advance(int stage)
    {
        if (stage <= step) return;
        step = stage;
        EZTextRoll.Set(status, step == 0 ? (practice ? "Starting local session" : "Connecting to server") :
            step == 1 ? "Loading arena" : "Waiting for players");
        if (step == 2)
        {
            var safe = new GameObject("EZ Safe area", typeof(RectTransform));
            safe.transform.SetParent(transform, false);
            safe.AddComponent<SafeAreaFitter>();
            GameExitButton.Create(safe.transform);
        }
    }

    public void Waiting(int count, int required)
    {
        Advance(2);
        if (fighters == count) return;
        fighters = count;
        status.text = count >= required ? "Preparing round" : $"Waiting for players    {count} / {required}";
    }

    void Update()
    {
        if (EZTheme.MotionEnabled)
            photonRing.localRotation = Quaternion.Euler(0, 0, Time.unscaledTime * 24f);
    }

    public void Dismiss()
    {
        gameObject.SetActive(false);
        Destroy(gameObject);
    }
}
