using System.Runtime.ConstrainedExecution;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Splines;
using UnityEngine.UI;

// Runs the whole 2-minute storyline. Put it on SceneController with CPRScene, CPRPush and CPRHands.
[DefaultExecutionOrder(-120)]
public class CPRDirector : MonoBehaviour
{
    [System.Serializable]
    public class Line
    {
        public float time;
        public string speaker, text;
        public AudioClip voice;
        public Line(float t, string s, string x) { time = t; speaker = s; text = x; }
    }

    [Header("Objects")]
    public Camera cam;
    public AmbulanceArrival ambulance;
    public Transform ambulanceObject;      // drag the 'ambulance' GameObject directly here
    public float ambulanceLeadTime = 0f;   // 0 = auto-calculate from spline length / speed; >0 = override seconds before her line
    public AudioSource siren;
    public Transform girl;
    public Transform girlSpot;             // empty object where she should stand

    [Header("Guy clips (empty = idle)")]
    public AnimationClip tapClip;
    public AnimationClip breathingClip;
    public AnimationClip kneelClip;

    [Header("Guy's pose while not pushing: slide during Play")]
    [Range(0f, 1f)] public float lookingPose = 0.1f;   // scenes 2, 3 and 4

    [Header("Patient and girl clips")]
    public AnimationClip patientWalk;
    public AnimationClip girlIdle, girlRun, girlPhone, girlWave;

    [Header("Movement")]
    public float fallAt = 5f;
    public float walkDistance = 3f;
    public float girlSpeed = 3f;
    public float girlFaceHeight = 2.3f;     // where he looks, measured up from her feet

    [Header("Scene start times in seconds (1 to 8, then final screen)")]
    public float[] starts = { 0, 10, 15, 18, 28, 32, 75, 90, 97.45f };

    public string[] captions =
    {
        "Sudden collapse",
        "STEP 1: CHECK RESPONSIVENESS",
        "STEP 2: CALL 108",
        "STEP 3: CHECK BREATHING (max 10 s)",
        "STEP 4: HANDS IN CENTRE OF CHEST",
        "STEP 5: PUSH HARD AND FAST (5\u20136 cm, 100\u2013120/min)",
        "DON'T STOP",
        "",
        "Check responsiveness. Call 108.\nStart CPR if breathing is absent or abnormal.\n\n100\u2013120\nCompressions per minute\n\n5\u20136 cm\nCompression depth for adults\n\nAllow full chest recoil.\nKeep pushing until help takes over."
    };

    public Line[] lines =
    {
        new Line(10.3f, "Guy", "Hey! Can you hear me?"),
        new Line(15f, "Guy", "He's not responding. Call 108!"),
        //new Line(20f, "Girl", "A man has collapsed near Central park pavement. He's not responding. Please send an ambulance."),
        new Line(26f, "Guy", "He's not breathing normally!"),
        new Line(37f, "Voice-over", "Push hard and fast. Let the chest rise."),
        new Line(50f, "Voice-over", "Push hard and fast. Let the chest rise."),
        new Line(63f, "Voice-over", "Push hard and fast. Let the chest rise."),
        new Line(82f, "Girl", "The ambulance has arrived!")
    };

    [Header("Camera (optional: one empty object per scene, 1 to 8)")]
    public Transform[] cameraPoints = new Transform[8];
    public float collapseZoom = 30f;        // smaller number = more zoomed in
    public float sideAngle = 300f;
    public float sideDistance = 3.5f;
    public float sideHeight = 2.5f;
    public float topHeight = 4f;
    public bool topViewInScene5 = false;    // from above, his back hides his hands
    public float holdAfterFall = 1f;        // bigger = stays zoomed longer
    public float followDistance = 3.5f;     // behind him while he runs
    public float followHeight = 2f;
    [Range(0f, 2f)] public float cameraUp = 0.9f;   // from step 1: bigger = less ground, girl lower

    [Header("Design")]
    public Font titleFont;                  // optional: drag Poppins-Bold here

