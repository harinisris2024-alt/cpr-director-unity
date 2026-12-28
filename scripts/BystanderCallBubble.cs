using UnityEngine;

public class BystanderCallBubble : MonoBehaviour
{
    [Header("Who is speaking?")]
    [Tooltip("Drag your bystander character GameObject here.")]
    public Transform bystander;

    [Tooltip("Height above her feet (head/shoulder height) + sideways shift.")]
    public Vector3 headOffset = new Vector3(0.85f, 1.9f, 0f);

    [Header("Text & Timing (seconds from Play)")]
    [TextArea(2, 4)]
    public string message = "Calling 108:\n\"A man has collapsed near Central Park pavement. He's not responding. Please send an ambulance.\"";
    public float showStartTime = 24f;
    public float showEndTime = 29f;
    public float fadeDuration = 0.3f;

    [Header("Testing")]
    public bool previewAlwaysOn = false;

    [Header("Bubble Size & Style")]
    public float bubbleWidth = 240f;
    public int fontSize = 13;
    public Color backgroundColor = new Color(0f, 0f, 0f, 0.55f); // Clean dark translucent (matches top bar)
    public Color borderColor = new Color(1f, 1f, 1f, 0.25f);    // Subtle white hairline if border > 0
    public float borderThickness = 0f;                          // 0 = no border

    private Texture2D _pixel;
    private float _elapsed = 0f;
    private float _alpha = 0f;

    void Awake()
    {
        _pixel = new Texture2D(1, 1);
        _pixel.SetPixel(0, 0, Color.white);
        _pixel.Apply();
    }

    void Update()
    {
        _elapsed += Time.deltaTime;

        if (previewAlwaysOn)
        {
            _alpha = 1f;
            return;
        }

        if (_elapsed >= showStartTime && _elapsed <= showEndTime)
        {
            float inA = Mathf.Clamp01((_elapsed - showStartTime) / Mathf.Max(0.01f, fadeDuration));
            float outA = Mathf.Clamp01((showEndTime - _elapsed) / Mathf.Max(0.01f, fadeDuration));
            _alpha = Mathf.Min(inA, outA);
        }
        else
        {
            _alpha = 0f;
        }
    }

    void OnGUI()
    {
        if (_alpha <= 0.001f || bystander == null || Camera.main == null || _pixel == null)
            return;

        Vector3 worldPos = bystander.position + headOffset;
        Vector3 screenPos = Camera.main.WorldToScreenPoint(worldPos);
        if (screenPos.z < 0f) return;

        float guiX = screenPos.x;
        float guiY = Screen.height - screenPos.y;

        GUIStyle textStyle = new GUIStyle(GUI.skin.label);
        textStyle.wordWrap = true;
        textStyle.fontSize = fontSize;
        textStyle.fontStyle = FontStyle.Normal;
        textStyle.normal.textColor = new Color(1f, 1f, 1f, _alpha);
        textStyle.padding = new RectOffset(10, 10, 8, 8);

        float textHeight = textStyle.CalcHeight(new GUIContent(message), bubbleWidth);
        Rect bubbleRect = new Rect(guiX, guiY - textHeight * 0.5f, bubbleWidth, textHeight);

        bubbleRect.x = Mathf.Clamp(bubbleRect.x, 10f, Screen.width - bubbleRect.width - 10f);
        bubbleRect.y = Mathf.Clamp(bubbleRect.y, 10f, Screen.height - bubbleRect.height - 10f);

        Color prev = GUI.color;

        // Optional subtle border (off by default when borderThickness == 0)
        if (borderThickness > 0f)
        {
            Rect borderRect = new Rect(
                bubbleRect.x - borderThickness,
                bubbleRect.y - borderThickness,
                bubbleRect.width + borderThickness * 2f,
                bubbleRect.height + borderThickness * 2f
            );
            GUI.color = new Color(borderColor.r, borderColor.g, borderColor.b, borderColor.a * _alpha);
            GUI.DrawTexture(borderRect, _pixel);
        }

        // Clean dark translucent background
        GUI.color = new Color(backgroundColor.r, backgroundColor.g, backgroundColor.b, backgroundColor.a * _alpha);
        GUI.DrawTexture(bubbleRect, _pixel);

        // Text
        GUI.color = Color.white;
        GUI.Label(bubbleRect, message, textStyle);

        GUI.color = prev;
    }

    void OnDestroy()
    {
        if (_pixel != null) Destroy(_pixel);
    }
}