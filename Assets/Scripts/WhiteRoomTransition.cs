using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem.XR;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

public class WhiteRoomTransition : MonoBehaviour
{
    [Header("1. White Room Objects")]
    [Tooltip("Parent GameObject of the white room (disabled after fade).")]
    public GameObject whiteRoomParent;

    [Tooltip("Four wall hinge pivots: [0] Z+, [1] Z-, [2] X+, [3] X-")]
    public Transform[] wallPivots = new Transform[4];

    [Tooltip("Ceiling Transform whose X and Z localScale shrink to zero during Stage 1 (Y stays unchanged).")]
    public Transform ceilingTransform;

    [Tooltip("Floor Renderer (used in Stage 2 fade).")]
    public Renderer floorRenderer;

    [Tooltip("Four Wall Renderers (faded out together with the floor in Stage 2).")]
    public Renderer[] wallRenderers = new Renderer[4];

    [Header("2. Timing & Wall Rotation")]
    [Tooltip("Duration (in seconds) for Stage 1 (ceiling XZ scale + walls hinge) and Stage 2 (floor + walls fade).")]
    public float stepDuration = 1.2f;

    [Tooltip("Angle magnitude (in degrees) each wall hinges along its assigned axis.")]
    public float wallHingeAngle = 85f;

    [Header("3. Ambiance Audio")]
    [Tooltip("Looping ambiance AudioSource that starts as Stage 1 begins.")]
    public AudioSource ambianceSource;

    [Header("4. Next Scene")]
    [Tooltip("Exact name of the next scene in Build Settings.")]
    public string nextSceneName = "Stage2";

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private bool transitionStarted = false;
    [SerializeField] private bool waitingForControllerButton = false;
    private bool sceneLoadTriggered = false;

    [Header("VR Advance Input Guard")]
    [Tooltip("Minimum press value (0-1) required so light finger rests/touches don't trigger.")]
    [Range(0.1f, 1f)]
    public float minPressThreshold = 0.75f;

    [Tooltip("Seconds to wait after transition finishes before accepting VR button presses.")]
    public float inputGraceSeconds = 0.4f;

    private float readyForButtonTime = 0f;

    private struct FadeTarget
    {
        public SpriteRenderer spriteRenderer;
        public Material material;
        public bool usesBaseColor;
        public Color startColor;
        public float startAlpha;
    }

    private void Update()
    {
        if (!waitingForControllerButton || sceneLoadTriggered) return;

        if (AnyLeftOrRightTriggerPressed())
        {
            LoadNextSceneImmediate();
        }
    }

    public void LoadNextSceneImmediate()
    {
        if (sceneLoadTriggered) return;
        sceneLoadTriggered = true;
        waitingForControllerButton = false;
        SceneManager.LoadScene(nextSceneName);
    }

    public void StartWhiteRoomTransition()
    {
        if (transitionStarted) return;
        transitionStarted = true;
        StartCoroutine(RunTransitionSequence());
    }

    private Vector3 GetWallRotationEuler(int index)
    {
        // Element 0: Z+, Element 1: Z-, Element 2: X+, Element 3: X-
        return index switch
        {
            0 => new Vector3(0f, 0f, wallHingeAngle),
            1 => new Vector3(0f, 0f, -wallHingeAngle),
            2 => new Vector3(wallHingeAngle, 0f, 0f),
            3 => new Vector3(-wallHingeAngle, 0f, 0f),
            _ => new Vector3(0f, 0f, wallHingeAngle)
        };
    }

    private IEnumerator RunTransitionSequence()
    {
        if (ambianceSource != null)
        {
            if (!ambianceSource.gameObject.activeSelf)
            {
                ambianceSource.gameObject.SetActive(true);
            }
            ambianceSource.enabled = true;
            ambianceSource.loop = true;
            if (!ambianceSource.isPlaying)
            {
                ambianceSource.Play();
            }
        }

        // STAGE 1: Ceiling X & Z scale down to zero (Y preserved) + 4 walls hinge outward simultaneously
        int wallCount = wallPivots != null ? wallPivots.Length : 0;
        Quaternion[] startRotations = new Quaternion[wallCount];
        Quaternion[] targetRotations = new Quaternion[wallCount];

        for (int i = 0; i < wallCount; i++)
        {
            if (wallPivots[i] != null)
            {
                startRotations[i] = wallPivots[i].localRotation;
                targetRotations[i] = startRotations[i] * Quaternion.Euler(GetWallRotationEuler(i));
            }
        }

        Vector3 ceilingStartScale = ceilingTransform != null ? ceilingTransform.localScale : Vector3.one;
        Vector3 ceilingTargetScale = new Vector3(0f, ceilingStartScale.y, 0f);

        float elapsed = 0f;
        while (elapsed < stepDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / stepDuration);

            if (ceilingTransform != null)
            {
                ceilingTransform.localScale = Vector3.Lerp(ceilingStartScale, ceilingTargetScale, t);
            }

            for (int i = 0; i < wallCount; i++)
            {
                if (wallPivots[i] != null)
                {
                    wallPivots[i].localRotation = Quaternion.Slerp(startRotations[i], targetRotations[i], t);
                }
            }

            yield return null;
        }