    static readonly Color Red = new Color(0.85f, 0.16f, 0.16f, 0.9f);
    static readonly Color Yellow = new Color(1f, 0.78f, 0.1f, 0.95f);
    static readonly Color Green = new Color(0.1f, 0.6f, 0.32f, 0.92f);
    static readonly Color Dark = new Color(0.06f, 0.07f, 0.09f, 0.75f);

    // one entry for each scene: title, small line under it, accent colour
    static readonly string[] Titles = { "SUDDEN COLLAPSE", "CHECK RESPONSE", "CALL 108", "CHECK BREATHING",
                                        "HAND POSITION", "PUSH HARD. PUSH FAST.", "DON'T STOP", "" };
    static readonly string[] Subs = { "", "Tap the shoulders and shout", "Ask someone to call an ambulance",
                                      "No more than 10 seconds", "Centre of the chest",
                                      "5\u20136 cm deep  \u2022  100\u2013120 a minute", "Keep going until help takes over", "" };
    static readonly Color[] Accents = { Red, Yellow, Red, Yellow, Green, Green, Red, Green };

    const string EndCard =
        "<size=52><b>HANDS-ONLY CPR</b></size>\n\n" +
        "<size=44><b><color=#FFD23F>CHECK</color>   \u2192   <color=#FF5252>CALL 108</color>   \u2192   <color=#3DDC84>PUSH</color></b></size>\n\n\n\n\n\n" +
        "<size=32><i><color=#CCCCCC>Allow full chest recoil  Don't stop until help takes over</color></i></size>";

    Text subCap;
    Image strip, accent, subStrip;
    GameObject progress;
    readonly Image[] stepBox = new Image[5];
    readonly Text[] stepNum = new Text[5];

    public int Step { get; private set; }   // read by CPRHands

    // one extra animation layer on a character, on top of the other scripts
    class Layer
    {
        PlayableGraph graph;
        AnimationPlayableOutput output;
        AnimationMixerPlayable mixer;
        AnimationClip[] clips = new AnimationClip[2];
        float[] time = new float[2];
        int now;
        float blend = 1f, weight;

        public Layer(Transform who)
        {
            var anim = who.GetComponentInChildren<Animator>();
            if (!anim) anim = who.gameObject.AddComponent<Animator>();
            anim.applyRootMotion = false;
            graph = PlayableGraph.Create(who.name + " layer");
            output = AnimationPlayableOutput.Create(graph, "Layer", anim);
            output.SetSortingOrder((ushort)100);
            mixer = AnimationMixerPlayable.Create(graph, 2);
            output.SetSourcePlayable(mixer);
            output.SetWeight(0f);
            graph.Play();
            graph.Evaluate(0f);
        }

        public void Tick(AnimationClip clip, float dt)
        {
            if (clip && clip != clips[now])
            {
                now = 1 - now;
                if (clips[now]) { var old = mixer.GetInput(now); graph.Disconnect(mixer, now); old.Destroy(); }
                var p = AnimationClipPlayable.Create(graph, clip);
                p.SetSpeed(0);
                graph.Connect(p, 0, mixer, now);
                clips[now] = clip; time[now] = 0f;
                blend = clips[1 - now] && weight > 0f ? 0f : 1f;
            }
            blend = Mathf.MoveTowards(blend, 1f, dt * 3f);
            weight = Mathf.MoveTowards(weight, clip ? 1f : 0f, dt * 3f);
            for (int i = 0; i < 2; i++)
            {
                if (!clips[i]) continue;
                time[i] += dt;
                mixer.GetInput(i).SetTime(time[i] % Mathf.Max(0.01f, clips[i].length));
                mixer.SetInputWeight(i, i == now ? blend : 1f - blend);
            }
            output.SetWeight(weight);
        }

        public void Destroy() { if (graph.IsValid()) graph.Destroy(); }
    }

