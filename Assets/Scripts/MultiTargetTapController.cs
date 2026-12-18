using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class MultiTargetTapController : MonoBehaviour
{
    [System.Serializable]
    public class TargetSoundEntry
    {
        [Tooltip("Target GameObject transform to detect with the cane/laser.")]
        public Transform targetObject;

        [Tooltip("Sound played when tapping while pointing at this target.")]
        public AudioClip hitSound;
    }

    [Header("Threshold, Debounce & Audio")]
    public int tapThreshold = 100;
    [Tooltip("Minimum time (in seconds) between accepted threshold taps.")]
    public float debounceSeconds = 0.25f;
    public AudioSource sfxSource;
    [Tooltip("Shared sound played for any valid tap not hitting a listed target.")]
    public AudioClip thresholdSound;

    [Header("Right Controller / Cane Aiming & Laser")]
    [Tooltip("Assign RightControllerAnchor, a cane tip/shaft pivot, or the right controller transform.")]
    public Transform rightControllerOrigin;
    [Tooltip("List of target objects, each with its own designated sound.")]
    public List<TargetSoundEntry> targets = new List<TargetSoundEntry>();
    public float maxAimDistance = 15f;
    [Tooltip("0 = exact raycast; > 0 uses a SphereCast radius to make aiming with a cane more forgiving.")]
    public float aimSphereRadius = 0.08f;
    [Tooltip("Smooths laser origin/direction to reduce jitter and brief tracking dropouts.")]
    public float aimSmoothingSpeed = 20f;
    [Tooltip("Optional: set if targets use child colliders.")]
    public bool includeChildColliders = true;

    [Tooltip("Optional LineRenderer on the right controller/cane for a visible laser beam.")]
    public LineRenderer laserLine;
    [Tooltip("Optional small sphere/quad transform placed where the laser hits.")]
    public Transform hitReticle;

    [Header("Operator Cheat Keys (T = Tap, Space = Skip Scene)")]
    public bool enableCheatKeys = true;
    [Tooltip("Simulated tap value used when pressing T (must exceed tapThreshold).")]
    public int simulatedTapValue = 999;
    [Tooltip("Optional reference to WhiteRoomTransition so Space can skip directly to nextSceneName.")]
    public WhiteRoomTransition whiteRoomTransition;

    private TargetSoundEntry currentHitTarget = null;
    private float nextAllowedTapTime = 0f;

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
            string hitName = currentHitTarget != null && currentHitTarget.targetObject != null
                ? currentHitTarget.targetObject.name
                : "None";
            Debug.Log($"[Cheat] 'T' pressed -> simulating tap ({tapVal}) | Target: {hitName}");
            HandleTapAboveThreshold(tapVal);
        }

        if (spacePressed)
        {
            Debug.Log("[Cheat] 'Space' pressed -> skipping to next scene.");
            if (whiteRoomTransition != null)
            {
                whiteRoomTransition.LoadNextSceneImmediate();
            }
        }
    }

    private void UpdateLaserAndAimState()
    {
        if (rightControllerOrigin == null)
        {
            currentHitTarget = null;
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

        TargetSoundEntry closestTarget = null;
        float closestTargetDistance = maxAimDistance;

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

                if (hit.distance < closestTargetDistance)
                {
                    TargetSoundEntry matched = FindMatchingTarget(hit.transform);
                    if (matched != null)
                    {
                        closestTarget = matched;
                        closestTargetDistance = hit.distance;
                    }
                }
            }
        }

        currentHitTarget = closestTarget;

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

    private TargetSoundEntry FindMatchingTarget(Transform hitTransform)
    {
        if (hitTransform == null || targets == null) return null;

        for (int i = 0; i < targets.Count; i++)
        {
            TargetSoundEntry entry = targets[i];
            if (entry == null || entry.targetObject == null) continue;

            if (hitTransform == entry.targetObject ||
                (includeChildColliders && hitTransform.IsChildOf(entry.targetObject)))
            {
                return entry;
            }
        }

        return null;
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

        if (currentHitTarget != null)
        {
            if (sfxSource != null && currentHitTarget.hitSound != null)
            {
                sfxSource.PlayOneShot(currentHitTarget.hitSound);
            }

            Debug.Log($"Tap ({value} > {tapThreshold}) hit target '{currentHitTarget.targetObject.name}'.");
        }
        else
        {
            if (sfxSource != null && thresholdSound != null)
            {
                sfxSource.PlayOneShot(thresholdSound);
            }

            Debug.Log($"Tap ({value} > {tapThreshold}) away from targets -> Threshold Sound");
        }
    }
}