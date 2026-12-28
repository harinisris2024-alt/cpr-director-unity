using UnityEngine;

public class CPRCloseupPiP : MonoBehaviour
{
    [Header("Close-Up Camera")]
    [Tooltip("Drag your second Camera here (positioned at a side/low angle).")]
    public Camera closeupCamera;

    [Header("Cycle 2 Timing (seconds from Play)")]
    [Tooltip("When the close-up box fades in.")]
    public float showStartTime = 52f;
    [Tooltip("When the close-up box fades out.")]
    public float showEndTime = 69f;
    [Tooltip("Fade in/out duration in seconds.")]
    public float fadeDuration = 0.4f;

    [Header("Testing")]
    [Tooltip("Tick this in Play Mode to position the camera/box without waiting for Cycle 2.")]
    public bool previewAlwaysOn = false;

    [Header("Box Placement (0 to 1 normalized screen %)")]
    public float boxX = 0.03f;       // Left side
    public float boxY = 0.22f;       // Below the top step bar
    public float boxWidth = 0.30f;   // 30% of screen width
    public float boxHeight = 0.30f;  // Adjusted for 16:9 below

    [Header("Style & Label")]
    public string labelText = "CLOSE-UP VIEW  |  Arms straight • 5–6 cm depth";
    public int textureWidth = 640;
    public int textureHeight = 360;
    public float borderThickness = 3f;
    public Color borderColor = new Color(1f, 0.85f, 0.2f, 1f); // Soft yellow

    private RenderTexture _rt;
    private Texture2D _pixel;
    private float _elapsed = 0f;
    private float _alpha = 0f;

    void Awake()
    {
        if (closeupCamera == null)
        {
            Debug.LogWarning("[CPRCloseupPiP] Please assign a Closeup Camera in the Inspector.");
            return;
        }

        // Disable extra AudioListener so Unity doesn't spam warnings
        AudioListener listener = closeupCamera.GetComponent<AudioListener>();
        if (listener != null) listener.enabled = false;

        // Create RenderTexture automatically (no manual asset needed)
        _rt = new RenderTexture(textureWidth, textureHeight, 16, RenderTextureFormat.ARGB32);
        _rt.name = "CPR_CloseupRT_Runtime";
        _rt.Create();

        closeupCamera.targetTexture = _rt;
        closeupCamera.enabled = false;

        // 1x1 white pixel for drawing border and label bar
        _pixel = new Texture2D(1, 1);
        _pixel.SetPixel(0, 0, Color.white);
        _pixel.Apply();
    }

    void Update()
    {
        if (closeupCamera == null) return;

        _elapsed += Time.deltaTime;

        float targetAlpha = 0f;
        if (previewAlwaysOn)
        {
            targetAlpha = 1f;
        }
        else if (_elapsed >= showStartTime && _elapsed <= showEndTime)
        {
            float inAlpha = Mathf.Clamp01((_elapsed - showStartTime) / Mathf.Max(0.01f, fadeDuration));
            float outAlpha = Mathf.Clamp01((showEndTime - _elapsed) / Mathf.Max(0.01f, fadeDuration));
            targetAlpha = Mathf.Min(inAlpha, outAlpha);
        }

        _alpha = targetAlpha;
        // Only render the second camera when visible (saves FPS)
        closeupCamera.enabled = _alpha > 0.001f;
    }

    void OnGUI()
    {
        if (_alpha <= 0.001f || _rt == null || _pixel == null) return;

        // Compute pixel rect (keeps clean 16:9 ratio if boxHeight <= 0)
        float w = Screen.width * boxWidth;
        float h = (boxHeight > 0f) ? Screen.height * boxHeight : w * (9f / 16f);
        float x = Screen.width * boxX;
        float y = Screen.height * boxY;

        Rect viewRect = new Rect(x, y, w, h);
        Rect borderRect = new Rect(
            x - borderThickness,
            y - borderThickness,
            w + borderThickness * 2f,
            h + borderThickness * 2f
        );

        Color prevColor = GUI.color;

        // Border
        GUI.color = new Color(borderColor.r, borderColor.g, borderColor.b, borderColor.a * _alpha);
        GUI.DrawTexture(borderRect, _pixel);

        // Camera feed
        GUI.color = new Color(1f, 1f, 1f, _alpha);
        GUI.DrawTexture(viewRect, _rt, ScaleMode.ScaleAndCrop);

        // Label bar at the bottom of the box
        if (!string.IsNullOrEmpty(labelText))
        {
            float barH = 26f;
            Rect barRect = new Rect(x, y + h - barH, w, barH);

            GUI.color = new Color(0f, 0f, 0f, 0.72f * _alpha);
            GUI.DrawTexture(barRect, _pixel);

            GUIStyle style = new GUIStyle(GUI.skin.label);
            style.alignment = TextAnchor.MiddleCenter;
            style.fontSize = Mathf.Clamp(Mathf.RoundToInt(h * 0.085f), 11, 16);
            style.fontStyle = FontStyle.Bold;
            style.normal.textColor = new Color(1f, 1f, 1f, _alpha);

            GUI.color = new Color(1f, 1f, 1f, _alpha);
            GUI.Label(barRect, labelText, style);
        }

        GUI.color = prevColor;
    }

    void OnDestroy()
    {
        if (closeupCamera != null) closeupCamera.targetTexture = null;
        if (_rt != null)
        {
            _rt.Release();
            Destroy(_rt);
        }
        if (_pixel != null) Destroy(_pixel);
    }
}