using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

public class SceneUiController : MonoBehaviour
{
    [System.Serializable]
    public class UiContainer
    {
        [Tooltip("Root UI GameObject under the Canvas (expected to have child objects named ENG and CH).")]
        public GameObject uiRoot;

        [Tooltip("Optional explicit ENG child; auto-finds child named 'ENG' if left empty.")]
        public GameObject engChild;

        [Tooltip("Optional explicit CH child; auto-finds child named 'CH' if left empty.")]
        public GameObject chChild;

        public void ResolveChildren()
        {
            if (uiRoot == null) return;

            if (engChild == null)
            {
                Transform t = uiRoot.transform.Find("ENG");
                if (t != null) engChild = t.gameObject;
            }

            if (chChild == null)
            {
                Transform t = uiRoot.transform.Find("CH");
                if (t != null) chChild = t.gameObject;
            }
        }

        public void ApplyLanguage(RealReceiver.UiLanguage lang)
        {
            ResolveChildren();
            if (engChild != null) engChild.SetActive(lang == RealReceiver.UiLanguage.ENG);
            if (chChild != null) chChild.SetActive(lang == RealReceiver.UiLanguage.CH);
        }
    }

    [Header("Introduction UIs (Optional, Ordered)")]
    [Tooltip("Leave empty if this scene has no introduction UIs. Runs in list order.")]
    public List<UiContainer> introductionUIs = new List<UiContainer>();

    [Header("Gameplay & Post-Mission UIs")]
    [Tooltip("Shown once introductions finish (or immediately if none). Hidden when 5-tap mission completes.")]
    public UiContainer uiA = new UiContainer();

    [Tooltip("Shown after UI A disappears; stays active until the scene changes.")]
    public UiContainer uiB = new UiContainer();

    [Header("Cheat Keys (N = Advance Intro, E = ENG, C = CH, H = Switch Scene)")]
    public bool enableCheatKeys = true;

    [Tooltip("Scene name loaded immediately when pressing H.")]
    public string hotkeySceneName = "Stage2";

    [Header("Optional Events")]
    public UnityEvent onIntroductionsFinished;
    public UnityEvent onUiAShown;
    public UnityEvent onUiBShown;

    [Header("VR Advance Input Guard")]
    [Tooltip("Minimum press value (0-1) required so light finger rests/touches don't trigger.")]
    [Range(0.1f, 1f)]
    public float minPressThreshold = 0.75f;

    [Tooltip("Seconds to ignore left-controller presses after scene load or showing any UI.")]
    public float uiInputGraceSeconds = 0.45f;

    [Tooltip("Seconds to ignore left-controller presses whenever waiting for a button press event.")]
    public float waitForButtonGraceSeconds = 0.45f;

    private int currentIntroIndex = -1;
    private bool inIntroductions = false;
    private bool missionCompleted = false;
    private bool uiBShown = false;
    private bool waitingForButtonPress = false;
    private float nextAllowedButtonTime = 0f;

    private RealReceiver.UiLanguage ActiveLanguage =>
        RealReceiver.Instance != null ? RealReceiver.Instance.currentLanguage : RealReceiver.UiLanguage.CH;

    private void Start()
    {
        ArmButtonGracePeriod(uiInputGraceSeconds);
        ResolveAllUiContainers();

        if (uiA.uiRoot != null) uiA.uiRoot.SetActive(false);
        if (uiB.uiRoot != null) uiB.uiRoot.SetActive(false);

        for (int i = 0; i < introductionUIs.Count; i++)
        {
            if (introductionUIs[i] != null && introductionUIs[i].uiRoot != null)
            {
                introductionUIs[i].uiRoot.SetActive(false);
            }
        }

        ApplyLanguageToAllUis(ActiveLanguage);

        if (HasAnyValidIntroduction())
        {
            SetTapsIgnored(true);
            inIntroductions = true;
            ShowIntroductionAt(0);
        }
        else
        {
            FinishIntroductionsAndShowUiA();
        }
    }

    private void OnEnable()
    {
        if (RealReceiver.Instance != null)
        {
            RealReceiver.Instance.OnMissionCompleted += OnFiveTapMissionCompleted;
            RealReceiver.Instance.OnLanguageChanged += ApplyLanguageToAllUis;
        }
    }

