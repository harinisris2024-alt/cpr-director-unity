using UnityEngine;

// Adds CPR pushing on top of the animation. Put it on SceneController, next to CPRScene.
[DefaultExecutionOrder(-100)] // runs before CPRScene's camera code, after the animation
public class CPRPush : MonoBehaviour
{
    public float pushesPerMinute = 110f;
    public int sets = 3;                  // counter shows this many sets of 30
    public float depth = 0.05f;
    public float breathPause = 0f;        // hands-only: no pause
    [Header("Tune these in Play mode")]
    public float handHeight = 0.2f;       // wrist height above the chest bone
    public float towardHead = 0f;         // slide hands towards (+) or away from (-) the head
    public float startDelay = 0f;
    public float wristBack = 0.06f;       // bigger = hands move towards the rescuer
    [Header("Kneeling legs")]
    public float kneeHeight = 0.08f;
    public float kneesApart = 0.1f;
    [Header("Patient reaction")]
    public float chestSink = 0.02f;
    public float headJerk = 0f;

    [HideInInspector] public bool holdStill;   // hands on the chest, no pushing

    CPRScene scene;
    Vector3 chestRest, chest;
    Transform spine, hips;
    Transform lArm, lFore, lHand, rArm, rFore, rHand;
    Transform vChest, vNeck;
    Transform[] keep;          // neck and shoulders, which must not sink
    Vector3[] keepRest;
    float timer, weight;
    bool locked;
    int count, total;

