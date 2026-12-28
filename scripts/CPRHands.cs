using UnityEngine;

// Put on SceneController, next to CPRDirector and CPRScene.
[DefaultExecutionOrder(-110)]
public class CPRHands : MonoBehaviour
{
    [Header("Step 1: the shoulder tap")]
    public float contactHeight = 0.08f;   // wrist above the shoulder when touching
    public float tapHeight = 0.25f;       // how high the hand lifts
    public float tapsPerSecond = 1.5f;
    public Transform tapSpot;             // optional, leave empty

    [Header("Step 2: side camera while he asks her to call")]
    public bool sideCamera = true;
    public float callCameraDistance = 5f;
    public float callCameraHeight = 1.5f;
    Vector3 callCamPos;

    [Header("Step 3: Lean down to hear heartbeat")]
    public float earChestHeight = 0.14f;  // how close the rescuer's head gets to the chest
    public float listenLeanAngle = 60f;   // max forward lean angle
    public float earTurnAngle = 70f;      // flip to -70 if his face turns the wrong way

    [Header("Raise these if a hand sinks in")]
    public float palmBack = 0.08f;        // keeps wrist back so fingers don't poke through
    public float faceHeight = 0.15f;      // unused in Step 3 now, kept for Inspector compatibility
    [Range(0f, 0.3f)] public float handRaise = 0.08f;   // lifts hands (not the tapping one)
    [Range(0f, 0.4f)] public float restUp = 0.22f;      // resting hand: height above thigh
    [Range(0f, 0.3f)] public float restOut = 0.14f;     // resting hand: out to the side

    CPRDirector director;
    CPRScene scene;
    Transform spine, head, lArm, lFore, lHand, rArm, rFore, rHand, lUp, lLeg, rUp, rLeg;
    Transform vHead, vLeft, vRight, vHips;
    Vector3 faceAxis;
    Quaternion lWrist, rWrist;
    float w, t;
    int last = -1;

    static Transform Bone(Transform root, string name)
    {
        foreach (var x in root.GetComponentsInChildren<Transform>())
            if (x.name.Substring(x.name.IndexOf(':') + 1) == name) return x;
        Debug.LogError("Bone not found: " + name + " in " + root.name);
        return null;
    }

    void Start()
    {
        director = GetComponent<CPRDirector>();
        scene = GetComponent<CPRScene>();
        Transform r = scene.rescuer, v = scene.victim;
        spine = Bone(r, "Spine"); head = Bone(r, "Head");
        lArm = Bone(r, "LeftArm"); lFore = Bone(r, "LeftForeArm"); lHand = Bone(r, "LeftHand");
        rArm = Bone(r, "RightArm"); rFore = Bone(r, "RightForeArm"); rHand = Bone(r, "RightHand");
        lUp = Bone(r, "LeftUpLeg"); lLeg = Bone(r, "LeftLeg");
        rUp = Bone(r, "RightUpLeg"); rLeg = Bone(r, "RightLeg");
        vHead = Bone(v, "Head"); vLeft = Bone(v, "LeftArm"); vRight = Bone(v, "RightArm"); vHips = Bone(v, "Hips");
        lWrist = lHand.localRotation; rWrist = rHand.localRotation;
        faceAxis = Quaternion.Inverse(head.rotation) * r.forward;
    }

