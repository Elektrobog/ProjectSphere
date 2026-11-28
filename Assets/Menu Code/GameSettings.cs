using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Управление настройками игры: раздельный ввод чувствительности по X/Y (слайдер + поле ввода),
/// лимит FPS с живым счётчиком кадров, разрешение и режим экрана, FOV камеры (50..100)
/// и сброс к значениям по умолчанию с подтверждением. Все настройки сохраняются в PlayerPrefs.
/// </summary>
public class GameSettings : MonoBehaviour
{
    public const string SensXKey = "MouseSensitivityX";
    public const string SensYKey = "MouseSensitivityY";
    public const string FpsKey = "TargetFPS";
    public const string FovKey = "CameraFOV";
    public const string ResolutionKey = "Resolution";      // строка вида "1920x1080"
    public const string ScreenModeKey = "ScreenModeIndex"; // индекс режима экрана

    public const float MinSensitivity = 0.1f;
    public const float MaxSensitivity = 10f;
    public const float DefaultSensitivity = 1.0f; // Базовая чувствительность 1.0
    public const int DefaultFpsIndex = 1; // 0 = 30 FPS, 1 = 60 FPS, 2 = 120 FPS, 3 = 180 FPS, 4 = Unlimited

    public const int MinFov = 50;
    public const int MaxFov = 100;
    public const int DefaultFov = 60;

    // 0 = Fullscreen (без рамок), 1 = Fullscreen (эксклюзивный), 2 = Windowed
    public const int DefaultScreenModeIndex = 0;

    [Header("Горизонтальная чувствительность (X)")]
    public Slider horizontalSensSlider;
    public InputField horizontalSensInput;

    [Header("Вертикальная чувствительность (Y)")]
    public Slider verticalSensSlider;
    public InputField verticalSensInput;

    [Header("Лимит FPS")]
    public Dropdown fpsDropdown;
    public Text currentFpsText;

    [Header("Поле зрения камеры (FOV)")]
    [Tooltip("Слайдер FOV камеры от 50 до 100.")]
    public Slider fovSlider;
    [Tooltip("Подпись с текущим значением FOV (необязательно).")]
    public Text fovValueText;

    [Header("Экран")]
    [Tooltip("Список доступных разрешений экрана (заполняется автоматически).")]
    public Dropdown resolutionDropdown;
    [Tooltip("Режим экрана: Fullscreen / Exclusive Fullscreen / Windowed.")]
    public Dropdown screenModeDropdown;

    [Header("Сброс настроек")]
    [Tooltip("Панель подтверждения сброса. Если не задана - сброс применяется сразу, без подтверждения.")]
    public GameObject resetConfirmPanel;

    private static readonly int[] FpsValues = { 30, 60, 120, 180, -1 };
    private static readonly FullScreenMode[] ScreenModes =
    {
        FullScreenMode.FullScreenWindow,     // 0 - Fullscreen (без рамок)
        FullScreenMode.ExclusiveFullScreen,  // 1 - эксклюзивный полный экран
        FullScreenMode.Windowed              // 2 - окно
    };

    private static Resolution[] uniqueResolutions;

    private float fpsTimer;
    private int fpsFrames;
    private int lastMeasuredFps;
    private bool listenersBound;

    /// <summary>
    /// Применяет сохранённые настройки сразу при старте сцены, даже если панель настроек выключена.
    /// </summary>
    public static void ApplySavedSettings()
    {
        float savedX = Mathf.Clamp(PlayerPrefs.GetFloat(SensXKey, DefaultSensitivity), MinSensitivity, MaxSensitivity);
        float savedY = Mathf.Clamp(PlayerPrefs.GetFloat(SensYKey, DefaultSensitivity), MinSensitivity, MaxSensitivity);
        int savedFpsIndex = Mathf.Clamp(PlayerPrefs.GetInt(FpsKey, DefaultFpsIndex), 0, FpsValues.Length - 1);
        int savedFov = Mathf.Clamp(PlayerPrefs.GetInt(FovKey, DefaultFov), MinFov, MaxFov);
        int savedModeIndex = Mathf.Clamp(PlayerPrefs.GetInt(ScreenModeKey, DefaultScreenModeIndex), 0, ScreenModes.Length - 1);
        string savedResolution = PlayerPrefs.GetString(ResolutionKey, string.Empty);

        ApplySensitivityToCamera(savedX, savedY);
        ApplyFovToCamera(savedFov);
        ApplyFpsValue(savedFpsIndex);
        ApplyDisplaySettings(savedResolution, savedModeIndex);
    }

