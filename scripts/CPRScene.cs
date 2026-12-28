using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// ONE script for the whole demo. Put it on an empty object called "SceneController".
///
/// What happens (automatically, nothing to press):
///   1. Both characters stand idle.
///   2. After "collapseDelay" seconds the VICTIM plays the falling animation and stays on the ground.
///   3. After "reactionDelay" more seconds the RESCUER turns to look at the victim ("sees it").
///   4. The RESCUER plays the slow-run animation and runs to the CPR spot, stopping exactly there.
///   5. The RESCUER plays "doing CPR" and the VICTIM plays "receiving CPR" (two separate clips).
///
/// Camera: focuses on the victim while he falls, then follows the rescuer, then holds the CPR view.
///
/// No Animator Controller and no Character Controller are needed.
/// </summary>
public class CPRScene : MonoBehaviour
{
    [Header("1. Characters (drag them from the Hierarchy)")]
    public Transform rescuer;     // the one who runs and gives CPR
    public Transform victim;      // the one who falls

    [Header("2. Rescuer animations (drag the clip from inside each FBX)")]
    public AnimationClip rescuerIdle;
    public AnimationClip rescuerSlowRun;
    public AnimationClip rescuerDoingCPR;

    [Header("3. Victim animations")]
    public AnimationClip victimIdle;
    public AnimationClip victimFalling;
    public AnimationClip victimReceivingCPR;

    [Header("4. Timing (seconds) and speed")]
    public float collapseDelay = 3f;      // seconds after Play before the victim falls
    public float reactionDelay = 1.5f;    // seconds after the fall starts before the rescuer starts running
    public float runSpeed = 2.5f;         // metres per second. Lower = slower. Match it to the run clip so feet don't slide.
    [Range(0.1f, 1f)]
    [Tooltip("Freeze the fall at this fraction of the clip. Lower it if the clip includes getting back up.")]
    public float fallHoldFraction = 1f;
    public float fallGroundOffset = -0.25f; // tune live in Play mode while he's falling/running

    [Header("5. CPR position, relative to the victim (tune these live in Play mode)")]
    [Tooltip("Where the rescuer kneels. Measured from the victim's pivot, in the victim's own directions (X = victim's right, Z = victim's front).")]
    public Vector3 cprOffset = new Vector3(0.6f, 0f, -0.8f);
    [Tooltip("Direction the rescuer faces during CPR, relative to the victim (0, 90, 180, 270, -90).")]
    public float cprYaw = -90f;
    [Tooltip("Raise (+) or lower (-) the rescuer if he floats or sinks.")]
    public float cprHeightOffset = 0.1f;

    [Header("6. Camera - follows the rescuer while he runs, then stays at ONE fixed point during CPR")]
    public Camera cam;
    [Tooltip("Before the rescuer starts running, the camera stays exactly where YOU put it in the Scene view and only turns.")]
    [Header("   Follow phase (rescuer running)")]
    public float followDistance = 5f;     // how far behind the rescuer
    public float followHeight = 1.8f;     // how high above the ground
    public float followSharpness = 3f;    // higher = camera catches up faster
    [Header("   CPR phase (camera stands still)")]
    [Tooltip("OPTIONAL. Make an empty object, move it where you want the camera during CPR, and drag it here. If empty, the numbers below are used.")]
    public Transform cprCameraPoint;
    public float camDistance = 3.5f;
    public float camHeight = 1.4f;
    [Tooltip("Only used when CPR Camera Point is empty. Side of the victim: 0, 90, 180 or 270.")]
    public float camSideAngle = 300f;
    public float cprCamSharpness = 2f;    // how smoothly it glides to the fixed point
    public float lookSharpness = 4f;

    [Header("7. Kneeling pose (the CPR clip is frozen at this point)")]
    [Range(0f, 1f)] public float cprPose = 0.5f;

