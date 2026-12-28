using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.InputSystem;
using UnityEngine.Playables;

// VR step 1: free exploring, a sound draws attention, the patient collapses
// only once the user is looking at him, then the user walks up to him.
public class VRStory : MonoBehaviour
{
    public Transform patient;
    public Transform playerCamera;        // Main Camera inside XR Origin
    public Transform playerRig;           // the XR Origin itself
    public Material uiMaterial;           // any unlit material, used for arrow and panel
    public float leaveDistance = 2.2f;    // beyond this he is no longer "reached"
    public float checkDistance = 5f;      // safety check starts this close
    public float safetyAngle = 60f;       // head turn needed on each side
    public AnimationClip idleClip, fallClip;
    public AudioClip distressClip;        // short groan or cough

    public float exploreTime = 10f;       // seconds of free exploring
    public float viewAngle = 25f;         // degrees from the centre of view
    public float viewDistance = 8f;       // farthest he can be noticed (metres)
    public float lookTime = 1f;           // seconds of looking needed
    public float hintAfter = 5f;          // ignored this long: show arrow
    public float repeatEvery = 6f;        // replay the sound this often
    public float reachDistance = 1.5f;    // how close counts as "reached him"
    public float lyingHeight = 0.15f;     // lower this if he floats

    PlayableGraph graph;
    AnimationMixerPlayable mixer;
    AnimationClipPlayable idle, fall;
    Transform hips, head;
    TextMesh label;
    AudioSource voice;
    float time, looked, nextSound, fallTime, ground;
    bool collapsed, reached, lookedLeft, lookedRight, confirmed, panelMoving;
    Transform arrow;
    Mesh arrowMesh, panelMesh;
    Material arrowMaterial, panelMaterial;
    Transform panel;
    InputAction confirm;
    Vector3 panelDirection;

    // read by VRResponse (step 2)
    public bool PatientDown => collapsed && fallClip && fallTime >= fallClip.length;
    public bool SafetyConfirmed => confirmed;
    public bool Reached => reached;
    bool guidanceOff;
    public void SetGuidance(bool on)
    {
        guidanceOff = !on;
        if (label) label.gameObject.SetActive(on);
        if (arrow && !on) arrow.gameObject.SetActive(false);
    }

    void Start()
    {
        var anim = patient ? patient.GetComponentInChildren<Animator>() : null;
        if (!anim || !anim.isHuman || !playerCamera || !playerRig || !uiMaterial || !idleClip || !fallClip)
        {
            Debug.LogError("[VRStory] Fill patient, camera, rig, UI material and both clips, and set the patient's rig to Humanoid.", this);
            enabled = false;
            return;
        }
        anim.runtimeAnimatorController = null;
        anim.applyRootMotion = false;
        hips = anim.GetBoneTransform(HumanBodyBones.Hips);
        head = anim.GetBoneTransform(HumanBodyBones.Head);
        ground = patient.position.y;

        graph = PlayableGraph.Create("VRPatient");
        mixer = AnimationMixerPlayable.Create(graph, 2);
        idle = AnimationClipPlayable.Create(graph, idleClip);
        fall = AnimationClipPlayable.Create(graph, fallClip);
        graph.Connect(idle, 0, mixer, 0);
        graph.Connect(fall, 0, mixer, 1);
        fall.SetSpeed(0);
        mixer.SetInputWeight(0, 1f);
        AnimationPlayableOutput.Create(graph, "out", anim).SetSourcePlayable(mixer);
        graph.Play();

        // 3D sound coming from the patient
        voice = new GameObject("PatientVoice").AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 1f;          // 1 = fully 3D
        voice.minDistance = 2f;
        voice.maxDistance = 25f;
        if (!distressClip) Debug.LogWarning("[VRStory] No distress clip: only visual hints will show.", this);

        // floating instruction text
        label = new GameObject("Instruction").AddComponent<TextMesh>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.GetComponent<MeshRenderer>().material = label.font.material;
        label.fontSize = 80;
        label.characterSize = 0.012f;
        label.anchor = TextAnchor.MiddleCenter;
        label.alignment = TextAlignment.Center;
        label.text = "";

        // flat arrow shape that points to the right
        arrowMesh = new Mesh();
        arrowMesh.vertices = new[] {
            new Vector3(-0.5f, 0.2f), new Vector3(0f, 0.2f), new Vector3(0f, 0.4f), new Vector3(0.5f, 0f),
            new Vector3(0f, -0.4f), new Vector3(0f, -0.2f), new Vector3(-0.5f, -0.2f) };
        arrowMesh.triangles = new[] { 0, 1, 5, 0, 5, 6, 2, 3, 4 };
        arrowMaterial = new Material(uiMaterial) { color = Color.yellow };
        arrow = new GameObject("GuideArrow", typeof(MeshFilter), typeof(MeshRenderer)).transform;
        arrow.GetComponent<MeshFilter>().mesh = arrowMesh;
        arrow.GetComponent<MeshRenderer>().material = arrowMaterial;
        arrow.localScale = Vector3.one * 0.25f;
        arrow.gameObject.SetActive(false);

        // dark background behind the text
        panelMesh = new Mesh();
        panelMesh.vertices = new[] {
            new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f) };
        panelMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        panelMaterial = new Material(uiMaterial) { color = new Color(0.05f, 0.05f, 0.1f) };
        panel = new GameObject("Panel", typeof(MeshFilter), typeof(MeshRenderer)).transform;
        panel.SetParent(label.transform, false);
        panel.GetComponent<MeshFilter>().mesh = panelMesh;
        panel.GetComponent<MeshRenderer>().material = panelMaterial;

