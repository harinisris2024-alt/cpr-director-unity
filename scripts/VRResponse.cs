using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

// VR step 2: after VRStory's safety check, kneel beside the patient,
// then demonstrate checking the patient's responsiveness.
public class VRResponse : MonoBehaviour
{
    public enum State { WaitingForSafety, Approach, ReadyToKneel, Kneeling, ReadyForDemonstration, DemonstratingTap, Unresponsive }

    public VRStory story;
    public XROrigin origin;
    public Material uiMaterial;

    public float kneelEyeHeight = 1f;     // minimum eye height above ground when kneeling
    public float eyeAboveShoulder = 0.75f;
    const float MinimumSideDistance = 0.8f;
    const float ReachEnd = 1.08f;
    const float FirstContact = 1.39f;
    const float SecondContact = 2.20f;
    const float ContactDuration = 0.13f;
    const float Release = SecondContact + ContactDuration;
    const float DemonstrationEnd = 3.55f;
    static readonly Vector3 ModelPalm = new Vector3(-0.001f, -0.001f, -0.032f);
    static readonly Vector3 ModelWrist = new Vector3(0f, 0f, -0.08f);

    [Min(MinimumSideDistance)]
    public float sideDistance = MinimumSideDistance; // horizontal distance from his shoulder
    public float fadeTime = 0.35f;
    public float alongBody = 0.3f;      // kneel this far from the shoulder towards his waist

    public State Current { get; private set; }
    public event Action<State> StateChanged;   // later steps can listen for Unresponsive
    InputAction confirm;
    Transform hips, head, leftShoulder, rightShoulder, shoulder;
    Canvas prompt;
    Text label;
    CanvasGroup fade;
    float stateTime, fadeClock;
    Vector3 kneelingPromptPosition;
    Quaternion kneelingPromptRotation;
    GameObject demonstrationHand;
    Transform demonstrationForearm;
    Material handMaterial, sleeveMaterial;
    Vector3 reachDirection, restOffset;
    readonly List<(Transform joint, Quaternion relaxed, Quaternion open)> fingers = new();
    bool moved;
    readonly List<Behaviour> disabled = new List<Behaviour>();
    CharacterController body;
    bool bodyWasEnabled;

    Transform Cam => origin.Camera.transform;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void PreferHardwareTracking()
    {
        if (!XRSettings.isDeviceActive) return;
        var response = FindAnyObjectByType<VRResponse>(FindObjectsInactive.Include);
        var simulator = FindAnyObjectByType<XRInteractionSimulator>(FindObjectsInactive.Include);
        // The scene simulator can remove physical HMD input devices in OnEnable.
        if (response && simulator && simulator.gameObject.scene == response.gameObject.scene)
            simulator.gameObject.SetActive(false);
    }

    void Start()
    {
        var anim = story && story.patient ? story.patient.GetComponentInChildren<Animator>() : null;
        if (!anim || !anim.isHuman || !origin || !origin.Camera || !uiMaterial)
        {
            Debug.LogError("[VRResponse] Fill story, origin, camera and UI material.", this);
            enabled = false;
            return;
        }
        hips = anim.GetBoneTransform(HumanBodyBones.Hips);
        head = anim.GetBoneTransform(HumanBodyBones.Head);
        leftShoulder = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        rightShoulder = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);