        if (ceilingTransform != null)
        {
            ceilingTransform.localScale = ceilingTargetScale;
        }

        for (int i = 0; i < wallCount; i++)
        {
            if (wallPivots[i] != null)
            {
                wallPivots[i].localRotation = targetRotations[i];
            }
        }

        // STAGE 2: Floor + 4 walls fade out together over stepDuration
        List<FadeTarget> fadeTargets = new List<FadeTarget>();
        AddFadeTarget(floorRenderer, fadeTargets);

        if (wallRenderers != null)
        {
            for (int i = 0; i < wallRenderers.Length; i++)
            {
                AddFadeTarget(wallRenderers[i], fadeTargets);
            }
        }

        elapsed = 0f;
        while (elapsed < stepDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / stepDuration);

            for (int i = 0; i < fadeTargets.Count; i++)
            {
                FadeTarget target = fadeTargets[i];
                float nextAlpha = Mathf.Lerp(target.startAlpha, 0f, t);
                ApplyAlpha(target, nextAlpha);
            }

            yield return null;
        }

        for (int i = 0; i < fadeTargets.Count; i++)
        {
            ApplyAlpha(fadeTargets[i], 0f);
        }

        // Disable white room parent once both stages complete
        if (whiteRoomParent != null)
        {
            whiteRoomParent.SetActive(false);
        }

        // Wait for left or right VR controller button press to load the next scene
        waitingForControllerButton = true;
        readyForButtonTime = Time.time + inputGraceSeconds;
    }

    private void AddFadeTarget(Renderer rend, List<FadeTarget> list)
    {
        if (rend == null) return;

        FadeTarget entry = new FadeTarget();
        if (rend is SpriteRenderer sr)
        {
            entry.spriteRenderer = sr;
            entry.startColor = sr.color;
            entry.startAlpha = sr.color.a;
            list.Add(entry);
        }
        else if (rend.material != null)
        {
            entry.material = rend.material;
            if (entry.material.HasProperty(BaseColorId))
            {
                entry.usesBaseColor = true;
                entry.startColor = entry.material.GetColor(BaseColorId);
            }
            else
            {
                entry.usesBaseColor = false;
                entry.startColor = entry.material.color;
            }
            entry.startAlpha = entry.startColor.a;
            list.Add(entry);
        }
    }

    private void ApplyAlpha(FadeTarget target, float alpha)
    {
        Color c = target.startColor;
        c.a = alpha;

        if (target.spriteRenderer != null)
        {
            target.spriteRenderer.color = c;
        }
        else if (target.material != null)
        {
            if (target.usesBaseColor)
            {
                target.material.SetColor(BaseColorId, c);
            }
            else
            {
                target.material.color = c;
            }
        }
    }

    private bool AnyLeftOrRightTriggerPressed()
    {
        if (Time.time < readyForButtonTime) return false;

#if ENABLE_INPUT_SYSTEM
        foreach (var device in InputSystem.devices)
        {
            if (device is XRController xrController)
            {
                bool isLeftOrRightHand = false;
                foreach (var usage in xrController.usages)
                {
                    if (usage == UnityEngine.InputSystem.CommonUsages.LeftHand ||
                        usage == UnityEngine.InputSystem.CommonUsages.RightHand)
                    {
                        isLeftOrRightHand = true;
                        break;
                    }
                }

                if (!isLeftOrRightHand) continue;

                foreach (var control in xrController.allControls)
                {
                    if (control is not ButtonControl button) continue;

                    string controlName = button.name;
                    if (controlName.Contains("Touch", System.StringComparison.OrdinalIgnoreCase) ||
                        controlName.Contains("Proximity", System.StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    bool isTrigger =
                        controlName.Equals("trigger", System.StringComparison.OrdinalIgnoreCase) ||
                        controlName.Equals("triggerPressed", System.StringComparison.OrdinalIgnoreCase) ||
                        controlName.Contains("indexTrigger", System.StringComparison.OrdinalIgnoreCase);

                    if (isTrigger && button.wasPressedThisFrame && button.ReadValue() >= minPressThreshold)
                    {
                        return true;
                    }
                }
            }
        }
#endif
        return false;
    }
}