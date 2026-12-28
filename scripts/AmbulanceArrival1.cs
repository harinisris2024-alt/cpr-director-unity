using System.Collections;
using UnityEngine;

public class AmbulanceArrival : MonoBehaviour
{
    [Header("1. Ambulance Object")]
    public Transform ambulance;

    [Header("2. Route Points (Empty GameObjects)")]
    public Transform startPoint;
    public Transform stopPoint;

    [Header("3. Timing & Speed")]
    public float delayBeforeArrival = 8f;
    public float driveSpeed = 6f;
    public float stopSmoothness = 2f;

    [Header("4. Optional Extras")]
    public Light redLight;
    public Light blueLight;
    public AudioSource sirenAudio;
    public float flashSpeed = 6f;

    private bool isArriving = false;
    private bool hasArrived = false;

    void Start()
    {
        if (ambulance != null && startPoint != null)
        {
            ambulance.position = startPoint.position;
            ambulance.rotation = startPoint.rotation;
        }

        if (redLight) redLight.enabled = false;
        if (blueLight) blueLight.enabled = false;

        StartCoroutine(WaitAndDrive());
    }

    IEnumerator WaitAndDrive()
    {
        yield return new WaitForSeconds(delayBeforeArrival);
        isArriving = true;

        if (sirenAudio != null && !sirenAudio.isPlaying)
            sirenAudio.Play();
    }

    void Update()
    {
        if (!isArriving || ambulance == null || stopPoint == null) return;

        if (redLight && blueLight)
        {
            bool toggle = Mathf.Sin(Time.time * flashSpeed) > 0f;
            redLight.enabled = toggle;
            blueLight.enabled = !toggle;
        }

        if (!hasArrived)
        {
            float dist = Vector3.Distance(ambulance.position, stopPoint.position);
            float speed = Mathf.Min(driveSpeed, dist * stopSmoothness + 0.5f);

            ambulance.position = Vector3.MoveTowards(ambulance.position, stopPoint.position, speed * Time.deltaTime);
            ambulance.rotation = Quaternion.Slerp(ambulance.rotation, stopPoint.rotation, Time.deltaTime * 3f);

            if (dist < 0.05f)
            {
                hasArrived = true;
                if (sirenAudio != null) sirenAudio.Stop();
            }
        }
    }
}