    CPRScene scene;
    CPRPush push;
    Layer guy, patient, woman;
    Transform chest;
    GameObject target;
    Text caption, subtitle, depthText, finalText, finalSteps;
    Image black, bar;
    Vector3 fallSpot, walkFrom, camStart, look;
    AudioSource voice;
    SplineAnimate splineAnim;
    float t, lineEnds, normalFov, ambulanceStart;
    int nextLine, lastStep = -1;
    bool ambulanceStarted;

    Transform GetAmbulanceTransform()
    {
        if (ambulanceObject) return ambulanceObject;
        if (ambulance && ambulance.ambulance) return ambulance.ambulance;
        return null;
    }

    void Awake()
    {
        scene = GetComponent<CPRScene>();
        push = GetComponent<CPRPush>();
        foreach (var name in new[] { "CPRSimple", "CPRSteps", "CPRCheck" })
        {
            var old = GetComponent(name) as Behaviour;
            if (old) old.enabled = false;
        }
        if (!cam) cam = scene.cam ? scene.cam : Camera.main;
        scene.cam = null;                   // this script moves the camera
        scene.collapseDelay = fallAt;
        scene.reactionDelay = 1f;
        push.enabled = false;
        push.startDelay = 0f;
        push.breathPause = 0f;              // hands-only: no pause for breaths

        starts[5] = starts[4] + 4f;                                   // hands in centre: 4 s
        float oneBeat = 60f / push.pushesPerMinute;
        float pushEnd = starts[5] + push.sets * 30 * oneBeat;         // last push of the last set
        float arrive = pushEnd - 3 * oneBeat;                         // she speaks at 28 / 30
        lines[lines.Length - 1].time = arrive;
        starts[6] = arrive - 10f;                                     // DON'T STOP + siren
        starts[7] = arrive;                                           // she waves
        starts[8] = pushEnd + 2f;                                     // closing card

        ambulanceStart = arrive;

        if (ambulance)
        {
            ambulance.delayBeforeArrival = 0f;
            ambulance.enabled = false;
            ambulance.sirenAudio = null;    // this script fades the siren in
        }
    }

    // Only runs when you right-click the component header -> "Reset Story"
    [ContextMenu("Reset Story")]
    void ResetStory()
    {
        starts = new float[] { 0, 10, 15, 18, 28, 32, 75, 90, 97.45f };
        captions = new string[] {
            "Sudden collapse",
            "STEP 1: CHECK RESPONSIVENESS",
            "STEP 2: CALL 108",
            "STEP 3: CHECK BREATHING (max 10 s)",
            "STEP 4: HANDS IN CENTRE OF CHEST",
            "STEP 5: PUSH HARD AND FAST (5\u20136 cm, 100\u2013120/min)",
            "DON'T STOP",
            "",
            "Check responsiveness. Call 108.\nStart CPR if breathing is absent or abnormal.\n\n100\u2013120\nCompressions per minute\n\n5\u20136 cm\nCompression depth for adults\n\nAllow full chest recoil.\nKeep pushing until help takes over."
        };
        lines = new Line[] {
            new Line(10.3f, "Guy", "Hey! Can you hear me?"),
            new Line(15f, "Guy", "He's not responding. Call 108!"),
            new Line(20f, "Girl", "A man has collapsed near Central park pavement. He's not responding. Please send an ambulance."),
            new Line(26f, "Guy", "He's not breathing normally!"),
            new Line(37f, "Voice-over", "Push hard and fast. Let the chest rise."),
            new Line(50f, "Voice-over", "Push hard and fast. Let the chest rise."),
            new Line(63f, "Voice-over", "Push hard and fast. Let the chest rise."),
            new Line(82f, "Girl", "The ambulance has arrived!")
        };
    }

