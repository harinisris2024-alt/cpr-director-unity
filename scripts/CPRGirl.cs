using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Experimental.Animations;
using UnityEngine.Playables;

// Controls ONLY the girl: walk, see him fall, run to him, phone when he asks.
// Put it on SceneController.
[DefaultExecutionOrder(50)] // runs after the other scripts, so this one decides where she is
public class CPRGirl : MonoBehaviour
{
    public Transform girl;
    public Transform stopPoint;      // where she ends up, near the patient

    [Header("Her animation clips")]
    public AnimationClip walkClip;
    public AnimationClip runClip;        // a looping run, such as Slow Run
    public AnimationClip runToStopClip;  // played once, while she brakes
    public AnimationClip idleClip;
    public AnimationClip phoneClip;

    [Header("Numbers")]
    public float walkSpeed = 1.5f;
    public float runSpeed = 4f;
    public float brakeDistance = 1.6f;   // how far before Stop Point she starts braking
    public float noticeDelay = 1f;   // seconds after he has fallen before she runs
    public float phoneDelay = 2f;    // seconds after step 2 starts before she takes out her phone

    CPRScene scene;
    CPRDirector director;
    PlayableGraph graph;
    AnimationMixerPlayable mixer;
    readonly AnimationClip[] clips = new AnimationClip[5];
    readonly float[] weights = new float[5];
    readonly float[] times = new float[5];
    Vector3 position;
    float timer, askedFor, onPhone;
    bool arrived;

    void Start()
    {
        scene = GetComponent<CPRScene>();
        director = GetComponent<CPRDirector>();
        if (!girl || !stopPoint || !scene || !idleClip || !runClip || !runToStopClip || !phoneClip)
        {
            Debug.LogError("[CPRGirl] Fill Girl, Stop Point, Run Clip, Run To Stop Clip, Idle Clip and Phone Clip.", this);
            enabled = false;
            return;
        }
        position = girl.position;

        clips[0] = walkClip ? walkClip : runClip;
        clips[1] = runClip;
        clips[2] = idleClip;
        clips[3] = phoneClip;
        clips[4] = runToStopClip;

        var animator = girl.GetComponentInChildren<Animator>();
        if (!animator) animator = girl.gameObject.AddComponent<Animator>();
        animator.applyRootMotion = false;

        graph = PlayableGraph.Create("CPRGirl");
        var output = AnimationPlayableOutput.Create(graph, "Girl", animator);
        output.SetSortingOrder((ushort)200);     // wins over any other animation on her
        mixer = AnimationMixerPlayable.Create(graph, 5);
        for (int i = 0; i < 5; i++)
        {
            var player = AnimationClipPlayable.Create(graph, clips[i]);
            player.SetSpeed(0);
            graph.Connect(player, 0, mixer, i);
        }
        output.SetSourcePlayable(mixer);
        graph.Play();
        weights[0] = 1f;
    }

    void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        timer += dt;
        if (director && director.Step >= 2) askedFor += dt;   // time since he asked

        float fallLength = scene.victimFalling ? scene.victimFalling.length * scene.fallHoldFraction : 0f;
        bool noticed = timer >= scene.collapseDelay + fallLength + noticeDelay;
        Vector3 toStop = stopPoint.position - position;
        if (toStop.magnitude < 0.05f) arrived = true;

        int clip;
        float brakeTime = 0f;
        Vector3 faceAt = stopPoint.position;
        float left = toStop.magnitude;

        if (!arrived && noticed && left <= brakeDistance)
        {
            clip = 4;       // brake: slower and slower, the clip keeps pace with the distance
            float speed = Mathf.Max(0.3f, runSpeed * Mathf.Sqrt(left / brakeDistance));
            position = Vector3.MoveTowards(position, stopPoint.position, speed * dt);
            float progress = 1f - Mathf.Sqrt((stopPoint.position - position).magnitude / brakeDistance);
            brakeTime = progress * clips[4].length * 0.99f;
        }
        else if (!arrived && !noticed && !walkClip)
        {
            clip = 2;       // no walking animation: just stand until he has fallen
        }
        else if (!arrived)
        {
            clip = noticed ? 1 : 0;      // walk first, run after she sees him fall
            position = Vector3.MoveTowards(position, stopPoint.position, (noticed ? runSpeed : walkSpeed) * dt);
        }
        else
        {
            bool asked = askedFor >= phoneDelay;             // he has finished asking
            bool finished = onPhone >= clips[3].length;   // whole clip once, including the pocket
            clip = asked && !finished ? 3 : 2;
            if (clip == 3) onPhone += dt;
            faceAt = scene.victim.position;
        }

        girl.position = position;
        Vector3 dir = faceAt - position; dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f)
            girl.rotation = Quaternion.LookRotation(dir);

        // blend smoothly between her clips
        float sum = 0f;
        for (int i = 0; i < 5; i++)
        {
            if (i == clip && weights[i] <= 0f) times[i] = 0f;    // a new clip starts from its beginning
            weights[i] = Mathf.MoveTowards(weights[i], i == clip ? 1f : 0f, dt * 4f);
            sum += weights[i];
        }
        for (int i = 0; i < 5; i++)
        {
            times[i] += dt;
            float length = Mathf.Max(0.01f, clips[i].length);
            float time = times[i] % length;
            if (i == 3) time = Mathf.Min(times[i], length * 0.99f);   // the call never restarts
            if (i == 4)     // never loops
            {
                if (clip == 4) times[4] = brakeTime;
                time = arrived ? length * 0.99f : times[4];
            }
            mixer.GetInput(i).SetTime(time);
            mixer.SetInputWeight(i, weights[i] / Mathf.Max(0.001f, sum));
        }
    }
}
