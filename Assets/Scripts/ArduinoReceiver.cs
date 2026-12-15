using System;
using System.IO.Ports;
using UnityEngine;
using UnityEngine.Events;

public class ArduinoReceiver : MonoBehaviour
{
    [Header("Serial Port")]
    [Tooltip("Windows: COM3, COM4, COM5...")]
    public string portName = "COM13";
    public int baudRate = 9600;

    [Header("Threshold, Debounce & Audio")]
    public int tapThreshold = 100;
    [Tooltip("Minimum time (in seconds) between accepted threshold taps.")]
    public float debounceSeconds = 0.25f;
    public AudioSource sfxSource;
    public AudioClip thresholdSound;
    public AudioClip pointingSound;

    [Header("Right Controller Aiming & Laser")]
    [Tooltip("Assign RightControllerAnchor or the right controller transform.")]
    public Transform rightControllerOrigin;
    [Tooltip("Assign the specific target GameObject in the scene.")]
    public Transform targetObject;
    public float maxAimDistance = 15f;
    [Tooltip("Optional: set if the target uses child colliders.")]
    public bool includeChildColliders = true;

    [Tooltip("Optional LineRenderer on the right controller for a visible laser beam.")]
    public LineRenderer laserLine;
    [Tooltip("Optional small sphere/quad transform placed where the laser hits.")]
    public Transform hitReticle;

    [Header("Streak Event (5 Consecutive Pointing Taps)")]
    public int requiredConsecutivePointingTaps = 5;
    [Tooltip("Triggered when the player taps above threshold while pointing at targetObject 5 times in a row.")]
    public UnityEvent onFivePointingTaps;

    [Header("Miss Hint (5 Taps Without Hitting Target)")]
    public int requiredNonPointingTapsForHint = 5;
    [Tooltip("Hint GameObject (e.g. particle system) activated after tapping 5 times without hitting targetObject.")]
    public GameObject hintParticleObject;

    private SerialPort stream;
    private bool isCurrentlyPointingAtTarget = false;
    private float nextAllowedTapTime = 0f;
    private int consecutivePointingTaps = 0;
    private int consecutiveNonPointingTaps = 0;

    private void Start()
    {
        if (sfxSource == null)
        {
            sfxSource = GetComponent<AudioSource>();
        }

        if (laserLine != null)
        {
            laserLine.positionCount = 2;
        }

        stream = new SerialPort(portName, baudRate)
        {
            NewLine = "\n",
            ReadTimeout = 5
        };

        try
        {
            stream.Open();
            Debug.Log($"Serial Port {portName} opened.");
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to open {portName}: {e.Message}");
        }
    }

    private void Update()
    {
        UpdateLaserAndAimState();
        ReadSerialTapData();
    }

    private void UpdateLaserAndAimState()
    {
        if (rightControllerOrigin == null)
        {
            isCurrentlyPointingAtTarget = false;
            if (laserLine != null) laserLine.enabled = false;
            if (hitReticle != null) hitReticle.gameObject.SetActive(false);
            return;
        }

        Vector3 origin = rightControllerOrigin.position;
        Vector3 direction = rightControllerOrigin.forward;

        RaycastHit[] hits = Physics.RaycastAll(origin, direction, maxAimDistance);
        bool hitAnything = false;
        float closestDistance = maxAimDistance;
        Vector3 closestPoint = origin + direction * maxAimDistance;
        bool hitTarget = false;

        if (hits != null && hits.Length > 0)
        {
            foreach (RaycastHit hit in hits)
            {
                if (hit.distance < closestDistance)
                {
                    closestDistance = hit.distance;
                    closestPoint = hit.point;
                    hitAnything = true;
                }

                if (targetObject != null &&
                    (hit.transform == targetObject || (includeChildColliders && hit.transform.IsChildOf(targetObject))))
                {
                    hitTarget = true;
                }
            }
        }

        isCurrentlyPointingAtTarget = hitTarget;

        if (laserLine != null)
        {
            laserLine.enabled = true;
            laserLine.SetPosition(0, origin);
            laserLine.SetPosition(1, closestPoint);
        }

        if (hitReticle != null)
        {
            hitReticle.gameObject.SetActive(hitAnything);
            if (hitAnything)
            {
                hitReticle.position = closestPoint;
            }
        }
    }