    void Start()
    {
        normalFov = cam.fieldOfView;
        camStart = cam.transform.position;
        fallSpot = scene.victim.position;
        walkFrom = fallSpot - scene.victim.forward * walkDistance;
        foreach (var x in scene.victim.GetComponentsInChildren<Transform>())
            if (x.name == "Spine1" || x.name.EndsWith(":Spine1")) chest = x;
        if (!chest) chest = scene.victim;
        look = chest.position;

        guy = new Layer(scene.rescuer);
        patient = new Layer(scene.victim);
        if (girl) woman = new Layer(girl);
        voice = gameObject.AddComponent<AudioSource>();
        MakeScreen();
        MakeTarget();

        var amb = GetAmbulanceTransform();
        if (amb)
        {
            splineAnim = amb.GetComponent<SplineAnimate>();
            if (splineAnim)
            {
                splineAnim.PlayOnAwake = false;
                splineAnim.Restart(false);

                float driveTime = ambulanceLeadTime;
                if (driveTime <= 0f && splineAnim.Container != null && splineAnim.Container.Spline != null)
                {
                    float length = splineAnim.Container.CalculateLength();
                    float speed = Mathf.Max(0.1f, splineAnim.MaxSpeed);
                    driveTime = length / speed;
                }
                ambulanceStart = Mathf.Max(0f, lines[lines.Length - 1].time - driveTime);
            }
            else if (ambulanceLeadTime > 0f)
            {
                ambulanceStart = Mathf.Max(0f, lines[lines.Length - 1].time - ambulanceLeadTime);
            }
        }
        ShowAmbulance(false);
    }

    void OnDestroy()
    {
        if (guy != null) guy.Destroy();
        if (patient != null) patient.Destroy();
        if (woman != null) woman.Destroy();
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        t += dt;
        // hold the story until he has reached the patient
        if (!scene.IsDoingCPR) t = Mathf.Min(t, starts[1] - 0.01f);

        int s = 0;
        for (int i = 0; i < starts.Length; i++) if (t >= starts[i]) s = i;
        Step = s;

        var amb = GetAmbulanceTransform();
        if (amb && !ambulanceStarted && t >= ambulanceStart)
        {
            ambulanceStarted = true;
            ShowAmbulance(true);
            if (splineAnim) splineAnim.Play();
        }

        // patient walks, then CPRScene makes him fall
        bool walking = t < fallAt && patientWalk;
        if (walking) scene.victim.position = Vector3.Lerp(walkFrom, fallSpot, t / fallAt);
        else if (t < fallAt + 0.2f) scene.victim.position = fallSpot;
        patient.Tick(walking ? patientWalk : null, dt);

        // guy
        AnimationClip g = null;
        if (scene.IsDoingCPR && s < 4)
            g = s == 1 ? tapClip : s == 2 ? kneelClip : breathingClip;
        guy.Tick(g, dt);
        if (s >= 1 && s <= 3) scene.cprPose = lookingPose;
        push.holdStill = s == 4;            // scene 5: hands placed, not pushing yet
        push.enabled = s >= 4 && scene.IsDoingCPR;

        MoveGirl(s, dt);

        if (target)
        {
            target.SetActive(s == 4);
            target.transform.position = chest.position + Vector3.up * (push.handHeight - 0.01f);
            float size = 0.22f + 0.03f * Mathf.Sin(t * 6f);
            target.transform.localScale = new Vector3(size, 0.002f, size);
        }

        if (siren && s >= 6)
        {
            bool parked = (splineAnim != null && ambulanceStarted && !splineAnim.IsPlaying) ||
                          (ambulance && ambulance.stopPoint && amb &&
                           Vector3.Distance(amb.position, ambulance.stopPoint.position) < 0.1f);
            siren.loop = true;
            siren.volume = Mathf.Clamp01((t - starts[6]) / 10f);
            if (parked || s >= 8) siren.Stop();
            else if (!siren.isPlaying) siren.Play();
        }

        UpdateScreen(s);
        MoveCamera(s, dt);
    }

    void ShowAmbulance(bool show)
    {
        var amb = GetAmbulanceTransform();
        if (!amb) return;
        amb.gameObject.SetActive(show);
    }

