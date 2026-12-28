using UnityEngine;

// Put on SceneController. Lower-third tip shown for a few seconds when compressions begin.
public class CPRWarning : MonoBehaviour
{
    public string message = "Arms straight. Don't bend elbows.";
    public float seconds = 4f;

    CPRDirector director;
    float shown;

    void Start() { director = GetComponent<CPRDirector>(); }

    void Update()
    {
        if (director.Step == 5) shown += Time.deltaTime;
    }

    void OnGUI()
    {
        if (director.Step != 5 || shown > seconds) return;

        // same scaling as the title text, so it matches at any screen size
        float k = Mathf.Sqrt((Screen.width / 1920f) * (Screen.height / 1080f));
        float fade = Mathf.Min(Mathf.Clamp01(shown / 0.3f), Mathf.Clamp01((seconds - shown) / 0.3f));

        // measure the sentence so the black box fits tightly around it
        string text = "\u26a0  " + message.Replace("\u26a0", "").Trim();
        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false };
        style.padding = new RectOffset();
        style.fontSize = Mathf.RoundToInt(38f * k);
        style.normal.textColor = style.hover.textColor = new Color(1f, 0.25f, 0.25f, fade);
        if (director.titleFont) style.font = director.titleFont;

        Vector2 size = style.CalcSize(new GUIContent(text));
        var box = new Rect((Screen.width - size.x) / 2f - 24f * k, Screen.height - size.y - 60f * k,
                           size.x + 48f * k, size.y + 24f * k);
        Fill(box, new Color(0.06f, 0.07f, 0.09f, 0.8f * fade));
        GUI.Label(box, text, style);
    }

    static void Fill(Rect r, Color c)
    {
        GUI.color = c;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }
}
