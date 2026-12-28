using UnityEngine;
using UnityEngine.UI;

// Two small diagrams, one at a time. Put it on SceneController.
[DefaultExecutionOrder(60)] // runs after CPRDirector, so it can hide the old depth bar
public class CPRInset : MonoBehaviour
{
    public Vector2 panelPlace = new Vector2(0.87f, 0.6f);   // across, up (0 to 1)
    public float panelSize = 1f;                             // 0.8 = smaller

    CPRDirector director;
    CPRPush push;
    CanvasGroup handPanel, depthPanel;
    RectTransform dot, chest, hands;
    Sprite circle;
    float pushTime;
    Image oldBar;
    Text oldText;

    static readonly Color Dark = new Color(0.06f, 0.07f, 0.09f, 0.8f);
    static readonly Color Skin = new Color(0.85f, 0.66f, 0.52f);
    static readonly Color Bone = new Color(0.96f, 0.93f, 0.86f);
    static readonly Color Yellow = new Color(1f, 0.8f, 0.1f);
    static readonly Color Green = new Color(0.24f, 0.86f, 0.52f);

    void Start()
    {
        director = GetComponent<CPRDirector>();
        push = GetComponent<CPRPush>();
        circle = MakeCircle();

        var root = new GameObject("CPR diagrams", typeof(Canvas), typeof(CanvasScaler));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        // ---------- panel 1: where the hands go (seen from above) ----------
        handPanel = Panel(root.transform, "HAND POSITION", "Lower half of the breastbone");
        Transform h = handPanel.transform;
        Shape(h, Skin, 0, 68, 52, 52, true);            // head
        Shape(h, Skin, 0, -18, 150, 130, false);        // chest
        Shape(h, Skin, -92, -28, 26, 110, false);       // arms
        Shape(h, Skin, 92, -28, 26, 110, false);
        Shape(h, Bone, 0, -12, 18, 96, false);          // breastbone
        dot = Shape(h, Yellow, 0, -36, 40, 40, true);   // where the heel of the hand goes

        // ---------- panel 2: how deep (seen from the side) ----------
        depthPanel = Panel(root.transform, "PUSH 5\u20136 cm", "Then let the chest come back up");
        Transform d = depthPanel.transform;
        Shape(d, Color.gray, 0, -76, 250, 6, false);    // ground
        chest = Shape(d, Skin, 0, -38, 210, 70, false);
        hands = Shape(d, Yellow, 0, 18, 56, 40, false);
        for (int x = -110; x <= 110; x += 22)           // dotted lines: top and bottom of the push
        {
            Shape(d, Color.white, x, -3, 12, 3, false);
            Shape(d, Green, x, -27, 12, 3, false);
        }
    }

    void LateUpdate()
    {
        int s = director.Step;
        Fade(handPanel, s == 4);
        Fade(depthPanel, s == 5);

        if (s == 4) dot.localScale = Vector3.one * (1f + 0.18f * Mathf.Sin(Time.time * 6f));

        // same rhythm as the pushing
        pushTime = s == 5 ? pushTime + Time.deltaTime : 0f;
        float beat = 60f / Mathf.Max(1f, push.pushesPerMinute);
        float down = 0.5f - 0.5f * Mathf.Cos(pushTime / beat * Mathf.PI * 2f);
        float drop = 24f * down;
        chest.sizeDelta = new Vector2(210f, 70f - drop);
        chest.anchoredPosition = new Vector2(0f, -38f - drop * 0.5f);
        hands.anchoredPosition = new Vector2(0f, 18f - drop);

        HideOldDepthBar();
    }

    void HideOldDepthBar()
    {
        if (!oldBar)
        {
            var screen = GameObject.Find("Story screen");
            if (!screen) return;
            var found = screen.transform.Find("Depth bar");
            if (found) oldBar = found.GetComponent<Image>();
            foreach (var x in screen.GetComponentsInChildren<Text>(true))
                if (Mathf.Abs(x.rectTransform.anchorMin.x - 0.91f) < 0.001f) oldText = x;
        }
        if (oldBar) oldBar.enabled = false;
        if (oldText) oldText.text = "";
    }

    static void Fade(CanvasGroup panel, bool show)
    {
        panel.alpha = Mathf.MoveTowards(panel.alpha, show ? 1f : 0f, Time.deltaTime * 3f);
    }

    CanvasGroup Panel(Transform parent, string title, string note)
    {
        var o = new GameObject(title, typeof(Image), typeof(CanvasGroup));
        o.transform.SetParent(parent, false);
        o.GetComponent<Image>().color = Dark;
        var r = (RectTransform)o.transform;
        r.anchorMin = r.anchorMax = panelPlace;
        r.sizeDelta = new Vector2(300f, 290f);
        r.localScale = Vector3.one * panelSize;
        Label(o.transform, title, 28, 122);
        Label(o.transform, note, 18, -122);
        var group = o.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        return group;
    }

    static void Label(Transform parent, string words, int size, float y)
    {
        var o = new GameObject("Label", typeof(Text));
        o.transform.SetParent(parent, false);
        var t = o.GetComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.text = words;
        t.fontSize = size;
        t.alignment = TextAnchor.MiddleCenter;
        t.rectTransform.sizeDelta = new Vector2(290f, 40f);
        t.rectTransform.anchoredPosition = new Vector2(0f, y);
    }

    RectTransform Shape(Transform parent, Color color, float x, float y, float width, float height, bool round)
    {
        var o = new GameObject("Shape", typeof(Image));
        o.transform.SetParent(parent, false);
        var image = o.GetComponent<Image>();
        image.color = color;
        if (round) image.sprite = circle;
        image.rectTransform.sizeDelta = new Vector2(width, height);
        image.rectTransform.anchoredPosition = new Vector2(x, y);
        return image.rectTransform;
    }

    static Sprite MakeCircle()
    {
        var picture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
        for (int x = 0; x < 64; x++)
            for (int y = 0; y < 64; y++)
            {
                float edge = 31.5f - Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f));
                picture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(edge)));
            }
        picture.Apply();
        return Sprite.Create(picture, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f));
    }
}
