using UnityEngine;
using TMPro;              // ����� ��������!
using UnityEngine.Events;

public class GameTimer : MonoBehaviour
{
    [Header("UI Reference")]
    public TMP_Text timerText;             // ������ TMP_Text ������ Text

    [Header("Events")]
    public UnityEvent onTimerStart;
    public UnityEvent onTimerStop;

    [Header("Format")]
    public bool showMilliseconds = true;

    private float elapsedTime = 0f;
    private bool isRunning = false;

    void Start()
    {
        ResetTimer(); // ����� ���������� ����
    }

    void Update()
    {
        int mode = PlayerPrefs.GetInt("SpeedrunTimerMode", 0);
        ApplySpeedrunTimerMode(mode);

        if (isRunning)
        {
            elapsedTime += Time.deltaTime;
            UpdateDisplay();
        }
    }

    public void ApplySpeedrunTimerMode(int mode) // 0 = Always, 1 = Only In Game, 2 = Off
    {
        if (timerText == null) return;

        bool shouldShow = false;
        bool isPaused = Time.timeScale <= 0.0001f;

        switch (mode)
        {
            case 0: // Always
                shouldShow = true;
                break;
            case 1: // Only In Game
                shouldShow = !isPaused;
                break;
            case 2: // Off
                shouldShow = false;
                break;
        }

        timerText.gameObject.SetActive(shouldShow);
    }

    void UpdateDisplay()
    {
        if (timerText == null) return;

        int minutes = Mathf.FloorToInt(elapsedTime / 60f);
        int seconds = Mathf.FloorToInt(elapsedTime % 60f);
        int milliseconds = Mathf.FloorToInt((elapsedTime * 100f) % 100f);

        if (showMilliseconds)
            timerText.text = string.Format("{0:00}:{1:00}:{2:00}", minutes, seconds, milliseconds);
        else
            timerText.text = string.Format("{0:00}:{1:00}", minutes, seconds);
    }

    public void StartTimer()
    {
        if (!isRunning)
        {
            isRunning = true;
            onTimerStart.Invoke();
        }
    }

    public void StopTimer()
    {
        if (isRunning)
        {
            isRunning = false;
            onTimerStop.Invoke();
        }
    }

    public void ResetTimer()
    {
        elapsedTime = 0f;
        UpdateDisplay();
    }

    public void RestartTimer()
    {
        ResetTimer();
        StartTimer();
    }

    public void SetTimerVisibility(bool visible)
    {
        if (timerText != null)
            timerText.gameObject.SetActive(visible);
    }

    public float GetElapsedTime() => elapsedTime;
}