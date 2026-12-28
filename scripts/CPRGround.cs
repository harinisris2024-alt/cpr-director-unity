using UnityEngine;

// Put on SceneController. Keeps the patient on the ground from the fall until the rescuer arrives.
[DefaultExecutionOrder(200)]   // runs AFTER CPRScene and animations so nothing overwrites the lift
public class CPRGround : MonoBehaviour
{
    [Range(0f, 0.5f)] public float lyingHeight = 0.15f;     // hips above ground when lying flat
    [Range(0f, 0.5f)] public float footOffset = 0.12f;      // min height above ground for feet/toes so shoes stay ON the sidewalk

    CPRScene scene;
    Transform hips, head;
    Transform[] feet;
    float fade = 1f;

    void Start()
    {
        scene = GetComponent<CPRScene>();
        var foundFeet = new System.Collections.Generic.List<Transform>();
        foreach (var x in scene.victim.GetComponentsInChildren<Transform>())
        {
            string n = x.name.Substring(x.name.IndexOf(':') + 1);
            if (n == "Hips") hips = x;
            if (n == "Head") head = x;
            if (n == "LeftFoot" || n == "RightFoot" || n == "LeftAnkle" || n == "RightAnkle" ||
                n == "LeftToeBase" || n == "RightToeBase")
                foundFeet.Add(x);
        }
        feet = foundFeet.ToArray();
        if (!hips || !head) { Debug.LogError("[CPRGround] Hips or Head bone not found."); enabled = false; }
    }

    void LateUpdate()
    {
        // fades away once he is being treated, so the part that already works is untouched
        fade = Mathf.MoveTowards(fade, scene.IsDoingCPR ? 0f : 1f, Time.deltaTime * 2.5f);
        if (fade <= 0f) return;

        float ground = scene.rescuer.position.y;

        // 0 while he is upright, 1 once his body is lying flat
        float upright = Mathf.Abs(Vector3.Dot((head.position - hips.position).normalized, Vector3.up));
        float flat = Mathf.InverseLerp(0.7f, 0.25f, upright);

        // Apply the lying height blend first
        if (flat > 0f)
        {
            float gap = hips.position.y - (ground + lyingHeight);
            hips.position += Vector3.down * gap * flat * fade;
        }

        // Then hard-clamp so NO foot or toe ever goes below ground + footOffset
        if (feet != null && feet.Length > 0)
        {
            float lowest = float.MaxValue;
            foreach (var f in feet)
                if (f && f.position.y < lowest) lowest = f.position.y;

            float sink = (ground + footOffset) - lowest;
            if (sink > 0f)
                hips.position += Vector3.up * sink * fade;
        }
    }
}