    void MoveGirl(int s, float dt)
    {
        if (woman == null) return;
        AnimationClip c = girlIdle;
        Vector3 faceAt = scene.victim.position;
        if (t > fallAt + 1f && girlSpot)
        {
            Vector3 to = girlSpot.position - girl.position;
            if (to.magnitude > 0.05f)
            {
                girl.position = Vector3.MoveTowards(girl.position, girlSpot.position, girlSpeed * dt);
                c = girlRun;
                faceAt = girlSpot.position;
            }
            else if (s >= 2) c = girlPhone;
            if (s >= 7)
            {
                c = girlWave ? girlWave : girlIdle;
                var amb = GetAmbulanceTransform();
                if (amb) faceAt = amb.position;
            }
        }
        Vector3 dir = faceAt - girl.position; dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f)
            girl.rotation = Quaternion.Slerp(girl.rotation, Quaternion.LookRotation(dir), 6f * dt);
        woman.Tick(c, dt);
    }

    // when the close-up of the fall ends
    float ZoomEnd() { return fallAt + 1f + holdAfterFall; }

    [Header("Side view starts this many seconds before he reaches the patient")]
    public float sideViewEarly = 2f;

    // roughly how many seconds of running he has left
    float TimeToArrive()
    {
        Vector3 to = scene.victim.TransformPoint(scene.cprOffset) - scene.rescuer.position;
        to.y = 0f;
        return to.magnitude / Mathf.Max(0.1f, scene.runSpeed);
    }

    void MoveCamera(int s, float dt)
    {
        Vector3 pos = camStart, want = chest.position;
        Quaternion side = Quaternion.Euler(0f, scene.victim.eulerAngles.y + sideAngle, 0f);

        // true when he is nearly there (or already there)
        bool sideNow = scene.IsDoingCPR || (t >= fallAt + 1.5f && TimeToArrive() <= sideViewEarly);
        bool zoomed = !sideNow && t >= fallAt && t < ZoomEnd();

        if (s >= 1 || sideNow)
        {
            pos = chest.position + side * Vector3.forward * sideDistance + Vector3.up * sideHeight;
            want = chest.position + Vector3.up * cameraUp;
        }
        else if (t >= ZoomEnd())     // zoom out: watch him run from behind
        {
            pos = scene.rescuer.position - scene.rescuer.forward * followDistance + Vector3.up * followHeight;
            want = Vector3.Lerp(scene.rescuer.position + Vector3.up, chest.position, 0.4f);
        }
        if (topViewInScene5 && s == 4 && t < (starts[4] + starts[5]) * 0.5f)
        {
            Vector3 awayFromRescuer = chest.position - scene.rescuer.position;
            awayFromRescuer.y = 0f;
            if (awayFromRescuer.sqrMagnitude < 0.01f) awayFromRescuer = scene.victim.right;
            awayFromRescuer.Normalize();

            pos = chest.position + Vector3.up * 1.4f + awayFromRescuer * 1.6f;
            want = chest.position + Vector3.up * 0.05f;
        }

        int shot = sideNow ? Mathf.Max(s, 1) : s;
        Transform point = shot < cameraPoints.Length ? cameraPoints[shot] : null;
        if (point) pos = point.position;

        float k = 1f - Mathf.Exp(-2.5f * dt);
        cam.transform.position = Vector3.Lerp(cam.transform.position, pos, k);
        look = Vector3.Lerp(look, zoomed ? chest.position : want, zoomed ? 1f : k);
        cam.transform.rotation = Quaternion.LookRotation(look - cam.transform.position, Vector3.up);
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, zoomed ? collapseZoom : normalFov, k);
    }
    float arrivedAt = -1f;

    void UpdateScreen(int s)
    {
        if (s != lastStep)
        {
            lastStep = s;
            if (s == 3 || s == 4) subtitle.text = ""; // clears Step 2's line immediately when Step 3 begins
        }

        if (nextLine < lines.Length && t >= lines[nextLine].time)
        {
            Line l = lines[nextLine++];
            subtitle.text = l.text;
            lineEnds = t + (l.voice ? l.voice.length + 0.5f : 5f);
            if (l.voice) voice.PlayOneShot(l.voice);
        }
        if (t > lineEnds) subtitle.text = "";

        bool end = s >= 8;
        // "Sudden collapse" only while the camera is zoomed in
        bool introHidden = s == 0 && (t < fallAt || t >= ZoomEnd());
        bool titled = !end && !introHidden && s < Titles.Length && Titles[s] != "";
        caption.text = titled ? Titles[s] : "";
        subCap.text = titled ? Subs[s] : "";
        strip.enabled = accent.enabled = titled;
        if (titled) accent.color = Accents[s];
        finalText.text = end ? EndCard : "";
        if (finalSteps)
            finalSteps.text = end
                ? "1. CHECK \u2014 Tap and shout  \u2022  Check breathing (max 10 s)\n" +
                  "2. CALL 108 \u2014 Call an ambulance\n" +
                  "3. PUSH \u2014 5\u20136 cm deep  \u2022  100\u2013120/min"
                : "";

        // progress bar 1-5: current step lit in its colour, finished steps white
        int now = Mathf.Min(s, 5);
        progress.SetActive(!end && s >= 1);
        for (int n = 0; n < 5; n++)
        {
            bool current = n + 1 == now && s <= 6;
            bool passed = n + 1 < now || s >= 7;
            stepBox[n].color = current ? Accents[now] : passed ? new Color(1f, 1f, 1f, 0.8f) : Dark;
            stepBox[n].rectTransform.localScale = Vector3.one * (current ? 1.2f : 1f);
            stepNum[n].color = current && Accents[now] != Yellow ? Color.white : passed || current ? Color.black : Color.white;
        }
        if (end) subtitle.text = "";
        subStrip.enabled = false;
        // short fade to black that hides the patient's change of pose
        if (scene.IsDoingCPR && arrivedAt < 0f) arrivedAt = t;
        float dip = 0f;
        if (arrivedAt >= 0f) dip = Mathf.Clamp01((arrivedAt + 0.45f - t) / 0.3f);
        else if (t > fallAt + 1.5f) dip = Mathf.Clamp01((0.6f - TimeToArrive()) / 0.4f);
        float endFade = end ? Mathf.Clamp01((t - starts[8]) / 2f) : 0f;
        black.color = new Color(0f, 0f, 0f, Mathf.Max(dip, endFade));

        // depth graphic: the bar moves down and up with each push
        bool show = s == 5 && scene.IsDoingCPR;
        bar.enabled = show;
        float beat = 60f / Mathf.Max(1f, push.pushesPerMinute);
        float phase = ((t - starts[5]) % beat) / beat;
        float down = 0.5f - 0.5f * Mathf.Cos(phase * Mathf.PI * 2f);
        bar.rectTransform.anchoredPosition = new Vector2(-120f, 80f - 160f * down);
        depthText.text = show ? (phase < 0.5f ? "\u25bc PUSH" : "\u25b2 RELEASE") + "\n5\u20136 cm" : "";
    }

    void MakeScreen()
    {
        var root = new GameObject("Story screen", typeof(Canvas), typeof(CanvasScaler));
        root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // title strip with a coloured edge
        strip = MakeBox(root.transform, Dark, new Vector2(0.5f, 0.885f), new Vector2(1000f, 108f));
        accent = MakeBox(root.transform, Red, new Vector2(0.5f, 0.885f), new Vector2(14f, 108f));
        accent.rectTransform.anchoredPosition = new Vector2(-500f, 0f);
        caption = MakeText(root.transform, 50, new Vector2(0.5f, 0.901f));
        subCap = MakeText(root.transform, 28, new Vector2(0.5f, 0.86f));
        subCap.color = new Color(0.9f, 0.9f, 0.9f);

        // dark backing behind the spoken lines
        subStrip = MakeBox(root.transform, Dark, new Vector2(0.5f, 0.09f), new Vector2(1400f, 118f));
        subtitle = MakeText(root.transform, 38, new Vector2(0.5f, 0.09f));
        subtitle.rectTransform.sizeDelta = new Vector2(1340f, 118f);
        depthText = MakeText(root.transform, 40, new Vector2(0.91f, 0.3f));

        // progress bar
        progress = new GameObject("Progress", typeof(RectTransform));
        progress.transform.SetParent(root.transform, false);
        var holder = (RectTransform)progress.transform;
        holder.anchorMin = holder.anchorMax = new Vector2(0.5f, 0.967f);
        MakeBox(holder, Dark, new Vector2(0.5f, 0.5f), new Vector2(400f, 6f));
        for (int n = 0; n < 5; n++)
        {
            var at = new Vector2((n - 2) * 100f, 0f);
            stepBox[n] = MakeBox(holder, Dark, new Vector2(0.5f, 0.5f), new Vector2(56f, 42f));
            stepBox[n].rectTransform.anchoredPosition = at;
            stepNum[n] = MakeText(holder, 30, new Vector2(0.5f, 0.5f));
            stepNum[n].rectTransform.anchoredPosition = at;
            stepNum[n].rectTransform.sizeDelta = new Vector2(56f, 42f);
            stepNum[n].GetComponent<Outline>().enabled = false;
            stepNum[n].text = (n + 1).ToString();
        }

        var b = new GameObject("Depth bar", typeof(Image));
        b.transform.SetParent(root.transform, false);
        bar = b.GetComponent<Image>();
        bar.color = new Color(1f, 0.8f, 0f);
        bar.rectTransform.anchorMin = bar.rectTransform.anchorMax = new Vector2(1f, 0.55f);
        bar.rectTransform.sizeDelta = new Vector2(100f, 24f);

        var f = new GameObject("Fade", typeof(Image));
        f.transform.SetParent(root.transform, false);
        black = f.GetComponent<Image>();
        black.color = Color.clear;
        black.rectTransform.anchorMin = Vector2.zero;
        black.rectTransform.anchorMax = Vector2.one;
        black.rectTransform.offsetMin = black.rectTransform.offsetMax = Vector2.zero;

        finalText = MakeText(root.transform, 50, new Vector2(0.5f, 0.5f));
        finalText.rectTransform.sizeDelta = new Vector2(1700f, 950f);

        finalSteps = MakeText(root.transform, 32, new Vector2(0.5f, 0.43f));
        finalSteps.alignment = TextAnchor.MiddleLeft;
        finalSteps.lineSpacing = 1.45f;
        finalSteps.rectTransform.sizeDelta = new Vector2(980f, 220f);
        finalSteps.GetComponent<Outline>().enabled = false;

        if (titleFont)
            foreach (var x in root.GetComponentsInChildren<Text>(true)) x.font = titleFont;
    }

    static Image MakeBox(Transform parent, Color color, Vector2 at, Vector2 size)
    {
        var o = new GameObject("Box", typeof(Image));
        o.transform.SetParent(parent, false);
        var image = o.GetComponent<Image>();
        image.color = color;
        image.rectTransform.anchorMin = image.rectTransform.anchorMax = at;
        image.rectTransform.sizeDelta = size;
        return image;
    }

    static Text MakeText(Transform parent, int size, Vector2 at)
    {
        var o = new GameObject("Text", typeof(Text), typeof(Outline));
        o.transform.SetParent(parent, false);
        var text = o.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        text.alignment = TextAnchor.MiddleCenter;
        text.rectTransform.anchorMin = text.rectTransform.anchorMax = at;
        text.rectTransform.sizeDelta = new Vector2(1700f, 220f);
        return text;
    }

    //THE GLOWW PAART
    void MakeTarget()
    {
        target = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        target.name = "Hand target";
        DestroyImmediate(target.GetComponent<Collider>());
        Material m = target.GetComponent<Renderer>().material;
        m.SetFloat("_Mode", 3);
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.DisableKeyword("_ALPHATEST_ON");
        m.EnableKeyword("_ALPHABLEND_ON");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = 3000;
        m.color = new Color(1f, 0.85f, 0.1f, 0.35f);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", new Color(1f, 0.85f, 0.1f) * 0.8f);
        target.SetActive(false);
    }
}