    private void ReadSerialTapData()
    {
        if (stream == null || !stream.IsOpen) return;
        if (stream.BytesToRead <= 0) return;

        try
        {
            string line = stream.ReadLine().Trim();

            if (line.StartsWith("TAP:"))
            {
                string numberPart = line.Substring(4).Trim();
                if (int.TryParse(numberPart, out int value))
                {
                    Debug.Log($"TAP: {value}");

                    if (value > tapThreshold)
                    {
                        HandleTapAboveThreshold(value);
                    }
                }
                else
                {
                    Debug.LogWarning($"Received TAP prefix with non-integer value: '{line}'");
                }
            }
        }
        catch (TimeoutException)
        {
            // Normal if a full line hasn't arrived yet
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Serial read error: {e.Message}");
        }
    }

    private void HandleTapAboveThreshold(int value)
    {
        if (Time.time < nextAllowedTapTime)
        {
            return;
        }

        nextAllowedTapTime = Time.time + debounceSeconds;

        if (isCurrentlyPointingAtTarget)
        {
            consecutiveNonPointingTaps = 0;

            if (sfxSource != null && pointingSound != null)
            {
                sfxSource.PlayOneShot(pointingSound);
            }

            consecutivePointingTaps++;
            Debug.Log($"Pointing tap ({value} > {tapThreshold}) | Streak: {consecutivePointingTaps}/{requiredConsecutivePointingTaps}");

            if (consecutivePointingTaps >= requiredConsecutivePointingTaps)
            {
                consecutivePointingTaps = 0;
                TriggerFivePointingTapsEvent();
            }
        }
        else
        {
            // Broke the consecutive pointing-tap streak
            if (consecutivePointingTaps > 0)
            {
                Debug.Log($"Streak reset (was {consecutivePointingTaps}) because tap ({value}) was not pointing at target.");
            }
            consecutivePointingTaps = 0;

            if (sfxSource != null && thresholdSound != null)
            {
                sfxSource.PlayOneShot(thresholdSound);
            }

            consecutiveNonPointingTaps++;
            Debug.Log($"Tap ({value}) > {tapThreshold} away from target -> Threshold Sound | Misses: {consecutiveNonPointingTaps}/{requiredNonPointingTapsForHint}");

            if (consecutiveNonPointingTaps >= requiredNonPointingTapsForHint)
            {
                consecutiveNonPointingTaps = 0;
                ActivateHintParticleObject();
            }
        }
    }

    private void ActivateHintParticleObject()
    {
        if (hintParticleObject != null)
        {
            hintParticleObject.SetActive(true);
            Debug.Log("5 taps without hitting target -> Hint particle object activated.");
        }
    }

    private void TriggerFivePointingTapsEvent()
    {
        Debug.Log("<color=red>5 consecutive pointing taps reached! Triggering event.</color>");
        TurnTargetRed();
        onFivePointingTaps?.Invoke();
    }

    private void TurnTargetRed()
    {
        if (targetObject == null) return;

        Renderer[] renderers = includeChildColliders
            ? targetObject.GetComponentsInChildren<Renderer>()
            : targetObject.GetComponents<Renderer>();

        foreach (Renderer rend in renderers)
        {
            if (rend != null && rend.material != null)
            {
                rend.material.color = Color.red;
            }
        }
    }

    private void ClosePort()
    {
        if (stream != null)
        {
            if (stream.IsOpen)
            {
                stream.Close();
            }
            stream.Dispose();
            stream = null;
        }
    }

    private void OnDisable()
    {
        ClosePort();
    }

    private void OnApplicationQuit()
    {
        ClosePort();
    }
}