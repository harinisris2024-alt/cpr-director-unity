using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// Simple walker. Put this script on the character herself.
/// She walks straight ahead (the way she is facing), turns smoothly, then keeps walking.
/// No waypoints needed.
///
/// SETUP: 1) drag the walking-while-texting clip into "Walk Texting"
///        2) put her at the start of the sidewalk, facing along it (the BLUE arrow of the Move tool = the way she faces)
///        3) press Play and tweak the numbers below.
/// </summary>
public class SidewalkWalker : MonoBehaviour
{
    [Header("1. Animation (drag the clip from inside the FBX)")]
    public AnimationClip walkTexting;
    [Tooltip("Raise or lower this if her feet look like they slide on the ground.")]
    public float animationSpeed = 1f;

    [Header("2. Walk and turn")]
    [Tooltip("Metres she walks straight before the turn starts.")]
    public float walkDistance = 15f;
    [Tooltip("Negative = turn LEFT, positive = turn RIGHT. -90 is a normal street corner.")]
    public float turnAngle = -90f;
    [Tooltip("Lower = wider, slower, smoother corner.")]
    public float turnSpeed = 60f;
    [Tooltip("Metres she walks after the turn. 0 = keeps walking forever.")]
    public float distanceAfterTurn = 15f;

    [Header("3. Speed")]
    [Tooltip("Metres per second. A normal walk is about 1.2 to 1.5.")]
    public float walkSpeed = 1.3f;
    [Tooltip("Seconds to wait after pressing Play before she starts.")]
    public float startDelay = 0f;

    enum Phase { WalkingStraight, Turning, WalkingAfter, Finished }
    Phase phase = Phase.WalkingStraight;

    PlayableGraph graph;
    AnimationClipPlayable clipPlayable;
    float animTime, clock, groundY, travelled;
    Quaternion targetRotation;
    bool ready;

    void Start()
    {
        if (walkTexting == null)
        {
            Debug.LogError("[SidewalkWalker] Drag the walking-while-texting clip into 'Walk Texting'.", this);
            enabled = false;
            return;
        }

        groundY = transform.position.y;
        targetRotation = Quaternion.Euler(0f, transform.eulerAngles.y + turnAngle, 0f);

        Animator anim = GetComponent<Animator>();
        if (anim == null) anim = GetComponentInChildren<Animator>();
        if (anim == null) anim = gameObject.AddComponent<Animator>();
        anim.runtimeAnimatorController = null;
        anim.applyRootMotion = false;

        graph = PlayableGraph.Create("SidewalkWalkerGraph");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        var output = AnimationPlayableOutput.Create(graph, "Animation", anim);
        clipPlayable = AnimationClipPlayable.Create(graph, walkTexting);
        clipPlayable.SetSpeed(0);
        output.SetSourcePlayable(clipPlayable);
        graph.Play();
        ready = true;
    }

    void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

    float GroundAt(Vector3 p)
    {
        RaycastHit[] hits = Physics.RaycastAll(p + Vector3.up * 2f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue, y = groundY;
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].transform.IsChildOf(transform)) continue;
            if (hits[i].distance < best) { best = hits[i].distance; y = hits[i].point.y; }
        }
        return y;
    }

    void Update()
    {
        if (!ready) return;
        float dt = Time.deltaTime;
        clock += dt;
        if (clock < startDelay || phase == Phase.Finished) return;

        // animation keeps looping while she walks
        float len = Mathf.Max(0.01f, walkTexting.length);
        animTime += dt * animationSpeed;
        clipPlayable.SetTime(animTime % len);

        float speed = walkSpeed;

        if (phase == Phase.Turning)
        {
            // curve around the corner: keep walking forward while rotating
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, turnSpeed * dt);
            speed *= 0.7f;
            if (Quaternion.Angle(transform.rotation, targetRotation) < 0.5f)
            {
                transform.rotation = targetRotation;
                travelled = 0f;
                phase = Phase.WalkingAfter;
            }
        }

        Vector3 step = transform.forward * speed * dt;
        Vector3 next = transform.position + step;
        next.y = GroundAt(next);
        transform.position = next;

        if (phase == Phase.WalkingStraight)
        {
            travelled += step.magnitude;
            if (travelled >= walkDistance) phase = Phase.Turning;
        }
        else if (phase == Phase.WalkingAfter && distanceAfterTurn > 0f)
        {
            travelled += step.magnitude;
            if (travelled >= distanceAfterTurn) phase = Phase.Finished;
        }
    }
}