    private void OnDisable()
    {
        if (RealReceiver.Instance != null)
        {
            RealReceiver.Instance.OnMissionCompleted -= OnFiveTapMissionCompleted;
            RealReceiver.Instance.OnLanguageChanged -= ApplyLanguageToAllUis;
        }
    }

    private void Update()
    {
        if (RealReceiver.Instance != null)
        {
            RealReceiver.Instance.OnMissionCompleted -= OnFiveTapMissionCompleted;
            RealReceiver.Instance.OnMissionCompleted += OnFiveTapMissionCompleted;
            RealReceiver.Instance.OnLanguageChanged -= ApplyLanguageToAllUis;
            RealReceiver.Instance.OnLanguageChanged += ApplyLanguageToAllUis;
        }

        HandleLanguageCheatKeys();
        HandleAlwaysActiveSceneHotkey();

        if (inIntroductions)
        {
            UpdateIntroductionAdvanceInput();
        }
        else if (missionCompleted && !uiBShown)
        {
            ShowUiB();
        }

        if (waitingForButtonPress)
        {
            if (IsButtonGraceElapsed() && IsLeftControllerTriggerPressed())
            {
                waitingForButtonPress = false;
            }
        }
    }

    /// <summary>
    /// Call whenever entering a "waiting for button press" state outside of UI transitions.
    /// </summary>
    public void BeginWaitingForButtonPress(float customGraceSeconds = -1f)
    {
        waitingForButtonPress = true;
        float duration = customGraceSeconds >= 0f ? customGraceSeconds : waitForButtonGraceSeconds;
        ArmButtonGracePeriod(duration);
    }

    public void ArmButtonGracePeriod(float durationSeconds)
    {
        float targetTime = Time.time + Mathf.Max(0f, durationSeconds);
        if (targetTime > nextAllowedButtonTime)
        {
            nextAllowedButtonTime = targetTime;
        }
    }

    private bool IsButtonGraceElapsed()
    {
        return Time.time >= nextAllowedButtonTime;
    }

    private void ResolveAllUiContainers()
    {
        for (int i = 0; i < introductionUIs.Count; i++)
        {
            introductionUIs[i]?.ResolveChildren();
        }
        uiA?.ResolveChildren();
        uiB?.ResolveChildren();
    }

    private void ApplyLanguageToAllUis(RealReceiver.UiLanguage lang)
    {
        for (int i = 0; i < introductionUIs.Count; i++)
        {
            introductionUIs[i]?.ApplyLanguage(lang);
        }
        uiA?.ApplyLanguage(lang);
        uiB?.ApplyLanguage(lang);
    }

    private void HandleLanguageCheatKeys()
    {
        if (!enableCheatKeys) return;

        bool ePressed = false;
        bool cPressed = false;

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (Keyboard.current.eKey.wasPressedThisFrame) ePressed = true;
            if (Keyboard.current.cKey.wasPressedThisFrame) cPressed = true;
        }
#endif

#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.E)) ePressed = true;
        if (Input.GetKeyDown(KeyCode.C)) cPressed = true;
#endif

        if (ePressed)
        {
            SetLanguage(RealReceiver.UiLanguage.ENG);
        }
        else if (cPressed)
        {
            SetLanguage(RealReceiver.UiLanguage.CH);
        }
    }

    private void SetLanguage(RealReceiver.UiLanguage lang)
    {
        if (RealReceiver.Instance != null)
        {
            RealReceiver.Instance.SetLanguage(lang);
        }
        else
        {
            ApplyLanguageToAllUis(lang);
        }
    }

    private void HandleAlwaysActiveSceneHotkey()
    {
        if (!enableCheatKeys) return;

        bool hPressed = false;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame)
        {
            hPressed = true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.H))
        {
            hPressed = true;
        }
#endif
        if (hPressed && !string.IsNullOrWhiteSpace(hotkeySceneName))
        {
            Debug.Log($"[Cheat] 'H' pressed -> loading scene '{hotkeySceneName}'.");
            SceneManager.LoadScene(hotkeySceneName);
        }
    }

    private bool IsNKeyPressed()
    {
        if (!enableCheatKeys) return false;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.nKey.wasPressedThisFrame)
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.N))
        {
            return true;
        }