    void LateUpdate()
    {
        int s = director.Step;
        if (!scene.IsDoingCPR || s < 1 || s > 3) { last = -1; return; }
        if (s != last) { last = s; w = 0f; t = 0f; if (director.cam) callCamPos = director.cam.transform.position; }
        w = Mathf.MoveTowards(w, 1f, Time.deltaTime * 2f);
        t += Time.deltaTime;

        Vector3 up = Vector3.up;
        Vector3 chest = Vector3.Lerp((vLeft.position + vRight.position) * 0.5f, vHips.position, 0.25f);
        Vector3 a, b;
        float lRaise = handRaise, rRaise = handRaise;

        if (s == 1)          // one hand taps the NEAR shoulder again and again, other rests on his thigh
        {
            Vector3 me = scene.rescuer.position;
            Vector3 near = (vLeft.position - me).sqrMagnitude < (vRight.position - me).sqrMagnitude
                           ? vLeft.position : vRight.position;
            float lift = Mathf.Abs(Mathf.Sin(t * Mathf.PI * tapsPerSecond));
            Vector3 contact = near + up * contactHeight - Flat() * palmBack;
            if (tapSpot) contact = tapSpot.position;
            Lean(contact, 0.85f, 60f);
            Look(vHead.position);
            bool useLeft = Vector3.Distance(lArm.position, contact) < Vector3.Distance(rArm.position, contact);
            Vector3 tapping = contact + up * lift * tapHeight;
            a = useLeft ? tapping : Thigh(lUp, lLeg);
            b = useLeft ? Thigh(rUp, rLeg) : tapping;
            if (useLeft) lRaise = 0f; else rRaise = 0f;
        }
        else if (s == 2)     // point at the girl with one hand, "phone" sign with the other
        {
            Turn(spine, head.position - spine.position, up + Flat() * 0.15f, w);
            a = Thigh(lUp, lLeg);
            b = Thigh(rUp, rLeg);
            if (director.girl)
            {
                // turn his chest and face to her
                Vector3 to = director.girl.position - scene.rescuer.position; to.y = 0f;
                float angle = Mathf.Clamp(Vector3.SignedAngle(Flat(), to, up), -80f, 80f);
                spine.rotation = Quaternion.AngleAxis(angle * 0.4f * w, up) * spine.rotation;
                Look(director.girl.position + up * director.girlFaceHeight);

                Vector3 aim = director.girl.position + up * 1.5f;
                bool leftPoints = Vector3.Distance(lArm.position, aim) < Vector3.Distance(rArm.position, aim);
                Transform pointArm = leftPoints ? lArm : rArm;
                float reach = Vector3.Distance(lArm.position, lFore.position) + Vector3.Distance(lFore.position, lHand.position);

                // straight arm at her, with small jabs: "YOU!"
                Vector3 point = pointArm.position + (aim - pointArm.position).normalized * reach * 0.98f
                                + up * Mathf.Sin(t * 7f) * reach * 0.06f;

                // one clear point; the other hand stays on his thigh
                if (leftPoints) { a = point; lRaise = 0f; }
                else { b = point; rRaise = 0f; }

                //if (sideCamera) SideView();
            }
        }
        else                 // Step 3: lean down and put ear near chest to hear heartbeat/breathing
        {
            // Smoothly dip down for 0..8.5s, then sit back up
            float down = Mathf.Clamp01(t / 1.0f) * Mathf.Clamp01((9.5f - t) / 1.0f);
            Vector3 heartSpot = chest + up * earChestHeight;

            if (down > 0f)
            {
                Vector3 from = head.position - spine.position;
                Vector3 want = Vector3.RotateTowards(from, heartSpot - spine.position, listenLeanAngle * Mathf.Deg2Rad, 0f);
                Turn(spine, from, want, down);

                // Point toward chest, then turn head sideways so ear faces down at the chest
                Look(chest);
                head.rotation = Quaternion.AngleAxis(earTurnAngle * down, Flat()) * head.rotation;
            }

            // Both hands stay cleanly on his thighs (no floating/clipping on the body)
            a = Thigh(lUp, lLeg);
            b = Thigh(rUp, rLeg);
        }

        Arm(lArm, lFore, lHand, a, -1f, lRaise);
        Arm(rArm, rFore, rHand, b, 1f, rRaise);
    }