    private void Awake()
    {
        ApplySavedSettings();
    }

    private void Start()
    {
        BindUI();
    }

    private void OnEnable()
    {
        SyncUIFromPrefs();
        fpsTimer = 0f;
        fpsFrames = 0;
    }

    public void BindUI()
    {
        if (!listenersBound)
        {
            if (horizontalSensSlider != null)
            {
                horizontalSensSlider.minValue = MinSensitivity;
                horizontalSensSlider.maxValue = MaxSensitivity;
                horizontalSensSlider.onValueChanged.AddListener(OnHorizontalSliderChanged);
            }

            if (horizontalSensInput != null)
            {
                horizontalSensInput.contentType = InputField.ContentType.DecimalNumber;
                horizontalSensInput.onEndEdit.AddListener(OnHorizontalInputSubmitted);
            }

            if (verticalSensSlider != null)
            {
                verticalSensSlider.minValue = MinSensitivity;
                verticalSensSlider.maxValue = MaxSensitivity;
                verticalSensSlider.onValueChanged.AddListener(OnVerticalSliderChanged);
            }

            if (verticalSensInput != null)
            {
                verticalSensInput.contentType = InputField.ContentType.DecimalNumber;
                verticalSensInput.onEndEdit.AddListener(OnVerticalInputSubmitted);
            }

            if (fpsDropdown != null)
            {
                fpsDropdown.onValueChanged.AddListener(OnFpsDropdownChanged);
            }

            if (fovSlider != null)
            {
                fovSlider.minValue = MinFov;
                fovSlider.maxValue = MaxFov;
                fovSlider.wholeNumbers = true;
                fovSlider.onValueChanged.AddListener(OnFovSliderChanged);
            }

            if (resolutionDropdown != null)
            {
                resolutionDropdown.onValueChanged.AddListener(OnResolutionDropdownChanged);
            }

            if (screenModeDropdown != null)
            {
                screenModeDropdown.onValueChanged.AddListener(OnScreenModeDropdownChanged);
            }

            listenersBound = true;
        }

        if (fpsDropdown != null && fpsDropdown.options.Count != FpsValues.Length)
        {
            fpsDropdown.options = new List<Dropdown.OptionData>
            {
                new Dropdown.OptionData("30 FPS"),
                new Dropdown.OptionData("60 FPS"),
                new Dropdown.OptionData("120 FPS"),
                new Dropdown.OptionData("180 FPS"),
                new Dropdown.OptionData("Unlimited")
            };
        }

        SyncUIFromPrefs();
    }

    private void SyncUIFromPrefs()
    {
        float savedX = Mathf.Clamp(PlayerPrefs.GetFloat(SensXKey, DefaultSensitivity), MinSensitivity, MaxSensitivity);
        float savedY = Mathf.Clamp(PlayerPrefs.GetFloat(SensYKey, DefaultSensitivity), MinSensitivity, MaxSensitivity);
        int savedFpsIndex = Mathf.Clamp(PlayerPrefs.GetInt(FpsKey, DefaultFpsIndex), 0, FpsValues.Length - 1);
        int savedFov = Mathf.Clamp(PlayerPrefs.GetInt(FovKey, DefaultFov), MinFov, MaxFov);
        int savedModeIndex = Mathf.Clamp(PlayerPrefs.GetInt(ScreenModeKey, DefaultScreenModeIndex), 0, ScreenModes.Length - 1);
        string savedResolution = PlayerPrefs.GetString(ResolutionKey, string.Empty);

        if (horizontalSensSlider != null)
            horizontalSensSlider.SetValueWithoutNotify(savedX);
        if (horizontalSensInput != null)
            horizontalSensInput.SetTextWithoutNotify(FormatSens(savedX));

        if (verticalSensSlider != null)
            verticalSensSlider.SetValueWithoutNotify(savedY);
        if (verticalSensInput != null)
            verticalSensInput.SetTextWithoutNotify(FormatSens(savedY));

        if (fpsDropdown != null)
        {
            fpsDropdown.SetValueWithoutNotify(savedFpsIndex);
            fpsDropdown.RefreshShownValue();
        }

        SyncDisplayUI(savedResolution, savedModeIndex);

        if (fovSlider != null)
            fovSlider.SetValueWithoutNotify(savedFov);
        if (fovValueText != null)
            fovValueText.text = "FOV: " + savedFov;

        ApplySensitivityToCamera(savedX, savedY);
        ApplyFovToCamera(savedFov);
        ApplyFpsValue(savedFpsIndex);
        UpdateFpsLabel();
    }