#endif
        return false;
    }

    private void UpdateIntroductionAdvanceInput()
    {
        UiContainer entry = GetCurrentIntroEntry();
        if (entry == null || entry.uiRoot == null || !entry.uiRoot.activeInHierarchy)
        {
            AdvanceIntroduction();
            return;
        }

        if (IsNKeyPressed() || (IsButtonGraceElapsed() && IsLeftControllerTriggerPressed()))
        {
            AdvanceIntroduction();
        }
    }

    private void AdvanceIntroduction()
    {
        UiContainer current = GetCurrentIntroEntry();
        if (current != null && current.uiRoot != null)
        {
            current.uiRoot.SetActive(false);
        }

        int nextIndex = currentIntroIndex + 1;
        while (nextIndex < introductionUIs.Count)
        {
            if (introductionUIs[nextIndex] != null && introductionUIs[nextIndex].uiRoot != null)
            {
                ShowIntroductionAt(nextIndex);
                return;
            }
            nextIndex++;
        }

        FinishIntroductionsAndShowUiA();
    }

    private void ShowIntroductionAt(int index)
    {
        currentIntroIndex = index;
        ArmButtonGracePeriod(uiInputGraceSeconds);

        for (int i = 0; i < introductionUIs.Count; i++)
        {
            if (introductionUIs[i] != null && introductionUIs[i].uiRoot != null)
            {
                bool shouldBeActive = (i == currentIntroIndex);
                introductionUIs[i].uiRoot.SetActive(shouldBeActive);
                if (shouldBeActive)
                {
                    introductionUIs[i].ApplyLanguage(ActiveLanguage);
                }
            }
        }
    }

    private void FinishIntroductionsAndShowUiA()
    {
        inIntroductions = false;
        currentIntroIndex = -1;

        for (int i = 0; i < introductionUIs.Count; i++)
        {
            if (introductionUIs[i] != null && introductionUIs[i].uiRoot != null)
            {
                introductionUIs[i].uiRoot.SetActive(false);
            }
        }

        SetTapsIgnored(false);

        if (uiA.uiRoot != null)
        {
            uiA.ApplyLanguage(ActiveLanguage);
            uiA.uiRoot.SetActive(true);
            ArmButtonGracePeriod(uiInputGraceSeconds);
            onUiAShown?.Invoke();
        }

        onIntroductionsFinished?.Invoke();
    }

    public void OnFiveTapMissionCompleted()
    {
        if (missionCompleted) return;
        missionCompleted = true;

        if (uiA.uiRoot != null)
        {
            uiA.uiRoot.SetActive(false);
        }

        ShowUiB();
    }

    private void ShowUiB()
    {
        if (uiBShown) return;
        uiBShown = true;

        if (uiB.uiRoot != null)
        {
            uiB.ApplyLanguage(ActiveLanguage);
            uiB.uiRoot.SetActive(true);
            ArmButtonGracePeriod(uiInputGraceSeconds);
            onUiBShown?.Invoke();
        }
    }

    private void SetTapsIgnored(bool ignore)
    {
        if (RealReceiver.Instance != null)
        {
            RealReceiver.Instance.ignoreAllTaps = ignore;
        }
    }

    private bool HasAnyValidIntroduction()
    {
        for (int i = 0; i < introductionUIs.Count; i++)
        {
            if (introductionUIs[i] != null && introductionUIs[i].uiRoot != null)
            {
                return true;
            }
        }
        return false;
    }

    private UiContainer GetCurrentIntroEntry()
    {
        if (currentIntroIndex < 0 || currentIntroIndex >= introductionUIs.Count)
        {
            return null;
        }
        return introductionUIs[currentIntroIndex];
    }

    private bool IsLeftControllerTriggerPressed()
    {
#if ENABLE_INPUT_SYSTEM
        foreach (var device in InputSystem.devices)
        {
            if (device is XRController xrController)
            {
                bool isLeftHand = false;
                foreach (var usage in xrController.usages)
                {
                    if (usage == UnityEngine.InputSystem.CommonUsages.LeftHand)
                    {
                        isLeftHand = true;
                        break;
                    }
                }

                if (!isLeftHand) continue;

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