    // looks at both of them from the side, so the pointing arm is easy to see
    void SideView()
    {
        if (!director.cam) return;
        Transform cam = director.cam.transform;
        Vector3 line = director.girl.position - scene.rescuer.position; line.y = 0f;
        Vector3 middle = (director.girl.position + scene.rescuer.position) * 0.5f + Vector3.up * 1f;
        Vector3 side = Vector3.Cross(Vector3.up, line).normalized;
        if (Vector3.Dot(side, callCamPos - middle) < 0f) side = -side;   // stay on the side the camera was already on

        Vector3 want = middle + side * Mathf.Max(callCameraDistance, line.magnitude * 1.1f) + Vector3.up * callCameraHeight;
        callCamPos = Vector3.Lerp(callCamPos, want, 1f - Mathf.Exp(-3f * Time.deltaTime));
        cam.position = callCamPos;
        cam.rotation = Quaternion.LookRotation(middle - callCamPos, Vector3.up);
    }

    Vector3 Thigh(Transform hip, Transform knee)
    {
        Vector3 outward = hip.position - (lUp.position + rUp.position) * 0.5f; outward.y = 0f;
        return Vector3.Lerp(hip.position, knee.position, 0.5f) + Vector3.up * restUp + outward.normalized * restOut;
    }

    void OnGUI()
    {
        if (last != 3 || t > 10f) return;
        var st = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        st.fontSize = Screen.height / 28; st.normal.textColor = Color.yellow;
        GUI.Label(new Rect(0, Screen.height * 0.16f, Screen.width, Screen.height * 0.08f),
                  "Look. Listen. Feel.  " + Mathf.CeilToInt(10f - t), st);
    }

    Vector3 Flat()
    {
        return Vector3.ProjectOnPlane(Vector3.Cross(rArm.position - lArm.position, Vector3.up), Vector3.up).normalized;
    }

    void Lean(Vector3 hands, float armStretch, float maxAngle)
    {
        float arm = Vector3.Distance(lArm.position, lFore.position) + Vector3.Distance(lFore.position, lHand.position);
        Vector3 shoulders = (lArm.position + rArm.position) * 0.5f;
        Vector3 from = shoulders - spine.position;
        Vector3 to = hands + Vector3.up * arm * armStretch - spine.position;
        to = Vector3.RotateTowards(from, to, maxAngle * Mathf.Deg2Rad, 0f);
        Turn(spine, from, to, w);
    }

    void Look(Vector3 point)
    {
        Vector3 now = head.rotation * faceAxis;
        Vector3 want = Vector3.RotateTowards(now, (point - head.position).normalized, 80f * Mathf.Deg2Rad, 0f);
        Turn(head, now, want, w);
    }

    static void Turn(Transform bone, Vector3 from, Vector3 to, float amount)
    {
        bone.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(from, to), amount) * bone.rotation;
    }

    void Arm(Transform up, Transform lo, Transform hand, Vector3 target, float sign, float raise)
    {
        target += Vector3.up * raise;
        target = Vector3.Lerp(hand.position, target, w);
        Vector3 A = up.position;
        float ab = Vector3.Distance(A, lo.position), bc = Vector3.Distance(lo.position, hand.position);
        Vector3 to = target - A, dir = to.normalized;
        float d = Mathf.Clamp(to.magnitude, Mathf.Abs(ab - bc) + 0.001f, ab + bc - 0.001f);
        Vector3 bend = Vector3.ProjectOnPlane((rArm.position - lArm.position) * sign, dir).normalized;
        float cos = Mathf.Clamp((ab * ab + d * d - bc * bc) / (2f * ab * d), -1f, 1f);
        Vector3 elbow = A + dir * cos * ab + bend * Mathf.Sqrt(1f - cos * cos) * ab;
        Turn(up, lo.position - A, elbow - A, 1f);
        Turn(lo, hand.position - lo.position, A + dir * d - lo.position, 1f);

        Quaternion rest = hand == lHand ? lWrist : rWrist;
        hand.localRotation = Quaternion.Slerp(hand.localRotation, rest, w);
    }
}