        // A button on the right controller (F on the keyboard for testing)
        confirm = new InputAction("ConfirmSafe", InputActionType.Button);
        confirm.AddBinding("<XRController>{RightHand}/primaryButton");
        confirm.AddBinding("<Keyboard>/f");
        confirm.Enable();

        panelDirection = Flat(playerCamera.forward);
    }

    Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.normalized;
    }

    void Update()
    {
        time += Time.deltaTime;
        if (!collapsed) WaitForAttention();
        else Fall();
    }

    void WaitForAttention()
    {
        if (time < exploreTime) return;   // stage 1: free exploring

        // stage 2: call for attention, and repeat while ignored
        if (time >= nextSound)
        {
            if (distressClip) voice.PlayOneShot(distressClip);
            nextSound = time + repeatEvery;
        }

        // stage 3: has the user looked long enough?
        looked = CanSeePatient() ? looked + Time.deltaTime : 0f;

        // stage 4: collapse
        if (looked >= lookTime)
        {
            collapsed = true;
            if (distressClip) voice.PlayOneShot(distressClip);   // draws the eye back
        }
    }

    Vector3 Chest()
    {
        return hips.position + Vector3.up * 0.3f;
    }

    bool CanSeePatient()
    {
        Vector3 to = Chest() - playerCamera.position;
        if (to.magnitude > viewDistance) return false;                        // too far
        if (Vector3.Angle(playerCamera.forward, to) > viewAngle) return false; // not facing him

        // is a wall or building in the way?
        Vector3 eye = playerCamera.position;
        foreach (RaycastHit hit in Physics.RaycastAll(eye, to.normalized, to.magnitude,
                     Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (!hit.transform.IsChildOf(patient) && !hit.transform.IsChildOf(playerRig))
                return false;
        }
        return true;
    }

    void Fall()
    {
        fallTime += Time.deltaTime;
        float blend = Mathf.Clamp01(fallTime / 0.2f);
        mixer.SetInputWeight(0, 1f - blend);
        mixer.SetInputWeight(1, blend);
        fall.SetTime(Mathf.Min(fallTime, fallClip.length));
    }

    void LateUpdate()
    {
        if (collapsed)
        {
            // keep him on the ground once he is lying down
            float upright = Mathf.Abs(Vector3.Dot((head.position - hips.position).normalized, Vector3.up));
            float flat = Mathf.InverseLerp(0.7f, 0.25f, upright);
            hips.position += Vector3.down * (hips.position.y - (ground + lyingHeight)) * flat;
        }
        voice.transform.position = head.position;
        ShowText();
    }

    void ShowText()
    {
        if (guidanceOff)
        {
            // VRResponse shows the prompts now; keep "reached" up to date
            Vector3 d = hips.position - playerCamera.position;
            d.y = 0f;
            reached = confirmed && d.magnitude < leaveDistance;
            return;
        }
        Vector3 to = hips.position - playerCamera.position;
        to.y = 0f;
        Vector3 forward = playerCamera.forward;
        forward.y = 0f;
        float turn = Vector3.SignedAngle(forward, to, Vector3.up);   // + means he is to the right
        bool down = collapsed && fallTime >= fallClip.length;

        // scene safety: look to both sides of him, once close enough
        bool near = to.magnitude < checkDistance;
        if (down && near)
        {
            if (turn > safetyAngle) lookedLeft = true;
            if (turn < -safetyAngle) lookedRight = true;
        }
        if (lookedLeft && lookedRight && confirm.WasPressedThisFrame()) confirmed = true;
        bool safe = confirmed;

        // updates both ways, so walking away resets it
        reached = safe && to.magnitude < (reached ? leaveDistance : reachDistance);

        bool ignored = !collapsed && time >= exploreTime + hintAfter;

        if (reached) label.text = "Face his upper body.";
        else if (down && !safe && !near) label.text = "A man has collapsed!\nGo towards him.";
        else if (down && !(lookedLeft && lookedRight)) label.text = "A man has collapsed!\nCheck the road:\nlook left "
                 + (lookedLeft ? "(done)" : "") + " and right " + (lookedRight ? "(done)" : "");
        else if (down && !safe) label.text = "Is it safe to approach?\nIf yes, press A or F.";
        else if (down) label.text = "Area is safe.\nGo to him.";
        else if (collapsed) label.text = "He is falling!";
        else if (ignored) label.text = "Someone needs help.";
        else label.text = "";

        // the panel stays still until it is more than 30 degrees off view
        Vector3 look = Flat(playerCamera.forward);
        float off = Vector3.Angle(panelDirection, look);
        if (off > 30f) panelMoving = true;
        if (off < 3f) panelMoving = false;
        if (panelMoving) panelDirection = Vector3.Slerp(panelDirection, look, 3f * Time.deltaTime);

        Vector3 position = reached
            ? hips.position + Vector3.up * 1.2f
            : playerCamera.position + panelDirection * 2f + Vector3.down * 0.3f;
        label.transform.position = position;
        label.transform.rotation = Quaternion.LookRotation(position - playerCamera.position);

        // fit the background to the text
        panel.gameObject.SetActive(label.text != "");
        Bounds box = label.GetComponent<MeshRenderer>().localBounds;
        panel.localPosition = box.center + Vector3.forward * 0.02f;
        panel.localScale = new Vector3(box.size.x + 0.15f, box.size.y + 0.1f, 1f);

        // arrow: left, right, or up (meaning walk forward). Hidden during the safety check.
        bool guide = !reached && (ignored || (collapsed && !down) || (down && (safe || !near)));
        bool offCentre = Mathf.Abs(turn) > viewAngle;
        bool farAway = to.magnitude > (down ? reachDistance : viewDistance);
        arrow.gameObject.SetActive(guide && (offCentre || farAway));
        float point = offCentre ? (turn > 0f ? 0f : 180f) : 90f;
        arrow.position = playerCamera.position + playerCamera.forward * 2f - playerCamera.up * 0.65f;
        arrow.rotation = playerCamera.rotation * Quaternion.Euler(0f, 0f, point);
    }

    void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
        confirm?.Dispose();
        Destroy(panelMesh);
        Destroy(panelMaterial);
        if (label) Destroy(label.gameObject);
        if (voice) Destroy(voice.gameObject);
        if (arrow) Destroy(arrow.gameObject);
        Destroy(arrowMesh);
        Destroy(arrowMaterial);
    }
}