        confirm = new InputAction("ResponseConfirm", InputActionType.Button);
        confirm.AddBinding("<XRController>{RightHand}/primaryButton");   // A
        confirm.AddBinding("<Keyboard>/f");
        confirm.Enable();
        BuildUI();
        BuildDemonstrationHand();
    }

    void Go(State next)
    {
        Current = next;
        stateTime = 0f;
        string pose = next == State.ReadyForDemonstration || next == State.Unresponsive
            ? $", eye {Cam.position:F2}, XR Origin {origin.Origin.transform.position:F2}"
            : "";
        Debug.Log($"[VRResponse] State: {next}{pose}", this);
        StateChanged?.Invoke(next);
    }

    bool Pressed() => stateTime > 0.6f && confirm.WasPressedThisFrame();

    void Update()
    {
        stateTime += Time.deltaTime;
        switch (Current)
        {
            case State.WaitingForSafety:
                if (story.PatientDown && story.SafetyConfirmed) Go(State.Approach);
                break;
            case State.Approach:
                if (story.Reached) { story.SetGuidance(false); Go(State.ReadyToKneel); }
                break;
            case State.ReadyToKneel:
                if (!story.Reached) { story.SetGuidance(true); Go(State.Approach); }
                else if (Pressed()) { fadeClock = 0f; moved = false; LockLocomotion(); Go(State.Kneeling); }
                break;
            case State.Kneeling:
                Fade();
                break;
            case State.ReadyForDemonstration:
                if (confirm.WasPressedThisFrame()) Go(State.DemonstratingTap);
                break;
            case State.DemonstratingTap:
                if (stateTime >= DemonstrationEnd) Go(State.Unresponsive);
                break;
        }
        // no exit from Unresponsive yet: stay kneeling for the next step
    }

    // fade to black, move the rig (never rotate it), fade back
    void Fade()
    {
        fadeClock += Time.deltaTime;
        if (!moved)
        {
            fade.alpha = Mathf.Clamp01(fadeClock / fadeTime);
            if (fade.alpha >= 1f) { MoveBeside(); moved = true; fadeClock = 0f; }
        }
        else
        {
            fade.alpha = 1f - Mathf.Clamp01(fadeClock / fadeTime);
            if (fade.alpha <= 0f) Go(State.ReadyForDemonstration);
        }
    }

    void MoveBeside()
    {
        Vector3 axis = Vector3.ProjectOnPlane(head.position - hips.position, Vector3.up).normalized;
        Vector3 across = Vector3.Cross(Vector3.up, axis);
        Vector3 chest = (leftShoulder.position + rightShoulder.position) * 0.5f;
        float approachSide = Vector3.Dot(Cam.position - chest, across);
        // Stay on the approach side. Near the centreline, use the direction of approach.
        float side = Mathf.Abs(approachSide) >= 0.15f ? Mathf.Sign(approachSide)
            : Vector3.Dot(Cam.forward, across) > 0f ? -1f : 1f;
        shoulder = Vector3.Dot(leftShoulder.position - rightShoulder.position, across) * side > 0f
            ? leftShoulder : rightShoulder;

        float ground = story.patient.position.y;
        Vector3 eye = shoulder.position + across * side * Mathf.Max(sideDistance, MinimumSideDistance) - axis * alongBody;
        eye.y = ground + Mathf.Max(kneelEyeHeight, shoulder.position.y - ground + eyeAboveShoulder);
        origin.MoveCameraToWorldLocation(eye);

        // A fixed world-space panel above the patient's silhouette leaves the shoulder in view.
        Vector3 towardChest = Vector3.ProjectOnPlane(chest - eye, Vector3.up).normalized;
        kneelingPromptPosition = eye + towardChest * 1.6f + Vector3.down * 0.42f;
        kneelingPromptRotation = Quaternion.LookRotation(kneelingPromptPosition - eye);

        // Anchor the reach to the kneeling pose so looking around cannot drag the hand.
        Vector3 right = Vector3.Cross(Vector3.up, towardChest);
        Vector3 toShoulder = Vector3.ProjectOnPlane(shoulder.position - eye, Vector3.up);
        reachDirection = (toShoulder - right * 0.20f).normalized;
        restOffset = -toShoulder + right * 0.26f + Vector3.up * 0.09f;
    }

    void LockLocomotion()
    {
        foreach (var provider in origin.GetComponentsInChildren<LocomotionProvider>())
            if (provider.enabled) { provider.enabled = false; disabled.Add(provider); }
        body = origin.GetComponent<CharacterController>();
        if (body) { bodyWasEnabled = body.enabled; body.enabled = false; }
    }

    // for later steps (e.g. standing up again)
    public void UnlockLocomotion()
    {
        foreach (var b in disabled) if (b) b.enabled = true;
        disabled.Clear();
        if (body) body.enabled = bodyWasEnabled;
        body = null;
    }

    void LateUpdate()
    {
        AnimateDemonstration();
        ShowText();
    }

    void AnimateDemonstration()
    {
        if (!demonstrationHand) return;
        bool showing = Current == State.DemonstratingTap;
        if (demonstrationHand.activeSelf != showing) demonstrationHand.SetActive(showing);
        if (!showing) return;

        float reach = SmoothPhase(0f, ReachEnd) - SmoothPhase(Release + 0.12f, DemonstrationEnd);
        float lift = PatLift(stateTime);
        float contactHeight = shoulder == leftShoulder ? 0.17f : 0.182f;
        Vector3 contact = shoulder.position + Vector3.up * contactHeight;
        Vector3 palm = contact + restOffset * (1f - reach)
            + (Vector3.up * 0.18f - reachDirection * 0.04f) * (lift * reach);

        // Let the wrist lead the rebound, then open the fingers as the palm lands.
        float wristLift = PatLift(stateTime + 0.045f);
        float roll = Mathf.Lerp(25f, 4f * wristLift, reach);
        float pitch = Mathf.Lerp(12f, -5f - 10f * wristLift, reach);
        Quaternion rotation = Quaternion.LookRotation(reachDirection, Vector3.up)
            * Quaternion.Euler(pitch, 9f * (1f - reach), roll);
        demonstrationHand.transform.SetPositionAndRotation(palm - rotation * ModelPalm, rotation);
        float open = reach * (1f - lift * 0.65f);
        foreach (var finger in fingers)
            finger.joint.localRotation = Quaternion.Slerp(finger.relaxed, finger.open, open);

        if (demonstrationForearm)
        {
            Vector3 wrist = demonstrationHand.transform.TransformPoint(ModelWrist);
            Vector3 elbowDirection = reachDirection + Vector3.up * (0.36f + 0.37f * lift * reach);
            Quaternion forearmRotation = Quaternion.LookRotation(elbowDirection) * Quaternion.Euler(0f, 0f, roll * 0.55f);
            demonstrationForearm.SetPositionAndRotation(wrist + rotation * Vector3.forward * 0.009f, forearmRotation);
        }
    }

    float SmoothPhase(float start, float end) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, stateTime));

    static float PatLift(float time)
    {
        // Module 1's sinusoidal lift, with a brief palm rest at each end.
        if (time < FirstContact)
        {
            float descent = Mathf.InverseLerp(ReachEnd, FirstContact, time);
            return Mathf.Cos(descent * Mathf.PI * 0.5f);
        }
        if (time < SecondContact)
        {
            float rebound = Mathf.InverseLerp(FirstContact + ContactDuration, SecondContact, time);
            return Mathf.Sin(rebound * Mathf.PI);
        }
        return Mathf.Sin(Mathf.InverseLerp(Release, Release + 0.39f, time) * Mathf.PI * 0.5f);
    }

    void ShowText()
    {
        label.text = Current switch
        {
            State.ReadyToKneel => "Face his upper body.\nPress A or F to kneel beside him.",
            State.ReadyForDemonstration => "Press A or F to check responsiveness.",
            State.DemonstratingTap when stateTime < ReachEnd => "Shout\n\"Are you okay?\"",
            State.DemonstratingTap when stateTime < Release => "Tap the shoulder",
            State.DemonstratingTap => "Shout again\n\"Are you okay?\"",
            State.Unresponsive => "The patient is unresponsive.",
            _ => ""
        };
        prompt.gameObject.SetActive(label.text.Length > 0);
        if (Current == State.ReadyToKneel)
        {
            Vector3 flat = Vector3.ProjectOnPlane(Cam.forward, Vector3.up).normalized;
            Vector3 position = Cam.position + flat * 1.5f;
            prompt.transform.SetPositionAndRotation(position, Quaternion.LookRotation(flat));
        }
        else if (shoulder)
        {
            prompt.transform.SetPositionAndRotation(kneelingPromptPosition, kneelingPromptRotation);
        }
    }

    void BuildDemonstrationHand()
    {
        var model = Resources.Load<GameObject>("CPRHands/RightHand");
        if (!model)
        {
            Debug.LogError("[VRResponse] The demonstration hand model is missing.", this);
            return;
        }
        demonstrationHand = Instantiate(model);
        demonstrationHand.name = "ResponsivenessDemoHand";
        demonstrationHand.SetActive(false);
        var renderer = demonstrationHand.GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (renderer)
        {
            handMaterial = new Material(renderer.sharedMaterial) { color = new Color(0.60f, 0.42f, 0.34f) };
            renderer.sharedMaterial = handMaterial;
            RelaxFingers(renderer.bones);

            // Remy's original skinned forearm, isolated from the hidden rescuer's Body mesh.
            var mesh = Resources.Load<Mesh>("CPRHands/RemyForearm");
            if (mesh)
            {
                var sleeve = new GameObject("DemonstrationForearm", typeof(MeshFilter), typeof(MeshRenderer));
                demonstrationForearm = sleeve.transform;
                demonstrationForearm.SetParent(demonstrationHand.transform, false);
                sleeveMaterial = new Material(handMaterial) { color = new Color(0.13f, 0.18f, 0.22f) };
                sleeveMaterial.SetFloat("_Smoothness", 0.15f);
                sleeve.GetComponent<MeshFilter>().sharedMesh = mesh;
                sleeve.GetComponent<MeshRenderer>().sharedMaterial = sleeveMaterial;
            }
        }
    }

    void RelaxFingers(Transform[] bones)
    {
        // Open the sample's curled fingertips for a flat, relaxed pat.
        foreach (var joint in bones)
        {
            if (!joint || !joint.parent || joint.childCount == 0) continue;
            if (!joint.name.EndsWith("Intermediate", StringComparison.Ordinal) &&
                !joint.name.EndsWith("Distal", StringComparison.Ordinal)) continue;
            if (joint.name.Contains("Thumb", StringComparison.Ordinal)) continue;
            Vector3 from = joint.GetChild(0).position - joint.position;
            Vector3 to = joint.position - joint.parent.position;
            Quaternion relaxed = joint.localRotation;
            joint.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(from, to), 0.85f) * joint.rotation;
            fingers.Add((joint, relaxed, joint.localRotation));
        }
    }

    Canvas NewCanvas(string name, Vector2 size, int order)
    {
        var canvas = new GameObject(name, typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = order;
        ((RectTransform)canvas.transform).sizeDelta = size;
        return canvas;
    }

    static void Stretch(Graphic g, Transform parent)
    {
        var r = g.rectTransform;
        r.SetParent(parent, false);
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
    }

    void BuildUI()
    {
        prompt = NewCanvas("ResponsePrompt", new Vector2(520f, 150f), 100);
        prompt.transform.localScale = Vector3.one * 0.0016f;
        var back = new GameObject("Back", typeof(Image)).GetComponent<Image>();
        back.color = new Color(0.05f, 0.05f, 0.1f, 0.97f);
        Stretch(back, prompt.transform);
        label = new GameObject("Text", typeof(Text)).GetComponent<Text>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 30;
        label.alignment = TextAnchor.MiddleCenter;
        Stretch(label, prompt.transform);
        prompt.gameObject.SetActive(false);

        var screen = NewCanvas("KneelFade", new Vector2(100f, 100f), 1000);
        screen.transform.SetParent(Cam, false);
        screen.transform.localPosition = new Vector3(0f, 0f, 0.1f);
        screen.transform.localScale = Vector3.one * 0.01f;
        fade = screen.gameObject.AddComponent<CanvasGroup>();
        fade.alpha = 0f;
        var black = new GameObject("Black", typeof(Image)).GetComponent<Image>();
        black.color = Color.black;
        Stretch(black, screen.transform);
    }

    void OnDestroy()
    {
        // Correlate a return to the spawn pose with scene teardown in the Console.
        Debug.Log("[VRResponse] Response component destroyed in state " + Current, this);
        if (demonstrationHand) Destroy(demonstrationHand);
        if (handMaterial) Destroy(handMaterial);
        if (sleeveMaterial) Destroy(sleeveMaterial);
        UnlockLocomotion();
        confirm?.Dispose();
        if (prompt) Destroy(prompt.gameObject);
        if (fade) Destroy(fade.gameObject);
    }
}
