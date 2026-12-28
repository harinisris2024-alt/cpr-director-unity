using UnityEngine;

public class CPRTest : MonoBehaviour
{
    [Range(0.1f, 8f)] public float speed = 4f;
    public int pauseAtStep = 1;     // 1 response, 3 breathing, 4 hands, 5 push
    public float secondsIn = 2f;    // how far into that step to pause

    CPRDirector director;
    float inStep;
    bool done;

    void Start() { director = GetComponent<CPRDirector>(); }

    void Update()
    {
        bool there = director.Step == pauseAtStep;
        Time.timeScale = there || done ? 1f : speed;   // fast until the step you want
        if (!there || done) return;
        inStep += Time.deltaTime;
        if (inStep >= secondsIn) { done = true; Debug.Break(); }
    }

    void OnDisable() { Time.timeScale = 1f; }
}