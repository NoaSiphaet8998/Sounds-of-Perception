using System;
using System.IO.Ports;
using UnityEngine;

public class RealReceiver : MonoBehaviour
{
    public enum UiLanguage
    {
        CH,
        ENG
    }

    public static RealReceiver Instance { get; private set; }

    [Header("Serial Port")]
    [Tooltip("Windows: COM3, COM4, COM5...")]
    public string portName = "COM13";
    public int baudRate = 9600;

    [Header("Tap Gate & Language State")]
    [Tooltip("When true, all taps (serial and cheat T) are ignored while introduction UIs are active.")]
    public bool ignoreAllTaps = false;

    [Tooltip("Persisted UI language across scenes. Defaults to CH.")]
    public UiLanguage currentLanguage = UiLanguage.CH;

    public event Action<int> OnValidTapAboveThreshold;
    public event Action OnMissionCompleted;
    public event Action<UiLanguage> OnLanguageChanged;

    private SerialPort stream;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        OpenSerialPort();
    }

    private void Update()
    {
        ReadSerialTapData();
    }

    public void SetLanguage(UiLanguage newLanguage)
    {
        if (currentLanguage == newLanguage) return;
        currentLanguage = newLanguage;
        Debug.Log($"Language switched to: {currentLanguage}");
        OnLanguageChanged?.Invoke(currentLanguage);
    }

    public void SubmitTapValue(int value)
    {
        if (ignoreAllTaps) return;
        OnValidTapAboveThreshold?.Invoke(value);
    }

    public void NotifyMissionCompleted()
    {
        OnMissionCompleted?.Invoke();
    }

    private void OpenSerialPort()
    {
        stream = new SerialPort(portName, baudRate)
        {
            NewLine = "\n",
            ReadTimeout = 5
        };

        try
        {
            stream.Open();
            Debug.Log($"Serial Port {portName} opened (persistent).");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Failed to open {portName}: {e.Message}");
        }
    }

    private void ReadSerialTapData()
    {
        if (ignoreAllTaps) return;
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
                    OnValidTapAboveThreshold?.Invoke(value);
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

    private void OnDestroy()
    {
        if (Instance == this)
        {
            ClosePort();
            Instance = null;
        }
    }
}