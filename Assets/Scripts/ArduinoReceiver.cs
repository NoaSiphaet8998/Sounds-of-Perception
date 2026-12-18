using UnityEngine;
using UnityEngine.Events;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class ArduinoReceiver : MonoBehaviour
{
    [Header("Threshold, Debounce & Audio")]
    public int tapThreshold = 100;
    [Tooltip("Minimum time (in seconds) between accepted threshold taps.")]
    public float debounceSeconds = 0.25f;
    public AudioSource sfxSource;
    public AudioClip thresholdSound;
    public AudioClip pointingSound;

    [Header("Right Controller / Cane Aiming & Laser")]
    [Tooltip("Assign RightControllerAnchor, a cane tip/shaft pivot, or the right controller transform.")]
    public Transform rightControllerOrigin;
    [Tooltip("Assign the specific target GameObject in the scene.")]
    public Transform targetObject;
    public float maxAimDistance = 15f;
    [Tooltip("0 = exact raycast; > 0 uses a SphereCast radius to make aiming with a cane more forgiving.")]
    public float aimSphereRadius = 0.08f;
    [Tooltip("Smooths laser origin/direction to reduce jitter and brief tracking dropouts.")]
    public float aimSmoothingSpeed = 20f;
    [Tooltip("Optional: set if the target uses child colliders.")]
    public bool includeChildColliders = true;

    [Tooltip("Optional LineRenderer on the right controller/cane for a visible laser beam.")]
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

    [Header("Operator Cheat Keys (T = Tap, Space = Skip)")]
    public bool enableCheatKeys = true;
    [Tooltip("Simulated tap value used when pressing T (must exceed tapThreshold).")]
    public int simulatedTapValue = 999;
    [Tooltip("Optional reference to WhiteRoomTransition so Space can skip directly to nextSceneName after mission completion.")]
    public WhiteRoomTransition whiteRoomTransition;

    private bool isCurrentlyPointingAtTarget = false;
    private float nextAllowedTapTime = 0f;
    private int consecutivePointingTaps = 0;
    private int consecutiveNonPointingTaps = 0;
    private bool missionCompleted = false;

    private bool hasSmoothedPose = false;
    private Vector3 smoothedOrigin;
    private Vector3 smoothedDirection;

    private bool isSubscribedToTapEvent = false;

    private void Start()
    {
        if (whiteRoomTransition == null)
        {
            whiteRoomTransition = FindFirstObjectByType<WhiteRoomTransition>();
        }

        if (sfxSource == null)
        {
            sfxSource = GetComponent<AudioSource>();
        }

        if (laserLine != null)
        {
            laserLine.positionCount = 2;
        }
    }

    private void OnEnable()
    {
        TrySubscribeToTapEvent();
    }

    private void OnDisable()
    {
        UnsubscribeFromTapEvent();
    }

    private void Update()
    {
        if (!isSubscribedToTapEvent)
        {
            TrySubscribeToTapEvent();
        }

        UpdateLaserAndAimState();
        HandleCheatKeys();
    }

    private void TrySubscribeToTapEvent()
    {
        if (isSubscribedToTapEvent || RealReceiver.Instance == null) return;

        RealReceiver.Instance.OnValidTapAboveThreshold += HandleIncomingTap;
        isSubscribedToTapEvent = true;
    }

    private void UnsubscribeFromTapEvent()
    {
        if (!isSubscribedToTapEvent) return;

        if (RealReceiver.Instance != null)
        {
            RealReceiver.Instance.OnValidTapAboveThreshold -= HandleIncomingTap;
        }
        isSubscribedToTapEvent = false;
    }

    private void HandleCheatKeys()
    {
        if (!enableCheatKeys) return;

        bool tPressed = false;
        bool spacePressed = false;

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (Keyboard.current.tKey.wasPressedThisFrame) tPressed = true;
            if (Keyboard.current.spaceKey.wasPressedThisFrame) spacePressed = true;
        }
#endif

#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.T)) tPressed = true;
        if (Input.GetKeyDown(KeyCode.Space)) spacePressed = true;
#endif

        if (tPressed)
        {
            if (RealReceiver.Instance != null && RealReceiver.Instance.ignoreAllTaps)
            {
                return;
            }

            int tapVal = simulatedTapValue > tapThreshold ? simulatedTapValue : tapThreshold + 1;
            Debug.Log($"[Cheat] 'T' pressed -> simulating tap ({tapVal}) | PointingAtTarget: {isCurrentlyPointingAtTarget}");
            HandleTapAboveThreshold(tapVal);
        }

        if (spacePressed)
        {
            if (!missionCompleted)
            {
                Debug.Log("[Cheat] 'Space' pressed -> completing 5-tap target mission.");
                consecutivePointingTaps = 0;
                consecutiveNonPointingTaps = 0;
                TriggerFivePointingTapsEvent();
            }
            else
            {
                Debug.Log("[Cheat] 'Space' pressed -> mission already completed, skipping to next scene.");
                if (whiteRoomTransition != null)
                {
                    whiteRoomTransition.LoadNextSceneImmediate();
                }
            }
        }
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

        Vector3 rawOrigin = rightControllerOrigin.position;
        Vector3 rawDirection = rightControllerOrigin.forward.normalized;

        if (!hasSmoothedPose)
        {
            smoothedOrigin = rawOrigin;
            smoothedDirection = rawDirection;
            hasSmoothedPose = true;
        }
        else if (aimSmoothingSpeed > 0f)
        {
            float blend = 1f - Mathf.Exp(-aimSmoothingSpeed * Time.deltaTime);
            smoothedOrigin = Vector3.Lerp(smoothedOrigin, rawOrigin, blend);
            smoothedDirection = Vector3.Slerp(smoothedDirection, rawDirection, blend).normalized;
        }
        else
        {
            smoothedOrigin = rawOrigin;
            smoothedDirection = rawDirection;
        }

        RaycastHit[] hits = aimSphereRadius > 0f
            ? Physics.SphereCastAll(smoothedOrigin, aimSphereRadius, smoothedDirection, maxAimDistance)
            : Physics.RaycastAll(smoothedOrigin, smoothedDirection, maxAimDistance);

        bool hitAnything = false;
        float closestDistance = maxAimDistance;
        Vector3 closestPoint = smoothedOrigin + smoothedDirection * maxAimDistance;
        bool hitTarget = false;

        if (hits != null && hits.Length > 0)
        {
            foreach (RaycastHit hit in hits)
            {
                if (hit.distance < closestDistance)
                {
                    closestDistance = hit.distance;
                    closestPoint = hit.point != Vector3.zero ? hit.point : (smoothedOrigin + smoothedDirection * hit.distance);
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
            laserLine.SetPosition(0, smoothedOrigin);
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

    private void HandleIncomingTap(int value)
    {
        if (value > tapThreshold)
        {
            HandleTapAboveThreshold(value);
        }
    }

    private void HandleTapAboveThreshold(int value)
    {
        if (RealReceiver.Instance != null && RealReceiver.Instance.ignoreAllTaps)
        {
            return;
        }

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
        missionCompleted = true;
        Debug.Log("<color=red>5 consecutive pointing taps reached! Triggering event.</color>");
        TurnTargetRed();
        onFivePointingTaps?.Invoke();

        if (RealReceiver.Instance != null)
        {
            RealReceiver.Instance.NotifyMissionCompleted();
        }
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
}