    private void Update()
    {
        // Считаем реальный FPS по unscaledDeltaTime, чтобы счётчик работал даже на паузе
        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f) return;

        fpsTimer += dt;
        fpsFrames++;

        if (fpsTimer >= 0.35f)
        {
            lastMeasuredFps = Mathf.RoundToInt(fpsFrames / fpsTimer);
            fpsTimer = 0f;
            fpsFrames = 0;
            UpdateFpsLabel();
        }
    }

    // --- Горизонтальная чувствительность (X) ---

    public void OnHorizontalSliderChanged(float value)
    {
        float clamped = Mathf.Round(Mathf.Clamp(value, MinSensitivity, MaxSensitivity) * 100f) / 100f;
        if (horizontalSensInput != null)
            horizontalSensInput.SetTextWithoutNotify(FormatSens(clamped));

        SetHorizontalSensitivity(clamped);
    }

    public void OnHorizontalInputSubmitted(string rawText)
    {
        float current = PlayerPrefs.GetFloat(SensXKey, DefaultSensitivity);
        float parsed = ParseSensitivityInput(rawText, current);

        if (horizontalSensSlider != null)
            horizontalSensSlider.SetValueWithoutNotify(parsed);
        if (horizontalSensInput != null)
            horizontalSensInput.SetTextWithoutNotify(FormatSens(parsed));

        SetHorizontalSensitivity(parsed);
    }

    private void SetHorizontalSensitivity(float value)
    {
        PlayerPrefs.SetFloat(SensXKey, value);
        PlayerPrefs.Save();

        OrbitCamera cam = FindAnyObjectByType<OrbitCamera>(FindObjectsInactive.Include);
        if (cam != null)
            cam.SetSensitivityX(value);
    }

    // --- Вертикальная чувствительность (Y) ---

    public void OnVerticalSliderChanged(float value)
    {
        float clamped = Mathf.Round(Mathf.Clamp(value, MinSensitivity, MaxSensitivity) * 100f) / 100f;
        if (verticalSensInput != null)
            verticalSensInput.SetTextWithoutNotify(FormatSens(clamped));

        SetVerticalSensitivity(clamped);
    }

    public void OnVerticalInputSubmitted(string rawText)
    {
        float current = PlayerPrefs.GetFloat(SensYKey, DefaultSensitivity);
        float parsed = ParseSensitivityInput(rawText, current);

        if (verticalSensSlider != null)
            verticalSensSlider.SetValueWithoutNotify(parsed);
        if (verticalSensInput != null)
            verticalSensInput.SetTextWithoutNotify(FormatSens(parsed));

        SetVerticalSensitivity(parsed);
    }

    private void SetVerticalSensitivity(float value)
    {
        PlayerPrefs.SetFloat(SensYKey, value);
        PlayerPrefs.Save();

        OrbitCamera cam = FindAnyObjectByType<OrbitCamera>(FindObjectsInactive.Include);
        if (cam != null)
            cam.SetSensitivityY(value);
    }

    // --- Лимит FPS ---

    public void OnFpsDropdownChanged(int index)
    {
        int clampedIndex = Mathf.Clamp(index, 0, FpsValues.Length - 1);
        ApplyFpsValue(clampedIndex);
        PlayerPrefs.SetInt(FpsKey, clampedIndex);
        PlayerPrefs.Save();
        UpdateFpsLabel();
    }

    // --- FOV камеры ---

    public void OnFovSliderChanged(float value)
    {
        int fov = Mathf.RoundToInt(Mathf.Clamp(value, MinFov, MaxFov));
        SetFov(fov);
    }

    private void SetFov(int fov)
    {
        fov = Mathf.Clamp(fov, MinFov, MaxFov);

        PlayerPrefs.SetInt(FovKey, fov);
        PlayerPrefs.Save();

        if (fovSlider != null)
            fovSlider.SetValueWithoutNotify(fov);
        if (fovValueText != null)
            fovValueText.text = "FOV: " + fov;

        ApplyFovToCamera(fov);
    }

    // --- Экран: разрешение и режим ---

    public void OnResolutionDropdownChanged(int index)
    {
        Resolution[] resolutions = GetUniqueResolutions();
        if (resolutions == null || resolutions.Length == 0) return;

        int clampedIndex = Mathf.Clamp(index, 0, resolutions.Length - 1);
        Resolution res = resolutions[clampedIndex];

        PlayerPrefs.SetString(ResolutionKey, res.width + "x" + res.height);
        PlayerPrefs.Save();

        int modeIndex = Mathf.Clamp(PlayerPrefs.GetInt(ScreenModeKey, DefaultScreenModeIndex), 0, ScreenModes.Length - 1);
        ApplyDisplaySettings(res.width + "x" + res.height, modeIndex);
    }

    public void OnScreenModeDropdownChanged(int index)
    {
        int clampedIndex = Mathf.Clamp(index, 0, ScreenModes.Length - 1);
        PlayerPrefs.SetInt(ScreenModeKey, clampedIndex);
        PlayerPrefs.Save();

        string savedResolution = PlayerPrefs.GetString(ResolutionKey, string.Empty);
        ApplyDisplaySettings(savedResolution, clampedIndex);
    }

    private void SyncDisplayUI(string savedResolution, int savedModeIndex)
    {
        Resolution[] resolutions = GetUniqueResolutions();

        if (resolutionDropdown != null)
        {
            var options = new List<Dropdown.OptionData>();
            foreach (Resolution r in resolutions)
                options.Add(new Dropdown.OptionData(r.width + " x " + r.height));
            resolutionDropdown.options = options;

            int index = FindResolutionIndex(resolutions, savedResolution);
            resolutionDropdown.SetValueWithoutNotify(index);
            resolutionDropdown.RefreshShownValue();
        }

        if (screenModeDropdown != null)
        {
            if (screenModeDropdown.options.Count != ScreenModes.Length)
            {
                screenModeDropdown.options = new List<Dropdown.OptionData>
                {
                    new Dropdown.OptionData("Fullscreen"),
                    new Dropdown.OptionData("Exclusive Fullscreen"),
                    new Dropdown.OptionData("Windowed")
                };
            }

            screenModeDropdown.SetValueWithoutNotify(savedModeIndex);
            screenModeDropdown.RefreshShownValue();
        }
    }

    private static Resolution[] GetUniqueResolutions()
    {
        // Список разрешений не меняется за время работы, кэшируем
        if (uniqueResolutions != null && uniqueResolutions.Length > 0)
            return uniqueResolutions;

        var seen = new HashSet<long>();
        var list = new List<Resolution>();
        foreach (Resolution r in Screen.resolutions)
        {
            long key = ((long)r.width << 32) | (uint)r.height;
            if (seen.Add(key))
                list.Add(r);
        }

        uniqueResolutions = list.ToArray();
        return uniqueResolutions;
    }

    private static int FindResolutionIndex(Resolution[] resolutions, string savedResolution)
    {
        // Сначала ищем сохранённое разрешение
        if (!string.IsNullOrEmpty(savedResolution))
        {
            for (int i = 0; i < resolutions.Length; i++)
            {
                if (resolutions[i].width + "x" + resolutions[i].height == savedResolution)
                    return i;
            }
        }

        // Иначе выбираем текущее разрешение экрана
        Resolution current = Screen.currentResolution;
        for (int i = 0; i < resolutions.Length; i++)
        {
            if (resolutions[i].width == current.width && resolutions[i].height == current.height)
                return i;
        }

        return 0;
    }

    private static void ApplyDisplaySettings(string savedResolution, int modeIndex)
    {
        if (Application.isEditor)
            return; // В редакторе Unity смену разрешения не применяем

        FullScreenMode mode = ScreenModes[Mathf.Clamp(modeIndex, 0, ScreenModes.Length - 1)];

        int width = 0, height = 0;
        if (!string.IsNullOrEmpty(savedResolution))
        {
            string[] parts = savedResolution.Split('x');
            if (parts.Length == 2 &&
                int.TryParse(parts[0], out width) &&
                int.TryParse(parts[1], out height) &&
                width > 0 && height > 0)
            {
                Screen.SetResolution(width, height, mode);
                return;
            }
        }

        Screen.fullScreenMode = mode;
    }

    private static void ApplyFovToCamera(int fov)
    {
        OrbitCamera cam = FindAnyObjectByType<OrbitCamera>(FindObjectsInactive.Include);
        if (cam != null)
            cam.SetFieldOfView(fov);
    }

    // --- Сброс настроек ---

    /// <summary>
    /// Вызывается кнопкой "Сбросить настройки". Показывает панель подтверждения,
    /// если она назначена, иначе сбрасывает сразу.
    /// </summary>
    public void OnResetClicked()
    {
        if (resetConfirmPanel != null)
            resetConfirmPanel.SetActive(true);
        else
            ResetToDefaults();
    }

    /// <summary>
    /// Кнопка "Да" на панели подтверждения.
    /// </summary>
    public void ConfirmReset()
    {
        if (resetConfirmPanel != null)
            resetConfirmPanel.SetActive(false);

        ResetToDefaults();
    }

    /// <summary>
    /// Кнопка "Нет" на панели подтверждения.
    /// </summary>
    public void CancelReset()
    {
        if (resetConfirmPanel != null)
            resetConfirmPanel.SetActive(false);
    }

    public void ResetToDefaults()
    {
        PlayerPrefs.SetFloat(SensXKey, DefaultSensitivity);
        PlayerPrefs.SetFloat(SensYKey, DefaultSensitivity);
        PlayerPrefs.SetInt(FpsKey, DefaultFpsIndex);
        PlayerPrefs.SetInt(FovKey, DefaultFov);
        PlayerPrefs.SetInt(ScreenModeKey, DefaultScreenModeIndex);
        PlayerPrefs.DeleteKey(ResolutionKey); // разрешение по умолчанию - текущее экрана
        PlayerPrefs.Save();

        SyncUIFromPrefs();
    }

    private static void ApplySensitivityToCamera(float sensX, float sensY)
    {
        OrbitCamera cam = FindAnyObjectByType<OrbitCamera>(FindObjectsInactive.Include);
        if (cam != null)
        {
            cam.SetSensitivityX(sensX);
            cam.SetSensitivityY(sensY);
        }
    }

    private static void ApplyFpsValue(int index)
    {
        if (index < 0 || index >= FpsValues.Length) return;

        int targetFps = FpsValues[index];
        QualitySettings.vSyncCount = 0; // Отключаем VSync, иначе Unity игнорирует targetFrameRate
        Application.targetFrameRate = targetFps;
    }

    private void UpdateFpsLabel()
    {
        if (currentFpsText == null) return;

        int target = Application.targetFrameRate;
        string targetStr = target <= 0 ? "Unlimited" : target + " FPS";
        string measuredStr = lastMeasuredFps > 0 ? lastMeasuredFps + " FPS" : "...";
        currentFpsText.text = $"Current: {measuredStr}  |  Target: {targetStr}";
    }

    private static float ParseSensitivityInput(string raw, float fallback)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return fallback;

        string normalized = raw.Trim().Replace(',', '.');
        if (float.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out float val))
        {
            return Mathf.Round(Mathf.Clamp(val, MinSensitivity, MaxSensitivity) * 100f) / 100f;
        }

        return fallback;
    }

    private static string FormatSens(float value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}