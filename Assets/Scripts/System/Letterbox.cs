using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Letter/pillar boxing script to lock the player at 16:9 aspect ratio.
/// Installs on start and persists.
/// </summary>
public class Letterbox : MonoBehaviour
{
    private const float TargetAspect = 16f / 9f;

    /// <summary>
    /// Normalized screen rect of the 16:9 picture.
    /// </summary>
    public static Rect ViewportRect { get; private set; } = new Rect(0f, 0f, 1f, 1f);

    /// <summary>
    /// Size in pixels of the 16:9 picture.
    /// </summary>
    public static Vector2Int ViewportPixels => new Vector2Int(
        Mathf.Max(1, Mathf.RoundToInt(Screen.width * ViewportRect.width)),
        Mathf.Max(1, Mathf.RoundToInt(Screen.height * ViewportRect.height)));

    // Left, Right, Bottom, Top
    private readonly RectTransform[] bars = new RectTransform[4]; 
    private readonly Camera[] cameras = new Camera[16];
    private int lastWidth, lastHeight;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        var go = new GameObject("Letterbox");
        DontDestroyOnLoad(go);
        go.AddComponent<Letterbox>();
    }

    private void Awake()
    {
        var canvasGo = new GameObject("Bars", typeof(Canvas));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue; // above all canvas

        for (int i = 0; i < bars.Length; i++)
        {
            var bar = new GameObject("Bar" + i, typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(canvasGo.transform, false);
            var image = bar.GetComponent<Image>();
            image.color = Color.black;
            image.raycastTarget = false;
            bars[i] = (RectTransform)bar.transform;
        }
        Recalculate();
    }

    private void Recalculate()
    {
        lastWidth = Screen.width;
        lastHeight = Screen.height;
        if (lastWidth <= 0 || lastHeight <= 0) return;

        // Adapted math from YouTube videos :D
        float scaleHeight = ((float)lastWidth / lastHeight) / TargetAspect;
        // Letterboxing:
        if (scaleHeight < 1f) 
        {
            ViewportRect = new Rect(0f, (1f - scaleHeight) / 2f, 1f, scaleHeight);
        }
        // Pillarboxing:
        else
        {
            float scaleWidth = 1f / scaleHeight;
            ViewportRect = new Rect((1f - scaleWidth) / 2f, 0f, scaleWidth, 1f);
        }

        Rect r = ViewportRect;
        // Left, Right, Bottom, Top
        SetBar(bars[0], 0f, 0f, r.xMin, 1f);
        SetBar(bars[1], r.xMax, 0f, 1f, 1f);
        SetBar(bars[2], 0f, 0f, 1f, r.yMin);
        SetBar(bars[3], 0f, r.yMax, 1f, 1f);
    }

    private static void SetBar(RectTransform bar, float xMin, float yMin, float xMax, float yMax)
    {
        bar.anchorMin = new Vector2(xMin, yMin);
        bar.anchorMax = new Vector2(xMax, yMax);
        bar.offsetMin = bar.offsetMax = Vector2.zero;
    }

    private void LateUpdate()
    {
        if (Screen.width != lastWidth || Screen.height != lastHeight) Recalculate();

        int count = Camera.GetAllCameras(cameras);
        for (int i = 0; i < count; i++)
        {
            Camera cam = cameras[i];
            if (cam.cameraType != CameraType.Game || cam.targetTexture != null) continue;
            if (cam.rect != ViewportRect) cam.rect = ViewportRect;
        }
    }
}