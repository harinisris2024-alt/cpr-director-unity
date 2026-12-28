using UnityEngine;

// Put on SceneController. Raises only the rescuer's upper body while he is doing CPR.
[DefaultExecutionOrder(500)]
public class CPRLift : MonoBehaviour
{
    [Range(-0.1f, 0.2f)] public float lift = 0.05f;   // slide during Play

    CPRDirector director;
    CPRScene scene;
    Transform spine;
    Vector3 saved;
    bool applied;

    void Start()
    {
        director = GetComponent<CPRDirector>();
        scene = GetComponent<CPRScene>();
        foreach (var x in scene.rescuer.GetComponentsInChildren<Transform>())
            if (x.name.Substring(x.name.IndexOf(':') + 1) == "Spine") spine = x;
    }

    void Update()   // undo last frame's lift so it never adds up
    {
        if (applied) spine.localPosition = saved;
        applied = false;
    }

    void LateUpdate()
    {
        if (!spine || !scene.IsDoingCPR || director.Step < 4 || director.Step >= 8) return;
        saved = spine.localPosition;
        spine.position += Vector3.up * lift;
        applied = true;
    }
}