    [Header("8. Camera focus on the falling person")]
    public float victimZoomFov = 25f;      // smaller number = more zoomed in
    public float holdAfterFall = 1f;       // seconds to keep looking after he is down
    public float zoomSharpness = 2f;       // higher = faster zoom
    float startFov;                        // remembers your camera's normal zoom

    enum Stage { Waiting, Falling, Running, DoingCPR }
    Stage stage = Stage.Waiting;
    float clock, fallStart, groundY, victimStartY;
    Driver rDrv, vDrv;
    Vector3 lookPoint;
    public bool IsDoingCPR => stage == Stage.DoingCPR;

    // ------------------------------------------------------------------ tiny animation player
    class Driver
    {
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        readonly AnimationClipPlayable[] cp;
        readonly AnimationClip[] clips;
        readonly bool[] loop;
        public readonly float[] hold;
        readonly float[] time, w;
        int cur;
        public float freezeCpr = -1f;   // 0..1 holds clip number 2 still
        float blend = 0.25f;

        public Driver(string name, Animator anim, AnimationClip[] clips, bool[] loop, float[] hold)
        {
            this.clips = clips; this.loop = loop; this.hold = hold;
            int n = clips.Length;
            cp = new AnimationClipPlayable[n]; time = new float[n]; w = new float[n];
            anim.runtimeAnimatorController = null;
            anim.applyRootMotion = false;
            graph = PlayableGraph.Create(name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(graph, "Animation", anim);
            mixer = AnimationMixerPlayable.Create(graph, n);
            for (int i = 0; i < n; i++)
            {
                if (clips[i] == null) continue;
                cp[i] = AnimationClipPlayable.Create(graph, clips[i]);
                cp[i].SetSpeed(0);
                graph.Connect(cp[i], 0, mixer, i);
                mixer.SetInputWeight(i, 0f);
            }
            output.SetSourcePlayable(mixer);
            graph.Play();
            cur = 0; w[0] = 1f;
        }

        public void Play(int i, float blendTime)
        {
            if (i == cur) return;
            cur = i; time[i] = 0f; blend = blendTime;
        }

        public void Tick(float dt)
        {
            if (!graph.IsValid() || !mixer.IsValid()) return;
            float sum = 0f;
            for (int i = 0; i < clips.Length; i++)
            {
                w[i] = Mathf.MoveTowards(w[i], i == cur ? 1f : 0f, dt / Mathf.Max(0.01f, blend));
                sum += w[i];
            }
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null) continue;
                time[i] += dt;
                float len = Mathf.Max(0.01f, clips[i].length);
                float t = loop[i] ? time[i] % len : Mathf.Min(time[i], len * hold[i]);
                if (i == 2 && freezeCpr >= 0f) t = len * freezeCpr;
                cp[i].SetTime(t);
                mixer.SetInputWeight(i, sum > 0f ? w[i] / sum : 0f);
            }
        }