    static Transform Bone(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>())
            if (t.name == name || t.name.EndsWith(":" + name)) return t;
        Debug.LogError("[CPRPush] Bone not found: " + name + " on " + root.name);
        return null;
    }

    void Start()
    {
        scene = GetComponent<CPRScene>();
        if (scene == null) { enabled = false; return; }
        Transform r = scene.rescuer, v = scene.victim;
        hips = Bone(r, "Hips"); spine = Bone(r, "Spine");
        lArm = Bone(r, "LeftArm"); lFore = Bone(r, "LeftForeArm"); lHand = Bone(r, "LeftHand");
        rArm = Bone(r, "RightArm"); rFore = Bone(r, "RightForeArm"); rHand = Bone(r, "RightHand");
        vChest = Bone(v, "Spine1"); vNeck = Bone(v, "Neck");
        keep = new[] { vNeck, Bone(v, "LeftShoulder"), Bone(v, "RightShoulder") };
        if (!hips || !spine || !lArm || !lFore || !lHand || !rArm || !rFore || !rHand || !vChest || !vNeck
            || !keep[1] || !keep[2])
            enabled = false;
    }

    void LateUpdate()
    {
        count = 0;
        if (!scene.IsDoingCPR) return;
        if (!holdStill) timer += Time.deltaTime;
        if (!holdStill && timer < startDelay) return;

        if (!locked)
        {
            chest = vChest.position;   // remember the spot once, so the hands don't wander
            chestRest = vChest.localPosition;
            keepRest = new[] { keep[0].localPosition, keep[1].localPosition, keep[2].localPosition };
            locked = true;
        }
        weight = Mathf.MoveTowards(weight, 1f, Time.deltaTime * 2f);

        float beat = 60f / pushesPerMinute;
        float t = Mathf.Max(0f, timer - startDelay) % (30f * beat + breathPause);
        float down = 0f;
        if (!holdStill && t < 30f * beat)
        {
            count = (int)(t / beat) + 1;
            total = (int)(Mathf.Max(0f, timer - startDelay) / beat) + 1;
            down = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * t / beat);
        }

        Vector3 headDir = vNeck.position - vChest.position; headDir.y = 0f;
        Vector3 hand = chest + headDir.normalized * towardHead + Vector3.up * (handHeight - depth * down);
        Vector3 facing = scene.rescuer.forward; facing.y = 0f;
        hand -= facing.normalized * wristBack;   // heel of the hand, not the wrist, on the centre

        // only the chest dips; neck and shoulders stay where they are
        vChest.localPosition = chestRest;
        var stay = new Vector3[3];
        for (int i = 0; i < 3; i++) { keep[i].localPosition = keepRest[i]; stay[i] = keep[i].position; }
        vChest.position += Vector3.down * chestSink * down;
        for (int i = 0; i < 3; i++) keep[i].position = stay[i];

        if (headJerk != 0f)
        {
            Vector3 along = vNeck.position - vChest.position; along.y = 0f;
            Vector3 nodAxis = Vector3.Cross(Vector3.up, along.normalized);
            vNeck.rotation = Quaternion.AngleAxis(headJerk * down, nodAxis) * vNeck.rotation;
        }

        // kneel: knees on the ground, shins back
        Vector3 fwd = scene.rescuer.forward; fwd.y = 0f; fwd.Normalize();
        float ground = scene.rescuer.position.y - scene.cprHeightOffset;
        Transform thigh = Bone0("LeftUpLeg"), shin = Bone0("LeftLeg");
        float thighLength = Vector3.Distance(thigh.position, shin.position);
        Vector3 hp = hips.position;
        hp.y = Mathf.Lerp(hp.y, ground + kneeHeight + thighLength * 0.97f + (hp.y - thigh.position.y), weight);
        hips.position = hp;
        Leg("Left", -1f, fwd, ground);
        Leg("Right", 1f, fwd, ground);

        // lean so the shoulders sit straight above the hands
        float armLength = Vector3.Distance(lArm.position, lFore.position) + Vector3.Distance(lFore.position, lHand.position);
        float halfWidth = Vector3.Distance(lArm.position, rArm.position) * 0.5f;
        float height = Mathf.Sqrt(Mathf.Max(0.01f, armLength * armLength - halfWidth * halfWidth));
        Vector3 wanted = hand + Vector3.up * height;

        Vector3 mid = (lArm.position + rArm.position) * 0.5f;
        Aim(spine, mid - spine.position, wanted - spine.position);

        // straight arms, one hand on top of the other
        Arm(lArm, lFore, lHand, hand, 1f);
        Arm(rArm, rFore, rHand, hand + Vector3.up * 0.035f, -1f);
    }

    Transform Bone0(string name) { return Bone(scene.rescuer, name); }

    void Leg(string side, float sign, Vector3 fwd, float ground)
    {
        Transform thigh = Bone0(side + "UpLeg"), shin = Bone0(side + "Leg");
        Transform foot = Bone0(side + "Foot"), toe = Bone0(side + "ToeBase");
        Vector3 right = scene.rescuer.right; right.y = 0f; right.Normalize();

        float length = Vector3.Distance(thigh.position, shin.position);
        float drop = thigh.position.y - (ground + kneeHeight);
        float reach = Mathf.Sqrt(Mathf.Max(0f, length * length - drop * drop));
        Vector3 knee = thigh.position + Vector3.down * drop + (fwd + right * sign * kneesApart * 4f).normalized * reach;
        Aim(thigh, shin.position - thigh.position, knee - thigh.position);

        float shinLength = Vector3.Distance(shin.position, foot.position);
        float fall = Mathf.Clamp(shin.position.y - (ground + 0.08f), -shinLength, shinLength);
        Vector3 ankle = shin.position + Vector3.down * fall - fwd * Mathf.Sqrt(shinLength * shinLength - fall * fall);
        Aim(shin, foot.position - shin.position, ankle - shin.position);
        Aim(foot, toe.position - foot.position, -fwd + Vector3.down * 0.3f);
    }

    void Aim(Transform bone, Vector3 from, Vector3 to)
    {
        Quaternion turn = Quaternion.FromToRotation(from, to);
        bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * bone.rotation;
    }

    void Arm(Transform upper, Transform fore, Transform hand, Vector3 target, float side)
    {
        // straighten his RIGHT arm only
        if (side < 0f)
        {
            float full = Vector3.Distance(upper.position, fore.position) + Vector3.Distance(fore.position, hand.position);
            Vector3 wantShoulder = target + (upper.position - target).normalized * full * 0.999f;
            upper.position = Vector3.MoveTowards(upper.position, wantShoulder, full * 0.25f * weight);
        }
        float a = Vector3.Distance(upper.position, fore.position);
        float b = Vector3.Distance(fore.position, hand.position);
        Vector3 line = target - upper.position;
        Vector3 dir = line.normalized;
        float d = Mathf.Clamp(line.magnitude, Mathf.Abs(a - b) + 0.001f, a + b);
        float cos = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
        Vector3 outward = Vector3.ProjectOnPlane(-scene.rescuer.right * side, dir).normalized;
        Vector3 elbow = upper.position + dir * (a * cos) + outward * (a * Mathf.Sqrt(1f - cos * cos));
        Aim(upper, fore.position - upper.position, elbow - upper.position);
        Aim(fore, hand.position - fore.position, target - fore.position);

        string prefix = hand.name;
        Transform middle = hand.Find(prefix + "Middle1");
        Transform index = hand.Find(prefix + "Index1");
        Transform pinky = hand.Find(prefix + "Pinky1");
        if (!middle || !index || !pinky) return;

        // fingers point across the chest, palm faces down
        Vector3 across = scene.rescuer.forward; across.y = 0f;
        Aim(hand, middle.position - hand.position, across);
        Vector3 fingers = (middle.position - hand.position).normalized;
        Vector3 back = Vector3.Cross(fingers, index.position - pinky.position) * side;
        Aim(hand, Vector3.ProjectOnPlane(back, fingers), Vector3.ProjectOnPlane(Vector3.up, fingers));
    }

    void OnGUI()
    {
        if (!locked || holdStill || count == 0 || total > sets * 30) return;
        var style = new GUIStyle(GUI.skin.label) { fontSize = 32 };
        GUI.Label(new Rect(20, 20, 600, 50), "Push " + count + " / 30", style);
    }
}