        public void Dispose() { if (graph.IsValid()) graph.Destroy(); }
    }

    // ------------------------------------------------------------------ setup
    static Animator FindAnimator(Transform t)
    {
        var a = t.GetComponent<Animator>();
        if (a == null) a = t.GetComponentInChildren<Animator>();
        if (a == null) a = t.gameObject.AddComponent<Animator>();
        return a;
    }

    void Start()
    {
        if (rescuer == null || victim == null)
        {
            Debug.LogError("[CPRScene] Drag the Rescuer and the Victim into the slots on SceneController.", this);
            enabled = false;
            return;
        }
        groundY = rescuer.position.y;
        victimStartY = victim.position.y;

        // Slot order here = the number used in Play(...) below: 0 idle, 1 run / fall, 2 CPR.
        rDrv = new Driver("RescuerGraph", FindAnimator(rescuer),
            new[] { rescuerIdle, rescuerSlowRun, rescuerDoingCPR }, new[] { true, true, true }, new[] { 1f, 1f, 1f });
        vDrv = new Driver("VictimGraph", FindAnimator(victim),
            new[] { victimIdle, victimFalling, victimReceivingCPR }, new[] { true, false, true }, new[] { 1f, fallHoldFraction, 1f });

        if (rescuerIdle == null || rescuerSlowRun == null || rescuerDoingCPR == null ||
            victimIdle == null || victimFalling == null || victimReceivingCPR == null)
            Debug.LogWarning("[CPRScene] One or more animation clips are empty. Fill in all six on SceneController.", this);

        if (cam != null)
        {
            startFov = cam.fieldOfView;
            lookPoint = victim.position + Vector3.up * 0.9f;
            cam.transform.rotation = Quaternion.LookRotation(lookPoint - cam.transform.position, Vector3.up);
        }
    }

    void OnDestroy() { if (rDrv != null) rDrv.Dispose(); if (vDrv != null) vDrv.Dispose(); }

    // ------------------------------------------------------------------ helpers
    // Finds the floor under a point, ignoring the two characters themselves.
    float GroundAt(Vector3 p)
    {
        RaycastHit[] hits = Physics.RaycastAll(p + Vector3.up * 2f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue; float y = groundY;
        for (int i = 0; i < hits.Length; i++)
        {
            Transform h = hits[i].transform;
            if (h.IsChildOf(rescuer) || h.IsChildOf(victim)) continue;
            if (hits[i].distance < best) { best = hits[i].distance; y = hits[i].point.y; }
        }
        return y;
    }

    Vector3 CprPoint() { Vector3 p = victim.TransformPoint(cprOffset); p.y = GroundAt(p); return p; }
    Quaternion CprRotation() { return victim.rotation * Quaternion.Euler(0f, cprYaw, 0f); }

    // ------------------------------------------------------------------ sequence
    void Update()
    {
        if (rDrv == null || vDrv == null) return;
        float dt = Time.deltaTime;
        clock += dt;
        vDrv.hold[1] = fallHoldFraction;

        switch (stage)
        {
            case Stage.Waiting:
                if (clock >= collapseDelay)
                {
                    vDrv.Play(1, 0.15f);          // victim falls and stays down
                    fallStart = clock;
                    stage = Stage.Falling;
                }
                break;

            case Stage.Falling:
                {
                    // the rescuer "sees it": turns to look at the victim
                    Vector3 to = victim.position - rescuer.position; to.y = 0f;
                    if (to.sqrMagnitude > 0.01f)
                        rescuer.rotation = Quaternion.Slerp(rescuer.rotation, Quaternion.LookRotation(to), 6f * dt);
                    if (clock >= fallStart + reactionDelay)
                    {
                        rDrv.Play(1, 0.25f);
                        stage = Stage.Running;
                    }
                    break;
                }

            case Stage.Running:
                RunToCpr(dt);
                break;

            case Stage.DoingCPR:
                {
                    // hold the exact CPR position (also lets you tune the numbers live)
                    Vector3 p = CprPoint(); p.y += cprHeightOffset;
                    float k = 1f - Mathf.Exp(-12f * dt);
                    rescuer.position = Vector3.Lerp(rescuer.position, p, k);
                    rescuer.rotation = Quaternion.Slerp(rescuer.rotation, CprRotation(), k);
                    break;
                }
        }

        rDrv.freezeCpr = cprPose;
        vDrv.freezeCpr = 0f;          // patient holds still; CPRPush moves the chest
        rDrv.Tick(dt);
        vDrv.Tick(dt);
    }

    void RunToCpr(float dt)
    {
        Vector3 goal = CprPoint();
        Vector3 pos = rescuer.position; pos.y = goal.y;
        Vector3 to = goal - pos; to.y = 0f;
        float dist = to.magnitude;

        if (dist <= 0.03f)
        {
            rescuer.position = new Vector3(goal.x, goal.y + cprHeightOffset, goal.z);
            rescuer.rotation = CprRotation();
            rDrv.Play(2, 0.25f);          // rescuer: doing CPR
            FixCprCamera();               // camera spot is chosen ONCE here
            vDrv.Play(2, 0.4f);           // victim: receiving CPR
            stage = Stage.DoingCPR;
            return;
        }

        Vector3 dir = to / dist;
        float a = 1f - Mathf.Clamp01(dist / 1.2f);                         // in the last 1.2 m, turn toward the CPR direction
        Quaternion want = Quaternion.Slerp(Quaternion.LookRotation(dir), CprRotation(), a * a);
        rescuer.rotation = Quaternion.Slerp(rescuer.rotation, want, 10f * dt);
        float slow = Mathf.Min(1.5f, runSpeed);
        float speed = Mathf.Lerp(slow, runSpeed, Mathf.Clamp01((dist - 0.3f) / 1.5f));   // eases in, stops exactly
        Vector3 next = Vector3.MoveTowards(pos, goal, speed * dt);
        next.y = goal.y;                                                    // follows the real floor height
        rescuer.position = next;
    }

    // ------------------------------------------------------------------ camera
    Vector3 cprCamPos;

    Vector3 ActionPoint()
    {
        return Vector3.Lerp(victim.position, rescuer.position, 0.5f) + Vector3.up * 0.9f;
    }

    // Works out the fixed CPR camera position one time, so it can never drift.
    void FixCprCamera()
    {
        if (cprCameraPoint != null) { cprCamPos = cprCameraPoint.position; return; }
        Quaternion side = Quaternion.Euler(0f, victim.eulerAngles.y + camSideAngle, 0f);
        cprCamPos = victim.position + side * Vector3.forward * camDistance + Vector3.up * camHeight;
    }

    void LateUpdate()
    {
        if (victim != null)
        {
            Vector3 vp = victim.position;
            vp.y = (stage == Stage.Falling || stage == Stage.Running)
                ? victimStartY + fallGroundOffset
                : victimStartY;
            victim.position = vp;
        }

        if (victim != null && stage == Stage.DoingCPR)
        {
            var anim = victim.GetComponentInChildren<Animator>();
            if (anim)
            {
                Transform leftArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                Transform rightArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);

                if (leftArm) leftArm.Rotate(0f, 0f, -4f);
                if (rightArm) rightArm.Rotate(0f, 0f, 4f);
            }
        }

        if (cam == null || victim == null || rescuer == null) return;
        float dt = Time.deltaTime;
        Vector3 look;
        float wantFov = startFov;

        // How long the fall lasts
        float fallLength = victimFalling != null ? victimFalling.length * fallHoldFraction : 0f;

        // True before the fall, during the fall, and a little after it
        bool watchVictim = stage == Stage.Waiting ||
                           (stage != Stage.DoingCPR && clock < fallStart + fallLength + holdAfterFall);

        if (watchVictim)
        {
            // FOCUS: camera stays in place, turns to the victim and zooms in
            look = victim.position + Vector3.up * 0.7f;
            wantFov = victimZoomFov;
        }
        else if (stage == Stage.DoingCPR)
        {
            // FIXED: glide to the CPR spot, then stay there
            cam.transform.position = Vector3.Lerp(cam.transform.position, cprCamPos, 1f - Mathf.Exp(-cprCamSharpness * dt));
            look = ActionPoint();
        }
        else
        {
            // FOLLOW: stay behind the rescuer while he runs
            Vector3 back = -rescuer.forward; back.y = 0f;
            Vector3 want = rescuer.position + back.normalized * followDistance + Vector3.up * followHeight;
            cam.transform.position = Vector3.Lerp(cam.transform.position, want, 1f - Mathf.Exp(-followSharpness * dt));
            look = rescuer.position + Vector3.up * 1.2f;
        }

        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, wantFov, 1f - Mathf.Exp(-zoomSharpness * dt));
        lookPoint = Vector3.Lerp(lookPoint, look, 1f - Mathf.Exp(-lookSharpness * dt));
        cam.transform.rotation = Quaternion.LookRotation(lookPoint - cam.transform.position, Vector3.up);
    }
}