using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Events;
#endif

/// <summary>
/// Меню паузы и настроек с автогенерацией UI, прокруткой настроек (ScrollRect),
/// защитой от дубликатов и неверных ссылок в инспекторе, единым управлением курсором через CursorManager.
/// </summary>
public class PauseMenuManager : MonoBehaviour
{
    [Serializable]
    public class MenuButtonConfig
    {
        public string objectName;
        public string label;
        public bool enabled = true;
        [HideInInspector] public UnityAction runtimeAction;
    }

    [Header("UI Панели")]
    [Tooltip("Главная панель меню паузы.")]
    public GameObject pausePanel;

    [Tooltip("Панель настроек (генерируется или привязывается автоматически).")]
    public GameObject settingsPanel;

    [Tooltip("Необязательно: скрипт подтверждения выхода.")]
    public ExitGame exitGame;

    [Header("Рестарт и сцены")]
    [Tooltip("Ссылка на RespawnManager (если пусто — найдётся автоматически).")]
    public RespawnManager respawnManager;

    public string mainMenuSceneName = "MainMenu";
    public string levelSceneName = "Level 1";

    [Header("Заголовок паузы")]
    public string titleText = "PAUSED";
    [Tooltip("Необязательный подзаголовок под надписью PAUSED.")]
    public string subtitleText = "GAME PAUSED";
    [Range(20, 72)] public int titleFontSize = 38;
    [Range(10, 32)] public int subtitleFontSize = 13;
    public Color titleColor = new Color(0.92f, 0.97f, 1f, 1f);
    public Color subtitleColor = new Color(0.12f, 0.75f, 1f, 0.85f);

    [Header("Задник и карточка меню (Sci-Fi стиль)")]
    public bool livePreviewInEditor = true;
    public Color backdropColor = new Color(0.02f, 0.04f, 0.07f, 0.78f);
    public Color windowColor = new Color(0.08f, 0.12f, 0.17f, 0.96f);
    public Color accentColor = new Color(0.12f, 0.75f, 1f, 0.9f);

    [Min(260f)] public float windowWidth = 440f;
    [Min(12f)] public float windowPadding = 32f;
    [Min(0f)] public float borderThickness = 2f;
    public bool showTopAccentBar = true;
    public bool showDivider = true;
    public float verticalOffset = 0f;

    [Header("Стиль и размеры кнопок")]
    public bool applyButtonStyle = true;
    [Min(160f)] public float buttonWidth = 340f;
    [Min(32f)] public float buttonHeight = 50f;
    [Min(4f)] public float buttonSpacing = 12f;
    [Range(12, 36)] public int buttonFontSize = 21;

    public Color buttonNormalColor = new Color(0.13f, 0.19f, 0.26f, 0.95f);
    public Color buttonHighlightColor = new Color(0.16f, 0.34f, 0.48f, 1f);
    public Color buttonPressedColor = new Color(0.09f, 0.55f, 0.76f, 1f);
    public Color buttonTextColor = new Color(0.93f, 0.97f, 1f, 1f);
    public bool addButtonAccentStrip = true;

    [Header("Набор генерируемых кнопок")]
    public MenuButtonConfig resumeButton = new MenuButtonConfig { objectName = "ResumeButton", label = "Resume", enabled = true };
    public MenuButtonConfig restartCheckpointButton = new MenuButtonConfig { objectName = "RestartButton", label = "Restart", enabled = true };
    public MenuButtonConfig restartLevelButton = new MenuButtonConfig { objectName = "RestartLevelButton", label = "Restart Level", enabled = true };
    public MenuButtonConfig settingsButton = new MenuButtonConfig { objectName = "SettingsButton", label = "Settings", enabled = true };
    public MenuButtonConfig mainMenuButton = new MenuButtonConfig { objectName = "MainMenuButton", label = "Main Menu", enabled = true };
    public MenuButtonConfig quitButton = new MenuButtonConfig { objectName = "QuitButton", label = "Quit", enabled = true };

    private const string BackdropObjectName = "PauseBackdrop";
    private const string WindowObjectName = "MenuWindow";
    private const string SettingsPanelObjectName = "SettingsPanel";
    private const string SettingsBackdropObjectName = "SettingsBackdrop";
    private const string ResetConfirmObjectName = "ResetConfirmPanel";

    private bool _paused;

#if UNITY_EDITOR
    private bool _pendingRebuild;
#endif

    private void Awake()
    {
        GameSettings.ApplySavedSettings();

        if (pausePanel == null)
        {
            Transform found = transform.Find("PausePanel");
            if (found != null)
                pausePanel = found.gameObject;
        }

        NormalizeSettingsPanelReference();
        ConfigureRootCanvasAndScaler();

        if (exitGame == null)
            exitGame = FindAnyObjectByType<ExitGame>(FindObjectsInactive.Include);

        ResolveRespawnManager();

        if (pausePanel != null)
        {
            Transform settingsWin = settingsPanel != null ? settingsPanel.transform.Find(WindowObjectName) : null;
            bool needsRebuild = pausePanel.transform.Find(WindowObjectName) == null
                             || settingsPanel == null
                             || settingsWin == null
                             || settingsWin.Find("ScrollView") == null
                             || settingsWin.Find("FooterButtons") == null;

            if (needsRebuild)
                GenerateAllMenuButtons(false);
            else
                RebindExistingButtonsRuntime();
        }

        HideAllSettingsPanels();

        if (pausePanel != null)
            pausePanel.SetActive(false);

        if (CursorManager.Instance != null && CursorManager.Instance.lockCursorOnStart)
            HideGameplayCursor();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        NormalizeSettingsPanelReference();

        if (!livePreviewInEditor || Application.isPlaying || pausePanel == null)
            return;

        if (PrefabUtility.IsPartOfPrefabAsset(gameObject))
            return;

        if (_pendingRebuild)
            return;

        _pendingRebuild = true;
        EditorApplication.delayCall += () =>
        {
            _pendingRebuild = false;
            if (this != null && !Application.isPlaying && pausePanel != null)
            {
                GenerateAllMenuButtons(false);
            }
        };
    }
#endif

    private void Update()
    {
        // Страховка: пока меню паузы или настроек открыто, курсор не может скрыться
        if (_paused && (Cursor.lockState != CursorLockMode.None || !Cursor.visible))
            ShowMenuCursor();

        if (Keyboard.current == null)
            return;

        if (Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (exitGame != null && exitGame.confirmPanel != null && exitGame.confirmPanel.activeSelf)
                return;

            if (settingsPanel != null && settingsPanel.activeSelf)
            {
                if (settingsPanel.TryGetComponent(out GameSettings gs) && gs.IsResetConfirmOpen)
                {
                    gs.CancelReset();
                    return;
                }

                CloseSettings();
                return;
            }

            if (_paused)
                Resume();
            else
                Pause();
        }
    }

    public void Pause()
    {
        if (_paused)
            return;

        _paused = true;
        Time.timeScale = 0f;

        NormalizeSettingsPanelReference();
        HideAllSettingsPanels();

        if (pausePanel != null)
            pausePanel.SetActive(true);

        SetMainPauseWindowActive(true);
        UpdateCheckpointButtonState();
        ShowMenuCursor();
    }

    public void Resume()
    {
        if (!_paused)
            return;

        _paused = false;
        Time.timeScale = 1f;

        if (exitGame != null)
            exitGame.CancelExit();

        if (settingsPanel != null && settingsPanel.TryGetComponent(out GameSettings gs))
            gs.DiscardPendingChanges();

        HideAllSettingsPanels();
        SetMainPauseWindowActive(true);

        if (pausePanel != null)
            pausePanel.SetActive(false);

        HideGameplayCursor();
    }

    /// <summary>Возврат на последнюю пройденную контрольную точку.</summary>
    public void RestartLevel()
    {
        if (!IsCheckpointUnlocked())
            return;

        respawnManager.Respawn();
        Resume();
    }

    /// <summary>Полный перезапуск текущего уровня с самого начала.</summary>
    public void ReloadFullScene()
    {
        _paused = false;
        Time.timeScale = 1f;
        HideGameplayCursor();
        string scene = string.IsNullOrEmpty(levelSceneName) ? SceneManager.GetActiveScene().name : levelSceneName;
        SceneManager.LoadScene(scene);
    }

    public void OpenSettings()
    {
        NormalizeSettingsPanelReference();

        if (settingsPanel == null && pausePanel != null)
        {
            GenerateAllMenuButtons(false);
            NormalizeSettingsPanelReference();
        }

        if (pausePanel != null && !pausePanel.activeSelf)
            pausePanel.SetActive(true);

        SetMainPauseWindowActive(false);

        if (settingsPanel != null)
        {
            settingsPanel.transform.SetAsLastSibling();
            settingsPanel.SetActive(true);
            if (settingsPanel.TryGetComponent(out GameSettings gs))
                gs.BindUI();

            ScrollRect sr = settingsPanel.GetComponentInChildren<ScrollRect>(true);
            if (sr != null)
                sr.verticalNormalizedPosition = 1f;
        }

        ShowMenuCursor();
    }

    public void CloseSettings()
    {
        if (settingsPanel != null && settingsPanel.TryGetComponent(out GameSettings gs))
            gs.DiscardPendingChanges();

        HideAllSettingsPanels();

        if (pausePanel != null && !pausePanel.activeSelf)
            pausePanel.SetActive(true);

        SetMainPauseWindowActive(true);
        UpdateCheckpointButtonState();
        ShowMenuCursor();
    }

    public void LoadMainMenu()
    {
        _paused = false;
        Time.timeScale = 1f;
        ShowMenuCursor();
        SceneManager.LoadScene(mainMenuSceneName);
    }

    public void RequestQuit()
    {
        if (exitGame != null && exitGame.confirmPanel != null)
        {
            exitGame.confirmPanel.SetActive(true);
            ShowMenuCursor();
            return;
        }

        QuitGame();
    }

    public void QuitGame()
    {
        Time.timeScale = 1f;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // =====================================================================
    // СИНХРОНИЗАЦИЯ ПАНЕЛЕЙ ПАУЗЫ И НАСТРОЕК
    // =====================================================================

    private void ConfigureRootCanvasAndScaler()
    {
        if (pausePanel == null)
            return;

        Canvas canvas = pausePanel.GetComponentInParent<Canvas>();
        if (canvas != null)
        {
            canvas.pixelPerfect = false;
        }

        CanvasScaler scaler = pausePanel.GetComponentInParent<CanvasScaler>();
        if (scaler != null)
        {
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
        }
    }

    private void NormalizeSettingsPanelReference()
    {
        if (pausePanel == null)
            return;

        if (settingsPanel != null && (settingsPanel == pausePanel || settingsPanel.transform.parent != pausePanel.transform))
            settingsPanel = null;

        Transform canonical = pausePanel.transform.Find(SettingsPanelObjectName);
        if (canonical != null)
            settingsPanel = canonical.gameObject;
    }

    private void HideAllSettingsPanels()
    {
        if (settingsPanel != null)
            settingsPanel.SetActive(false);

        if (pausePanel == null)
            return;

        for (int i = 0; i < pausePanel.transform.childCount; i++)
        {
            Transform child = pausePanel.transform.GetChild(i);
            if (child.name.StartsWith(SettingsPanelObjectName, StringComparison.OrdinalIgnoreCase)
                || child.GetComponent<GameSettings>() != null)
            {
                child.gameObject.SetActive(false);
            }
        }
    }

    private void ShowMenuCursor()
    {
        if (CursorManager.Instance != null)
        {
            CursorManager.Instance.UnlockCursor();
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void HideGameplayCursor()
    {
        if (CursorManager.Instance != null)
        {
            CursorManager.Instance.LockCursor();
        }
        else
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void SetMainPauseWindowActive(bool active)
    {
        if (pausePanel == null)
            return;

        Transform win = pausePanel.transform.Find(WindowObjectName);
        if (win != null)
        {
            win.gameObject.SetActive(active);
            if (active)
                win.SetAsLastSibling();
        }
    }

    // =====================================================================
    // ПРОВЕРКА ДОСТУПНОСТИ КОНТРОЛЬНОЙ ТОЧКИ
    // =====================================================================

    private void ResolveRespawnManager()
    {
        if (respawnManager == null)
        {
            respawnManager = RespawnManager.Instance != null
                ? RespawnManager.Instance
                : FindAnyObjectByType<RespawnManager>(FindObjectsInactive.Include);
        }
    }

    private bool IsCheckpointUnlocked()
    {
        ResolveRespawnManager();
        return respawnManager != null && respawnManager.HasCheckpoint;
    }

    private void UpdateCheckpointButtonState()
    {
        if (pausePanel == null)
            return;

        Transform win = pausePanel.transform.Find(WindowObjectName);
        if (win == null)
            return;

        Transform btnTr = win.Find(restartCheckpointButton.objectName);
        if (btnTr == null)
            return;

        bool unlocked = IsCheckpointUnlocked();

        if (btnTr.TryGetComponent(out Button btn))
            btn.interactable = unlocked;

        float alpha = unlocked ? 1f : 0.35f;
        Text btnText = btnTr.GetComponentInChildren<Text>(true);
        if (btnText != null)
        {
            Color c = buttonTextColor;
            c.a *= alpha;
            btnText.color = c;
        }

        Transform strip = btnTr.Find("AccentStrip");
        if (strip != null && strip.TryGetComponent(out Image stripImg))
        {
            Color sc = accentColor;
            sc.a *= alpha;
            stripImg.color = sc;
        }
    }

    // =====================================================================
    // ГЕНЕРАЦИЯ И СТИЛИЗАЦИЯ МЕНЮ И НАСТРОЕК
    // =====================================================================

    private List<MenuButtonConfig> GetOrderedConfigs()
    {
        resumeButton.runtimeAction = Resume;
        restartCheckpointButton.runtimeAction = RestartLevel;
        restartLevelButton.runtimeAction = ReloadFullScene;
        settingsButton.runtimeAction = OpenSettings;
        mainMenuButton.runtimeAction = LoadMainMenu;
        quitButton.runtimeAction = RequestQuit;

        var list = new List<MenuButtonConfig>(6);
        if (resumeButton.enabled) list.Add(resumeButton);
        if (restartCheckpointButton.enabled) list.Add(restartCheckpointButton);
        if (restartLevelButton.enabled) list.Add(restartLevelButton);
        if (settingsButton.enabled) list.Add(settingsButton);
        if (mainMenuButton.enabled && !string.IsNullOrEmpty(mainMenuSceneName)) list.Add(mainMenuButton);
        if (quitButton.enabled) list.Add(quitButton);

        return list;
    }

    private void RebindExistingButtonsRuntime()
    {
        Transform win = pausePanel.transform.Find(WindowObjectName);
        if (win != null)
        {
            List<MenuButtonConfig> configs = GetOrderedConfigs();
            for (int i = 0; i < configs.Count; i++)
            {
                Transform btnTr = win.Find(configs[i].objectName);
                if (btnTr != null && btnTr.TryGetComponent(out Button btn))
                {
                    btn.onClick.RemoveAllListeners();
                    if (configs[i].runtimeAction != null)
                        btn.onClick.AddListener(configs[i].runtimeAction);
                }
            }
        }

        if (settingsPanel != null && settingsPanel.TryGetComponent(out GameSettings gs))
        {
            gs.BindUI();
            Transform settingsWin = settingsPanel.transform.Find(WindowObjectName);
            if (settingsWin != null)
            {
                Transform applyBtnTr = settingsWin.Find("FooterButtons/ApplyButton");
                if (applyBtnTr != null && applyBtnTr.TryGetComponent(out Button applyBtn))
                {
                    applyBtn.onClick.RemoveAllListeners();
                    applyBtn.onClick.AddListener(gs.ApplyChanges);
                }

                Transform resetBtnTr = settingsWin.Find("FooterButtons/ResetButton");
                if (resetBtnTr != null && resetBtnTr.TryGetComponent(out Button resetBtn))
                {
                    resetBtn.onClick.RemoveAllListeners();
                    resetBtn.onClick.AddListener(gs.RequestReset);
                }

                Transform backBtnTr = settingsWin.Find("FooterButtons/BackButton");
                if (backBtnTr != null && backBtnTr.TryGetComponent(out Button backBtn))
                {
                    backBtn.onClick.RemoveAllListeners();
                    backBtn.onClick.AddListener(CloseSettings);
                }
            }

            Transform confirmPanelTr = settingsPanel.transform.Find(ResetConfirmObjectName);
            if (confirmPanelTr != null)
            {
                Transform confirmWin = confirmPanelTr.Find("ConfirmWindow");
                if (confirmWin != null)
                {
                    Transform yesTr = confirmWin.Find("ConfirmYesButton");
                    if (yesTr != null && yesTr.TryGetComponent(out Button yesBtn))
                    {
                        yesBtn.onClick.RemoveAllListeners();
                        yesBtn.onClick.AddListener(gs.ConfirmResetToDefaults);
                    }

                    Transform noTr = confirmWin.Find("ConfirmNoButton");
                    if (noTr != null && noTr.TryGetComponent(out Button noBtn))
                    {
                        noBtn.onClick.RemoveAllListeners();
                        noBtn.onClick.AddListener(gs.CancelReset);
                    }
                }
            }
        }
    }

    [ContextMenu("Сгенерировать / обновить стилизованное меню")]
    public void GenerateAllButtonsInEditor()
    {
        GenerateAllMenuButtons(true);
    }

    public void GenerateAllMenuButtons(bool recordUndo)
    {
        if (pausePanel == null)
        {
            Transform found = transform.Find("PausePanel");
            if (found != null) pausePanel = found.gameObject;
        }

        if (pausePanel == null)
        {
            Debug.LogError("[PauseMenuManager] Не назначен Pause Panel — генерация невозможна.", this);
            return;
        }

        ConfigureRootCanvasAndScaler();
        NormalizeSettingsPanelReference();

        List<MenuButtonConfig> configs = GetOrderedConfigs();
        if (configs.Count == 0)
            return;

        Transform confirmRoot = (exitGame != null && exitGame.confirmPanel != null) ? exitGame.confirmPanel.transform : null;

        if (settingsPanel == null)
        {
            GameObject spGo = CreateUINode(SettingsPanelObjectName, pausePanel.transform, recordUndo);
            RectTransform spRt = spGo.GetComponent<RectTransform>();
            spRt.anchorMin = Vector2.zero;
            spRt.anchorMax = Vector2.one;
            spRt.offsetMin = Vector2.zero;
            spRt.offsetMax = Vector2.zero;
            settingsPanel = spGo;
        }

        Transform settingsRoot = settingsPanel.transform;

        GameObject buttonTemplate = FindOrCreateButtonTemplate(confirmRoot, settingsRoot);
        GameObject textTemplate = FindTextTemplate(pausePanel.transform, confirmRoot, settingsRoot);

        CleanupOldMenuObjects(confirmRoot, settingsRoot, recordUndo);

        if (pausePanel.TryGetComponent(out Image rootPanelImg))
        {
            rootPanelImg.color = new Color(0f, 0f, 0f, 0f);
            rootPanelImg.raycastTarget = false;
        }

        GameObject backdropGo = CreateUINode(BackdropObjectName, pausePanel.transform, recordUndo);
        backdropGo.transform.SetSiblingIndex(0);
        RectTransform backdropRt = backdropGo.GetComponent<RectTransform>();
        backdropRt.anchorMin = Vector2.zero;
        backdropRt.anchorMax = Vector2.one;
        backdropRt.offsetMin = Vector2.zero;
        backdropRt.offsetMax = Vector2.zero;

        Image backdropImg = backdropGo.AddComponent<Image>();
        backdropImg.color = backdropColor;
        backdropImg.raycastTarget = true;

        bool hasTitle = !string.IsNullOrWhiteSpace(titleText);
        bool hasSubtitle = !string.IsNullOrWhiteSpace(subtitleText);

        float titleHeight = hasTitle ? (titleFontSize + 10f) : 0f;
        float subtitleHeight = hasSubtitle ? (subtitleFontSize + 8f) : 0f;
        float headerBlockHeight = 0f;

        if (hasTitle) headerBlockHeight += titleHeight;
        if (hasSubtitle) headerBlockHeight += (hasTitle ? 2f : 0f) + subtitleHeight;
        if (hasTitle || hasSubtitle)
            headerBlockHeight += showDivider ? 26f : 18f;

        float buttonsBlockHeight = configs.Count * buttonHeight + Mathf.Max(0, configs.Count - 1) * buttonSpacing;
        float totalWindowHeight = windowPadding * 2f + headerBlockHeight + buttonsBlockHeight;

        GameObject windowGo = CreateUINode(WindowObjectName, pausePanel.transform, recordUndo);
        windowGo.transform.SetSiblingIndex(1);
        RectTransform windowRt = windowGo.GetComponent<RectTransform>();
        windowRt.anchorMin = new Vector2(0.5f, 0.5f);
        windowRt.anchorMax = new Vector2(0.5f, 0.5f);
        windowRt.pivot = new Vector2(0.5f, 0.5f);
        windowRt.sizeDelta = new Vector2(windowWidth, totalWindowHeight);
        windowRt.anchoredPosition = new Vector2(0f, verticalOffset);

        Image windowImg = windowGo.AddComponent<Image>();
        windowImg.color = windowColor;

        if (borderThickness > 0.05f)
        {
            ApplyCrispOutline(windowGo, new Color(accentColor.r, accentColor.g, accentColor.b, accentColor.a * 0.65f), borderThickness);
        }

        if (showTopAccentBar)
        {
            GameObject topBar = CreateUINode("TopAccentBar", windowGo.transform, recordUndo);
            RectTransform barRt = topBar.GetComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0f, 1f);
            barRt.anchorMax = new Vector2(1f, 1f);
            barRt.pivot = new Vector2(0.5f, 1f);
            barRt.sizeDelta = new Vector2(0f, 4f);
            barRt.anchoredPosition = Vector2.zero;

            Image barImg = topBar.AddComponent<Image>();
            barImg.color = accentColor;
            barImg.raycastTarget = false;
        }

        float cursorY = totalWindowHeight * 0.5f - windowPadding;
        float contentWidth = windowWidth - windowPadding * 2f;

        if (hasTitle)
        {
            GameObject titleGo = CreateStyledText("PauseTitle", windowGo.transform, textTemplate, titleText, titleFontSize, titleColor, true, recordUndo);
            RectTransform trt = titleGo.GetComponent<RectTransform>();
            trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 0.5f);
            trt.sizeDelta = new Vector2(contentWidth, titleHeight);
            trt.anchoredPosition = new Vector2(0f, cursorY - titleHeight * 0.5f);
            cursorY -= titleHeight;
        }

        if (hasSubtitle)
        {
            if (hasTitle) cursorY -= 2f;
            GameObject subGo = CreateStyledText("PauseSubtitle", windowGo.transform, textTemplate, subtitleText, subtitleFontSize, subtitleColor, false, recordUndo);
            RectTransform srt = subGo.GetComponent<RectTransform>();
            srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0.5f, 0.5f);
            srt.sizeDelta = new Vector2(contentWidth, subtitleHeight);
            srt.anchoredPosition = new Vector2(0f, cursorY - subtitleHeight * 0.5f);
            cursorY -= subtitleHeight;
        }

        if (hasTitle || hasSubtitle)
        {
            if (showDivider)
            {
                cursorY -= 12f;
                GameObject divider = CreateUINode("HeaderDivider", windowGo.transform, recordUndo);
                RectTransform drt = divider.GetComponent<RectTransform>();
                drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 0.5f);
                drt.sizeDelta = new Vector2(Mathf.Min(contentWidth, buttonWidth), 2f);
                drt.anchoredPosition = new Vector2(0f, cursorY);

                Image dimg = divider.AddComponent<Image>();
                dimg.color = new Color(accentColor.r, accentColor.g, accentColor.b, 0.35f);
                dimg.raycastTarget = false;
                cursorY -= 14f;
            }
            else
            {
                cursorY -= 18f;
            }
        }

        float finalBtnWidth = Mathf.Min(buttonWidth, contentWidth);
        for (int i = 0; i < configs.Count; i++)
        {
            MenuButtonConfig cfg = configs[i];
            GameObject btnObj = Instantiate(buttonTemplate, windowGo.transform);
            btnObj.name = cfg.objectName;
            btnObj.SetActive(true);
            btnObj.transform.localScale = Vector3.one;

#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
                Undo.RegisterCreatedObjectUndo(btnObj, "Создать кнопку " + cfg.label);
#endif

            RectTransform rt = btnObj.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(finalBtnWidth, buttonHeight);
            rt.anchoredPosition = new Vector2(0f, cursorY - buttonHeight * 0.5f);
            cursorY -= (buttonHeight + buttonSpacing);

            if (applyButtonStyle)
                StyleButtonVisuals(btnObj, recordUndo);

            SetButtonLabel(btnObj, cfg.label, applyButtonStyle ? buttonFontSize : -1, applyButtonStyle ? buttonTextColor : (Color?)null);

            Button btn = btnObj.GetComponent<Button>();
            if (btn != null)
                BindButtonAction(btn, cfg.runtimeAction, recordUndo);
        }

        BuildSettingsPanel(settingsPanel, buttonTemplate, textTemplate, recordUndo);

        if (confirmRoot != null && confirmRoot.parent == pausePanel.transform)
            confirmRoot.SetAsLastSibling();

        if (settingsPanel != null)
        {
            settingsPanel.transform.SetAsLastSibling();
            settingsPanel.SetActive(false);
        }

        DestroySafe(buttonTemplate);
        if (textTemplate != null)
            DestroySafe(textTemplate);
    }

    private void BuildSettingsPanel(GameObject panelGo, GameObject buttonTemplate, GameObject textTemplate, bool recordUndo)
    {
        for (int i = panelGo.transform.childCount - 1; i >= 0; i--)
        {
            DestroySafe(panelGo.transform.GetChild(i).gameObject);
        }

        GameObject bgGo = CreateUINode(SettingsBackdropObjectName, panelGo.transform, recordUndo);
        RectTransform bgRt = bgGo.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        Image bgImg = bgGo.AddComponent<Image>();
        bgImg.color = new Color(0f, 0f, 0f, 0f);
        bgImg.raycastTarget = true;

        float settingsWidth = Mathf.Max(windowWidth, 480f);
        float settingsHeight = 600f;

        GameObject winGo = CreateUINode(WindowObjectName, panelGo.transform, recordUndo);
        RectTransform winRt = winGo.GetComponent<RectTransform>();
        winRt.anchorMin = winRt.anchorMax = winRt.pivot = new Vector2(0.5f, 0.5f);
        winRt.sizeDelta = new Vector2(settingsWidth, settingsHeight);
        winRt.anchoredPosition = new Vector2(0f, verticalOffset);

        Image winImg = winGo.AddComponent<Image>();
        winImg.color = windowColor;

        if (borderThickness > 0.05f)
        {
            ApplyCrispOutline(winGo, new Color(accentColor.r, accentColor.g, accentColor.b, accentColor.a * 0.65f), borderThickness);
        }

        if (showTopAccentBar)
        {
            GameObject topBar = CreateUINode("TopAccentBar", winGo.transform, recordUndo);
            RectTransform barRt = topBar.GetComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0f, 1f);
            barRt.anchorMax = new Vector2(1f, 1f);
            barRt.pivot = new Vector2(0.5f, 1f);
            barRt.sizeDelta = new Vector2(0f, 4f);
            barRt.anchoredPosition = Vector2.zero;
            Image barImg = topBar.AddComponent<Image>();
            barImg.color = accentColor;
            barImg.raycastTarget = false;
        }

        GameObject titleGo = CreateStyledText("SettingsTitle", winGo.transform, textTemplate, "SETTINGS", 22, titleColor, true, recordUndo);
        RectTransform trt = titleGo.GetComponent<RectTransform>();
        trt.anchorMin = new Vector2(0f, 1f);
        trt.anchorMax = new Vector2(1f, 1f);
        trt.pivot = new Vector2(0.5f, 1f);
        trt.sizeDelta = new Vector2(0f, 40f);
        trt.anchoredPosition = new Vector2(0f, -14f);

        GameObject footerGo = CreateUINode("FooterButtons", winGo.transform, recordUndo);
        RectTransform fRt = footerGo.GetComponent<RectTransform>();
        fRt.anchorMin = new Vector2(0f, 0f);
        fRt.anchorMax = new Vector2(1f, 0f);
        fRt.pivot = new Vector2(0.5f, 0f);
        fRt.sizeDelta = new Vector2(0f, 60f);
        fRt.anchoredPosition = new Vector2(0f, 10f);

        GameObject svGo = CreateUINode("ScrollView", winGo.transform, recordUndo);
        RectTransform svRt = svGo.GetComponent<RectTransform>();
        svRt.anchorMin = new Vector2(0f, 0f);
        svRt.anchorMax = new Vector2(1f, 1f);
        svRt.offsetMin = new Vector2(20f, 72f);
        svRt.offsetMax = new Vector2(-20f, -56f);

        Image svImg = svGo.AddComponent<Image>();
        svImg.color = new Color(0f, 0f, 0f, 0f);
        svImg.raycastTarget = true;
        ApplyCrispOutline(svGo, new Color(accentColor.r, accentColor.g, accentColor.b, 0.35f), 1.5f);

        ScrollRect scrollRect = svGo.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.inertia = true;
        scrollRect.decelerationRate = 0.135f;
        scrollRect.scrollSensitivity = 35f;

        GameObject vpGo = CreateUINode("Viewport", svGo.transform, recordUndo);
        RectTransform vpRt = vpGo.GetComponent<RectTransform>();
        vpRt.anchorMin = Vector2.zero;
        vpRt.anchorMax = Vector2.one;
        vpRt.sizeDelta = Vector2.zero;
        vpRt.offsetMin = new Vector2(4f, 4f);
        vpRt.offsetMax = new Vector2(-4f, -4f);
        vpGo.AddComponent<RectMask2D>();

        Image vpImg = vpGo.AddComponent<Image>();
        vpImg.color = new Color(0f, 0f, 0f, 0f);
        vpImg.raycastTarget = true;
        scrollRect.viewport = vpRt;

        // Вертикальный Scrollbar в Sci-Fi стиле
        GameObject scrollbarGo = CreateUINode("Vertical Scrollbar", svGo.transform, recordUndo);
        RectTransform sbRt = scrollbarGo.GetComponent<RectTransform>();
        sbRt.anchorMin = new Vector2(1f, 0f);
        sbRt.anchorMax = new Vector2(1f, 1f);
        sbRt.pivot = new Vector2(1f, 0.5f);
        sbRt.sizeDelta = new Vector2(10f, 0f);
        sbRt.anchoredPosition = new Vector2(-2f, 0f);
        Image sbImg = scrollbarGo.AddComponent<Image>();
        sbImg.color = new Color(0.05f, 0.08f, 0.12f, 0.8f);
        Scrollbar scrollbar = scrollbarGo.AddComponent<Scrollbar>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;

        GameObject slidingArea = CreateUINode("Sliding Area", scrollbarGo.transform, recordUndo);
        RectTransform saRt = slidingArea.GetComponent<RectTransform>();
        saRt.anchorMin = Vector2.zero;
        saRt.anchorMax = Vector2.one;
        saRt.sizeDelta = new Vector2(-4f, -4f);
        saRt.offsetMin = new Vector2(2f, 2f);
        saRt.offsetMax = new Vector2(-2f, -2f);

        GameObject handle = CreateUINode("Handle", slidingArea.transform, recordUndo);
        RectTransform handleRt = handle.GetComponent<RectTransform>();
        handleRt.sizeDelta = Vector2.zero;
        Image handleImg = handle.AddComponent<Image>();
        handleImg.color = new Color(accentColor.r, accentColor.g, accentColor.b, 0.7f);
        scrollbar.handleRect = handleRt;
        scrollRect.verticalScrollbar = scrollbar;

        GameObject contentGo = CreateUINode("Content", vpGo.transform, recordUndo);
        RectTransform cRt = contentGo.GetComponent<RectTransform>();
        cRt.anchorMin = new Vector2(0f, 1f);
        cRt.anchorMax = new Vector2(1f, 1f);
        cRt.pivot = new Vector2(0.5f, 1f);
        cRt.sizeDelta = new Vector2(0f, 500f);

        VerticalLayoutGroup vlg = contentGo.AddComponent<VerticalLayoutGroup>();
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        vlg.spacing = 10f;
        vlg.padding = new RectOffset(6, 6, 6, 16);

        ContentSizeFitter csf = contentGo.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scrollRect.content = cRt;

        CreateSliderRow(contentGo.transform, textTemplate, "HorizontalSens", "Horizontal Sensitivity (X)", 0.1f, 10f, 1f, false, out Slider horizSlider, out InputField horizInput, recordUndo);
        CreateSliderRow(contentGo.transform, textTemplate, "VerticalSens", "Vertical Sensitivity (Y)", 0.1f, 10f, 1f, false, out Slider vertSlider, out InputField vertInput, recordUndo);
        CreateSliderRow(contentGo.transform, textTemplate, "Fov", "Field of View (FOV)", 50f, 100f, 60f, true, out Slider fovSlider, out InputField fovInput, recordUndo);
        CreateTwoColumnDropdownRow(contentGo.transform, textTemplate, "ScreenModeDropdown", "Screen Mode", new string[] { "Fullscreen", "Exclusive", "Windowed" }, out Dropdown screenModeDropdown,
                                                                      "ResolutionDropdown", "Resolution", new string[] { "1920 x 1080" }, out Dropdown resolutionDropdown, recordUndo);
        CreateDropdownRow(contentGo.transform, textTemplate, "FpsDropdown", "Frame Rate Limit (FPS)", new string[] { "30 FPS", "60 FPS", "120 FPS", "180 FPS", "Unlimited" }, 1, out Dropdown fpsDropdown, recordUndo);

        GameObject liveFpsGo = CreateStyledText("CurrentFpsText", contentGo.transform, textTemplate, "Current: -- FPS", 12, subtitleColor, false, recordUndo);
        liveFpsGo.AddComponent<LayoutElement>().preferredHeight = 18f;
        if (liveFpsGo.TryGetComponent(out Text liveFpsTxt)) liveFpsTxt.alignment = TextAnchor.MiddleLeft;

        CreateDropdownRow(contentGo.transform, textTemplate, "SpeedrunTimerDropdown", "Speedrun Timer Display", new string[] { "Always", "Only In Game", "Off" }, 0, out Dropdown speedrunDropdown, recordUndo);
        Toggle fpsToggle = CreateToggleRow(contentGo.transform, textTemplate, "FpsCounterToggle", "Show FPS Counter", true, out Toggle createdFpsToggle, recordUndo);
        fpsToggle = createdFpsToggle;
        CreateSliderRow(contentGo.transform, textTemplate, "HudScale", "HUD Scale (75% - 125%)", 0.75f, 1.25f, 1.0f, false, out Slider hudSlider, out InputField hudInput, recordUndo);

        GameSettings settingsComp = panelGo.GetComponent<GameSettings>();
        if (settingsComp == null)
            settingsComp = panelGo.AddComponent<GameSettings>();

        settingsComp.horizontalSensSlider = horizSlider;
        settingsComp.horizontalSensInput = horizInput;
        settingsComp.verticalSensSlider = vertSlider;
        settingsComp.verticalSensInput = vertInput;
        settingsComp.fovSlider = fovSlider;
        settingsComp.fovInput = fovInput;
        settingsComp.screenModeDropdown = screenModeDropdown;
        settingsComp.resolutionDropdown = resolutionDropdown;
        settingsComp.fpsDropdown = fpsDropdown;
        settingsComp.currentFpsText = liveFpsTxt;
        settingsComp.speedrunTimerDropdown = speedrunDropdown;
        settingsComp.fpsCounterToggle = fpsToggle;
        settingsComp.hudScaleSlider = hudSlider;
        settingsComp.hudScaleInput = hudInput;

        float btnGap = 10f;
        float thirdBtnW = (settingsWidth - 40f - btnGap * 2f) / 3f;
        float settingsBtnH = 36f;
        int smallFont = applyButtonStyle ? 14 : -1;

        GameObject applyBtnObj = Instantiate(buttonTemplate, footerGo.transform);
        applyBtnObj.name = "ApplyButton";
        applyBtnObj.SetActive(true);
        applyBtnObj.transform.localScale = Vector3.one;
        RectTransform aRt = applyBtnObj.GetComponent<RectTransform>();
        aRt.anchorMin = aRt.anchorMax = aRt.pivot = new Vector2(0.5f, 0.5f);
        aRt.sizeDelta = new Vector2(thirdBtnW, settingsBtnH);
        aRt.anchoredPosition = new Vector2(-(thirdBtnW + btnGap), 0f);

        if (applyButtonStyle) StyleButtonVisuals(applyBtnObj, recordUndo);
        SetButtonLabel(applyBtnObj, "Apply", smallFont, applyButtonStyle ? buttonTextColor : (Color?)null);

        Button applyBtn = applyBtnObj.GetComponent<Button>();
        if (applyBtn != null)
            BindButtonAction(applyBtn, settingsComp.ApplyChanges, recordUndo);

        settingsComp.applyButton = applyBtn;
        settingsComp.applyButtonLabel = applyBtnObj.GetComponentInChildren<Text>(true);

        GameObject resetBtnObj = Instantiate(buttonTemplate, footerGo.transform);
        resetBtnObj.name = "ResetButton";
        resetBtnObj.SetActive(true);
        resetBtnObj.transform.localScale = Vector3.one;
        RectTransform rRt = resetBtnObj.GetComponent<RectTransform>();
        rRt.anchorMin = rRt.anchorMax = rRt.pivot = new Vector2(0.5f, 0.5f);
        rRt.sizeDelta = new Vector2(thirdBtnW, settingsBtnH);
        rRt.anchoredPosition = new Vector2(0f, 0f);

        if (applyButtonStyle) StyleButtonVisuals(resetBtnObj, recordUndo);
        SetButtonLabel(resetBtnObj, "Reset", smallFont, applyButtonStyle ? buttonTextColor : (Color?)null);

        Button resetBtn = resetBtnObj.GetComponent<Button>();
        if (resetBtn != null)
            BindButtonAction(resetBtn, settingsComp.RequestReset, recordUndo);

        GameObject backBtnObj = Instantiate(buttonTemplate, footerGo.transform);
        backBtnObj.name = "BackButton";
        backBtnObj.SetActive(true);
        backBtnObj.transform.localScale = Vector3.one;
        RectTransform bRt = backBtnObj.GetComponent<RectTransform>();
        bRt.anchorMin = bRt.anchorMax = bRt.pivot = new Vector2(0.5f, 0.5f);
        bRt.sizeDelta = new Vector2(thirdBtnW, settingsBtnH);
        bRt.anchoredPosition = new Vector2(thirdBtnW + btnGap, 0f);

        if (applyButtonStyle) StyleButtonVisuals(backBtnObj, recordUndo);
        SetButtonLabel(backBtnObj, "Back", smallFont, applyButtonStyle ? buttonTextColor : (Color?)null);

        Button backBtn = backBtnObj.GetComponent<Button>();
        if (backBtn != null)
            BindButtonAction(backBtn, CloseSettings, recordUndo);

        GameObject confirmPanelGo = BuildResetConfirmPanel(panelGo.transform, buttonTemplate, textTemplate, settingsComp, recordUndo);
        settingsComp.resetConfirmPanel = confirmPanelGo;
    }

    private void CreateSliderRow(
        Transform parent,
        GameObject textTemplate,
        string prefix,
        string title,
        float min,
        float max,
        float defVal,
        bool integerOnly,
        out Slider slider,
        out InputField inputField,
        bool recordUndo)
    {
        GameObject rowGo = CreateUINode(prefix + "Row", parent, recordUndo);
        rowGo.AddComponent<LayoutElement>().preferredHeight = 48f;
        VerticalLayoutGroup vlg = rowGo.AddComponent<VerticalLayoutGroup>();
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.spacing = 2f;

        GameObject labelGo = CreateStyledText(prefix + "Label", rowGo.transform, textTemplate, title, 13, buttonTextColor, false, recordUndo);
        labelGo.AddComponent<LayoutElement>().preferredHeight = 16f;
        if (labelGo.TryGetComponent(out Text lbl)) lbl.alignment = TextAnchor.MiddleLeft;

        GameObject subGo = CreateUINode(prefix + "Controls", rowGo.transform, recordUndo);
        subGo.AddComponent<LayoutElement>().preferredHeight = 26f;

        float inputWidth = 70f;
        float spacing = 10f;

        GameObject sliderGo = new GameObject(prefix + "Slider", typeof(RectTransform), typeof(Slider));
        sliderGo.transform.SetParent(subGo.transform, false);
        sliderGo.transform.localScale = Vector3.one;
        RectTransform sRt = sliderGo.GetComponent<RectTransform>();
        sRt.anchorMin = new Vector2(0f, 0f);
        sRt.anchorMax = new Vector2(1f, 1f);
        sRt.offsetMin = Vector2.zero;
        sRt.offsetMax = new Vector2(-(inputWidth + spacing), 0f);

        slider = sliderGo.GetComponent<Slider>();
        slider.minValue = min;
        slider.maxValue = max;
        slider.wholeNumbers = integerOnly;

        GameObject bgSlider = CreateUINode("Background", sliderGo.transform, recordUndo);
        RectTransform bgSRt = bgSlider.GetComponent<RectTransform>();
        bgSRt.anchorMin = new Vector2(0f, 0.3f);
        bgSRt.anchorMax = new Vector2(1f, 0.7f);
        bgSRt.offsetMin = bgSRt.offsetMax = Vector2.zero;
        Image bgSImg = bgSlider.AddComponent<Image>();
        bgSImg.color = new Color(0.15f, 0.22f, 0.3f, 1f);

        GameObject fillArea = CreateUINode("Fill Area", sliderGo.transform, recordUndo);
        RectTransform faRt = fillArea.GetComponent<RectTransform>();
        faRt.anchorMin = new Vector2(0f, 0.3f);
        faRt.anchorMax = new Vector2(1f, 0.7f);
        faRt.offsetMin = faRt.offsetMax = Vector2.zero;

        GameObject fill = CreateUINode("Fill", fillArea.transform, recordUndo);
        RectTransform fRt = fill.GetComponent<RectTransform>();
        fRt.anchorMin = fRt.anchorMax = fRt.pivot = new Vector2(0f, 0.5f);
        fRt.sizeDelta = Vector2.zero;
        Image fillImg = fill.AddComponent<Image>();
        fillImg.color = accentColor;
        slider.fillRect = fRt;

        GameObject handleArea = CreateUINode("Handle Slide Area", sliderGo.transform, recordUndo);
        RectTransform haRt = handleArea.GetComponent<RectTransform>();
        haRt.anchorMin = Vector2.zero;
        haRt.anchorMax = Vector2.one;
        haRt.offsetMin = new Vector2(8f, 0f);
        haRt.offsetMax = new Vector2(-8f, 0f);

        GameObject handle = CreateUINode("Handle", handleArea.transform, recordUndo);
        RectTransform hRt = handle.GetComponent<RectTransform>();
        hRt.sizeDelta = new Vector2(16f, 0f);
        Image handleImg = handle.AddComponent<Image>();
        handleImg.color = Color.white;
        slider.handleRect = hRt;

        GameObject inputGo = new GameObject(prefix + "Input", typeof(RectTransform), typeof(Image), typeof(InputField));
        inputGo.transform.SetParent(subGo.transform, false);
        inputGo.transform.localScale = Vector3.one;
        RectTransform iRt = inputGo.GetComponent<RectTransform>();
        iRt.anchorMin = new Vector2(1f, 0f);
        iRt.anchorMax = new Vector2(1f, 1f);
        iRt.pivot = new Vector2(1f, 0.5f);
        iRt.sizeDelta = new Vector2(inputWidth, 0f);
        iRt.anchoredPosition = Vector2.zero;

        Image inputBg = inputGo.GetComponent<Image>();
        inputBg.color = buttonNormalColor;
        ApplyCrispOutline(inputGo, new Color(accentColor.r, accentColor.g, accentColor.b, 0.5f), 1.5f);

        GameObject inputTextGo = CreateStyledText("Text", inputGo.transform, textTemplate, defVal.ToString(CultureInfo.InvariantCulture), 13, accentColor, true, recordUndo);
        RectTransform itRt = inputTextGo.GetComponent<RectTransform>();
        itRt.anchorMin = Vector2.zero;
        itRt.anchorMax = Vector2.one;
        itRt.offsetMin = new Vector2(5f, 3f);
        itRt.offsetMax = new Vector2(-5f, -3f);
        Text inputTxt = inputTextGo.GetComponent<Text>();
        if (inputTxt != null) inputTxt.alignment = TextAnchor.MiddleCenter;

        inputField = inputGo.GetComponent<InputField>();
        inputField.targetGraphic = inputBg;
        inputField.textComponent = inputTxt;
        inputField.text = defVal.ToString(CultureInfo.InvariantCulture);
    }

    private void CreateDropdownRow(
        Transform parent,
        GameObject textTemplate,
        string prefix,
        string title,
        string[] options,
        int defIndex,
        out Dropdown dropdown,
        bool recordUndo)
    {
        GameObject rowGo = CreateUINode(prefix + "Row", parent, recordUndo);
        rowGo.AddComponent<LayoutElement>().preferredHeight = 48f;
        VerticalLayoutGroup vlg = rowGo.AddComponent<VerticalLayoutGroup>();
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.spacing = 2f;

        GameObject labelGo = CreateStyledText(prefix + "Label", rowGo.transform, textTemplate, title, 13, buttonTextColor, false, recordUndo);
        labelGo.AddComponent<LayoutElement>().preferredHeight = 16f;
        if (labelGo.TryGetComponent(out Text lbl)) lbl.alignment = TextAnchor.MiddleLeft;

        dropdown = CreateDropdown(rowGo.transform, textTemplate, prefix, options.Length > 0 ? options[defIndex] : "", recordUndo);
        dropdown.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;

        var optionDataList = new List<Dropdown.OptionData>(options.Length);
        for (int i = 0; i < options.Length; i++)
            optionDataList.Add(new Dropdown.OptionData(options[i]));
        dropdown.options = optionDataList;
        dropdown.value = defIndex;
        dropdown.RefreshShownValue();
    }

    private void CreateTwoColumnDropdownRow(
        Transform parent,
        GameObject textTemplate,
        string name1, string title1, string[] opts1, out Dropdown dd1,
        string name2, string title2, string[] opts2, out Dropdown dd2,
        bool recordUndo)
    {
        GameObject rowGo = CreateUINode("DualDropdownRow", parent, recordUndo);
        rowGo.AddComponent<LayoutElement>().preferredHeight = 48f;

        HorizontalLayoutGroup hlg = rowGo.AddComponent<HorizontalLayoutGroup>();
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true;
        hlg.spacing = 10f;

        GameObject col1 = CreateUINode("Col1", rowGo.transform, recordUndo);
        VerticalLayoutGroup v1 = col1.AddComponent<VerticalLayoutGroup>();
        v1.childControlWidth = true; v1.childControlHeight = true; v1.childForceExpandWidth = true; v1.spacing = 2f;

        GameObject lbl1 = CreateStyledText("Lbl1", col1.transform, textTemplate, title1, 13, buttonTextColor, false, recordUndo);
        lbl1.AddComponent<LayoutElement>().preferredHeight = 16f;
        if (lbl1.TryGetComponent(out Text t1)) t1.alignment = TextAnchor.MiddleLeft;

        dd1 = CreateDropdown(col1.transform, textTemplate, name1, opts1.Length > 0 ? opts1[0] : "", recordUndo);
        dd1.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;
        var list1 = new List<Dropdown.OptionData>(opts1.Length);
        for (int i = 0; i < opts1.Length; i++) list1.Add(new Dropdown.OptionData(opts1[i]));
        dd1.options = list1;

        GameObject col2 = CreateUINode("Col2", rowGo.transform, recordUndo);
        VerticalLayoutGroup v2 = col2.AddComponent<VerticalLayoutGroup>();
        v2.childControlWidth = true; v2.childControlHeight = true; v2.childForceExpandWidth = true; v2.spacing = 2f;

        GameObject lbl2 = CreateStyledText("Lbl2", col2.transform, textTemplate, title2, 13, buttonTextColor, false, recordUndo);
        lbl2.AddComponent<LayoutElement>().preferredHeight = 16f;
        if (lbl2.TryGetComponent(out Text t2)) t2.alignment = TextAnchor.MiddleLeft;

        dd2 = CreateDropdown(col2.transform, textTemplate, name2, opts2.Length > 0 ? opts2[0] : "", recordUndo);
        dd2.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;
        var list2 = new List<Dropdown.OptionData>(opts2.Length);
        for (int i = 0; i < opts2.Length; i++) list2.Add(new Dropdown.OptionData(opts2[i]));
        dd2.options = list2;
    }

    private Toggle CreateToggleRow(
        Transform parent,
        GameObject textTemplate,
        string objName,
        string labelText,
        bool defVal,
        out Toggle toggle,
        bool recordUndo)
    {
        GameObject rowGo = CreateUINode(objName + "Row", parent, recordUndo);
        rowGo.AddComponent<LayoutElement>().preferredHeight = 28f;

        GameObject toggleGo = new GameObject(objName, typeof(RectTransform), typeof(Toggle));
        toggleGo.transform.SetParent(rowGo.transform, false);
        toggleGo.transform.localScale = Vector3.one;
        RectTransform tr = toggleGo.GetComponent<RectTransform>();
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.sizeDelta = Vector2.zero;
        tr.offsetMin = tr.offsetMax = Vector2.zero;

        toggle = toggleGo.GetComponent<Toggle>();

        GameObject bgGo = CreateUINode("Background", toggleGo.transform, recordUndo);
        RectTransform bgTr = bgGo.GetComponent<RectTransform>();
        bgTr.anchorMin = new Vector2(0f, 0.5f);
        bgTr.anchorMax = new Vector2(0f, 0.5f);
        bgTr.pivot = new Vector2(0f, 0.5f);
        bgTr.sizeDelta = new Vector2(20f, 20f);
        bgTr.anchoredPosition = new Vector2(0f, 0f);
        Image bgImg = bgGo.AddComponent<Image>();
        bgImg.color = buttonNormalColor;
        ApplyCrispOutline(bgGo, new Color(accentColor.r, accentColor.g, accentColor.b, 0.5f), 1.5f);

        GameObject checkGo = CreateUINode("Checkmark", bgGo.transform, recordUndo);
        RectTransform cTr = checkGo.GetComponent<RectTransform>();
        cTr.anchorMin = Vector2.zero;
        cTr.anchorMax = Vector2.one;
        cTr.offsetMin = new Vector2(4f, 4f);
        cTr.offsetMax = new Vector2(-4f, -4f);
        Image checkImg = checkGo.AddComponent<Image>();
        checkImg.color = accentColor;
        toggle.graphic = checkImg;
        toggle.targetGraphic = bgImg;
        toggle.isOn = defVal;

        GameObject labelGo = CreateStyledText("Label", toggleGo.transform, textTemplate, labelText, 13, buttonTextColor, false, recordUndo);
        RectTransform lTr = labelGo.GetComponent<RectTransform>();
        lTr.anchorMin = Vector2.zero;
        lTr.anchorMax = Vector2.one;
        lTr.offsetMin = new Vector2(32f, 0f);
        lTr.offsetMax = Vector2.zero;
        if (labelGo.TryGetComponent(out Text t)) t.alignment = TextAnchor.MiddleLeft;

        return toggle;
    }

    private GameObject BuildResetConfirmPanel(
        Transform parent,
        GameObject buttonTemplate,
        GameObject textTemplate,
        GameSettings settingsComp,
        bool recordUndo)
    {
        GameObject overlayGo = CreateUINode(ResetConfirmObjectName, parent, recordUndo);
        RectTransform ovRt = overlayGo.GetComponent<RectTransform>();
        ovRt.anchorMin = Vector2.zero;
        ovRt.anchorMax = Vector2.one;
        ovRt.offsetMin = Vector2.zero;
        ovRt.offsetMax = Vector2.zero;

        Image ovImg = overlayGo.AddComponent<Image>();
        ovImg.color = new Color(0f, 0f, 0f, 0.45f);
        ovImg.raycastTarget = true;

        GameObject boxGo = CreateUINode("ConfirmWindow", overlayGo.transform, recordUndo);
        RectTransform boxRt = boxGo.GetComponent<RectTransform>();
        boxRt.anchorMin = boxRt.anchorMax = boxRt.pivot = new Vector2(0.5f, 0.5f);
        boxRt.sizeDelta = new Vector2(360f, 175f);
        boxRt.anchoredPosition = Vector2.zero;

        Image boxImg = boxGo.AddComponent<Image>();
        boxImg.color = windowColor;

        ApplyCrispOutline(boxGo, accentColor, 2f);

        GameObject msgGo = CreateStyledText("ConfirmMessage", boxGo.transform, textTemplate, "Reset all settings to default?", 18, titleColor, true, recordUndo);
        RectTransform mRt = msgGo.GetComponent<RectTransform>();
        mRt.anchorMin = mRt.anchorMax = mRt.pivot = new Vector2(0.5f, 0.5f);
        mRt.sizeDelta = new Vector2(320f, 52f);
        mRt.anchoredPosition = new Vector2(0f, 34f);

        float btnW = 140f;
        float btnH = 42f;
        float gap = 14f;

        GameObject yesGo = Instantiate(buttonTemplate, boxGo.transform);
        yesGo.name = "ConfirmYesButton";
        yesGo.SetActive(true);
        yesGo.transform.localScale = Vector3.one;
        RectTransform yRt = yesGo.GetComponent<RectTransform>();
        yRt.anchorMin = yRt.anchorMax = yRt.pivot = new Vector2(0.5f, 0.5f);
        yRt.sizeDelta = new Vector2(btnW, btnH);
        yRt.anchoredPosition = new Vector2(-(btnW * 0.5f + gap * 0.5f), -36f);
        if (applyButtonStyle) StyleButtonVisuals(yesGo, recordUndo);
        SetButtonLabel(yesGo, "Yes", 17, buttonTextColor);
        if (yesGo.TryGetComponent(out Button yesBtn))
            BindButtonAction(yesBtn, settingsComp.ConfirmResetToDefaults, recordUndo);

        GameObject noGo = Instantiate(buttonTemplate, boxGo.transform);
        noGo.name = "ConfirmNoButton";
        noGo.SetActive(true);
        noGo.transform.localScale = Vector3.one;
        RectTransform nRt = noGo.GetComponent<RectTransform>();
        nRt.anchorMin = nRt.anchorMax = nRt.pivot = new Vector2(0.5f, 0.5f);
        nRt.sizeDelta = new Vector2(btnW, btnH);
        nRt.anchoredPosition = new Vector2(btnW * 0.5f + gap * 0.5f, -36f);
        if (applyButtonStyle) StyleButtonVisuals(noGo, recordUndo);
        SetButtonLabel(noGo, "No", 17, buttonTextColor);
        if (noGo.TryGetComponent(out Button noBtn))
            BindButtonAction(noBtn, settingsComp.CancelReset, recordUndo);

        overlayGo.SetActive(false);
        return overlayGo;
    }

    private Dropdown CreateDropdown(
        Transform parent,
        GameObject textTemplate,
        string objName,
        string initialLabel,
        bool recordUndo)
    {
        GameObject dropdownGo = new GameObject(objName, typeof(RectTransform), typeof(Image), typeof(Dropdown));
        dropdownGo.transform.SetParent(parent, false);
        dropdownGo.transform.localScale = Vector3.one;
        RectTransform ddRt = dropdownGo.GetComponent<RectTransform>();
        ddRt.anchorMin = ddRt.anchorMax = ddRt.pivot = new Vector2(0.5f, 0.5f);
        ddRt.sizeDelta = new Vector2(0f, 26f);

        Image ddImg = dropdownGo.GetComponent<Image>();
        ddImg.color = buttonNormalColor;
        ApplyCrispOutline(dropdownGo, new Color(accentColor.r, accentColor.g, accentColor.b, 0.45f), 1.5f);

        Dropdown dropdown = dropdownGo.GetComponent<Dropdown>();

        GameObject ddLabelGo = CreateStyledText("Label", dropdownGo.transform, textTemplate, initialLabel, 13, buttonTextColor, false, recordUndo);
        RectTransform ddlRt = ddLabelGo.GetComponent<RectTransform>();
        ddlRt.anchorMin = Vector2.zero;
        ddlRt.anchorMax = Vector2.one;
        ddlRt.offsetMin = new Vector2(8f, 2f);
        ddlRt.offsetMax = new Vector2(-26f, -2f);
        if (ddlRt.TryGetComponent(out Text ddText)) ddText.alignment = TextAnchor.MiddleLeft;
        dropdown.captionText = ddText;

        GameObject arrowGo = CreateStyledText("Arrow", dropdownGo.transform, textTemplate, "▼", 10, accentColor, false, recordUndo);
        RectTransform arrRt = arrowGo.GetComponent<RectTransform>();
        arrRt.anchorMin = new Vector2(1f, 0f);
        arrRt.anchorMax = new Vector2(1f, 1f);
        arrRt.pivot = new Vector2(1f, 0.5f);
        arrRt.sizeDelta = new Vector2(24f, 0f);
        arrRt.anchoredPosition = Vector2.zero;

        GameObject templateGo = CreateUINode("Template", dropdownGo.transform, recordUndo);
        templateGo.AddComponent<Canvas>().overrideSorting = true;
        templateGo.GetComponent<Canvas>().sortingOrder = 100;
        templateGo.AddComponent<GraphicRaycaster>();

        RectTransform tRt = templateGo.GetComponent<RectTransform>();
        tRt.anchorMin = new Vector2(0f, 0f);
        tRt.anchorMax = new Vector2(1f, 0f);
        tRt.pivot = new Vector2(0.5f, 1f);
        tRt.anchoredPosition = new Vector2(0f, 2f);
        tRt.sizeDelta = new Vector2(0f, 130f);
        Image tImg = templateGo.AddComponent<Image>();
        tImg.color = buttonNormalColor;
        ApplyCrispOutline(templateGo, new Color(accentColor.r, accentColor.g, accentColor.b, 0.6f), 1.5f);

        ScrollRect scrollRect = templateGo.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        templateGo.SetActive(false);

        GameObject viewportGo = CreateUINode("Viewport", templateGo.transform, recordUndo);
        RectTransform vpRt = viewportGo.GetComponent<RectTransform>();
        vpRt.anchorMin = Vector2.zero;
        vpRt.anchorMax = Vector2.one;
        vpRt.sizeDelta = Vector2.zero;
        vpRt.offsetMin = new Vector2(4f, 4f);
        vpRt.offsetMax = new Vector2(-4f, -4f);
        viewportGo.AddComponent<Mask>().showMaskGraphic = false;
        viewportGo.AddComponent<Image>();
        scrollRect.viewport = vpRt;

        GameObject contentGo = CreateUINode("Content", viewportGo.transform, recordUndo);
        RectTransform cRt = contentGo.GetComponent<RectTransform>();
        cRt.anchorMin = new Vector2(0f, 1f);
        cRt.anchorMax = new Vector2(1f, 1f);
        cRt.pivot = new Vector2(0.5f, 1f);
        cRt.sizeDelta = new Vector2(0f, 120f);
        VerticalLayoutGroup vlg = contentGo.AddComponent<VerticalLayoutGroup>();
        vlg.childControlHeight = true;
        vlg.childControlWidth = true;
        scrollRect.content = cRt;

        GameObject itemGo = CreateUINode("Item", contentGo.transform, recordUndo);
        RectTransform iRt = itemGo.GetComponent<RectTransform>();
        iRt.sizeDelta = new Vector2(0f, 28f);
        Toggle toggle = itemGo.AddComponent<Toggle>();
        Image itemBg = itemGo.AddComponent<Image>();
        itemBg.color = new Color(0.16f, 0.24f, 0.33f, 1f);
        toggle.targetGraphic = itemBg;
        ColorBlock tcb = toggle.colors;
        tcb.highlightedColor = buttonHighlightColor;
        tcb.pressedColor = buttonPressedColor;
        toggle.colors = tcb;

        GameObject itemLabelGo = CreateStyledText("Item Label", itemGo.transform, textTemplate, initialLabel, 14, buttonTextColor, false, recordUndo);
        RectTransform ilRt = itemLabelGo.GetComponent<RectTransform>();
        ilRt.anchorMin = Vector2.zero;
        ilRt.anchorMax = Vector2.one;
        ilRt.offsetMin = new Vector2(8f, 2f);
        ilRt.offsetMax = new Vector2(-8f, -2f);
        if (ilRt.TryGetComponent(out Text itemText)) itemText.alignment = TextAnchor.MiddleLeft;
        toggle.graphic = itemBg;

        dropdown.template = tRt;
        dropdown.itemText = itemText;

        return dropdown;
    }

    private static void ApplyCrispOutline(GameObject go, Color color, float thickness)
    {
        // Удаляем старый стандартный Outline, если он был
        Outline outline = go.GetComponent<Outline>();
        if (outline != null)
            DestroySafe(outline.gameObject);

        // Удаляем старую внутреннюю рамку, если регенерация вызывается повторно
        Transform oldFrame = go.transform.Find("InnerFrame");
        if (oldFrame != null)
            DestroySafe(oldFrame.gameObject);

        GameObject frameGo = new GameObject("InnerFrame", typeof(RectTransform));
        frameGo.transform.SetParent(go.transform, false);
        frameGo.transform.localScale = Vector3.one;
        RectTransform fRt = frameGo.GetComponent<RectTransform>();
        fRt.anchorMin = Vector2.zero;
        fRt.anchorMax = Vector2.one;
        fRt.offsetMin = Vector2.zero;
        fRt.offsetMax = Vector2.zero;

        // Создаем 4 внутренних тонких элемента (Top, Bottom, Left, Right)
        CreateEdgeImage(frameGo.transform, "Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), Vector2.zero, color);
        CreateEdgeImage(frameGo.transform, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, thickness), color);
        CreateEdgeImage(frameGo.transform, "Left", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(thickness, 0f), color);
        CreateEdgeImage(frameGo.transform, "Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-thickness, 0f), Vector2.zero, color);
    }

    private static void CreateEdgeImage(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
    {
        GameObject edgeGo = new GameObject(name, typeof(RectTransform), typeof(Image));
        edgeGo.transform.SetParent(parent, false);
        edgeGo.transform.localScale = Vector3.one;
        RectTransform rt = edgeGo.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        Image img = edgeGo.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
    }

    private void StyleButtonVisuals(GameObject btnObj, bool recordUndo)
    {
        if (btnObj.TryGetComponent(out Image img))
            img.color = Color.white;

        if (btnObj.TryGetComponent(out Button btn))
        {
            btn.transition = Selectable.Transition.ColorTint;
            ColorBlock cb = btn.colors;
            cb.normalColor = buttonNormalColor;
            cb.highlightedColor = buttonHighlightColor;
            cb.pressedColor = buttonPressedColor;
            cb.selectedColor = buttonHighlightColor;
            cb.disabledColor = new Color(buttonNormalColor.r, buttonNormalColor.g, buttonNormalColor.b, 0.4f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.08f;
            btn.colors = cb;
        }

        ApplyCrispOutline(btnObj, new Color(accentColor.r, accentColor.g, accentColor.b, 0.35f), 1.5f);

        Transform oldStrip = btnObj.transform.Find("AccentStrip");
        if (oldStrip != null)
            DestroySafe(oldStrip.gameObject);

        if (addButtonAccentStrip)
        {
            GameObject strip = CreateUINode("AccentStrip", btnObj.transform, recordUndo);
            RectTransform srt = strip.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0f, 0.15f);
            srt.anchorMax = new Vector2(0f, 0.85f);
            srt.pivot = new Vector2(0f, 0.5f);
            srt.sizeDelta = new Vector2(4f, 0f);
            srt.anchoredPosition = new Vector2(4f, 0f);

            Image simg = strip.AddComponent<Image>();
            simg.color = accentColor;
            simg.raycastTarget = false;
        }

        Text btnText = btnObj.GetComponentInChildren<Text>(true);
        if (btnText != null)
        {
            RectTransform textRt = btnText.rectTransform;
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(32f, 3f);
            textRt.offsetMax = new Vector2(-10f, -3f);
        }
    }

    private GameObject FindOrCreateButtonTemplate(Transform confirmRoot, Transform settingsRoot)
    {
        var allButtons = pausePanel.GetComponentsInChildren<Button>(true);
        for (int i = 0; i < allButtons.Length; i++)
        {
            Button b = allButtons[i];
            if (b == null) continue;
            if (confirmRoot != null && (b.transform == confirmRoot || b.transform.IsChildOf(confirmRoot))) continue;
            if (settingsRoot != null && (b.transform == settingsRoot || b.transform.IsChildOf(settingsRoot))) continue;

            GameObject clone = Instantiate(b.gameObject);
            clone.SetActive(false);
            clone.transform.localScale = Vector3.one;
            return clone;
        }

        var go = new GameObject("FallbackButtonTemplate", typeof(RectTransform), typeof(Image), typeof(Button));
        go.SetActive(false);
        go.transform.localScale = Vector3.one;

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
        textGo.transform.SetParent(go.transform, false);
        textGo.transform.localScale = Vector3.one;
        var trt = textGo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;

        var txt = textGo.GetComponent<Text>();
        txt.alignment = TextAnchor.MiddleCenter;
        txt.font = GetBuiltinFallbackFont();
        txt.color = buttonTextColor;

        return go;
    }

    private GameObject FindTextTemplate(Transform root, Transform confirmRoot, Transform settingsRoot)
    {
        Component[] allComps = root.GetComponentsInChildren<Component>(true);
        for (int i = 0; i < allComps.Length; i++)
        {
            Component c = allComps[i];
            if (c == null) continue;
            if (confirmRoot != null && (c.transform == confirmRoot || c.transform.IsChildOf(confirmRoot))) continue;
            if (settingsRoot != null && (c.transform == settingsRoot || c.transform.IsChildOf(settingsRoot))) continue;

            if (c is Text)
            {
                GameObject clone = Instantiate(c.gameObject);
                clone.SetActive(false);
                clone.transform.localScale = Vector3.one;
                for (int ch = clone.transform.childCount - 1; ch >= 0; ch--)
                    DestroySafe(clone.transform.GetChild(ch).gameObject);
                return clone;
            }
        }
        return null;
    }

    private GameObject CreateStyledText(string objName, Transform parent, GameObject textTemplate, string content, int fontSize, Color color, bool bold, bool recordUndo)
    {
        GameObject go;
        if (textTemplate != null && textTemplate.GetComponent<Text>() != null)
        {
            go = Instantiate(textTemplate, parent);
            go.name = objName;
            go.SetActive(true);
            go.transform.localScale = Vector3.one;
#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
                Undo.RegisterCreatedObjectUndo(go, "Создать текст " + objName);
#endif
        }
        else
        {
            go = CreateUINode(objName, parent, recordUndo);
            Text t = go.AddComponent<Text>();
            t.font = GetBuiltinFallbackFont();
            t.alignment = TextAnchor.MiddleCenter;
        }

        if (go.TryGetComponent(out Text uiText))
        {
            uiText.text = content;
            uiText.fontSize = fontSize;
            uiText.color = color;
            uiText.alignment = TextAnchor.MiddleCenter;
            uiText.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            uiText.raycastTarget = false;
        }

        return go;
    }

    private void CleanupOldMenuObjects(Transform confirmRoot, Transform settingsRoot, bool recordUndo)
    {
        var toDelete = new List<GameObject>();

        Transform oldBackdrop = pausePanel.transform.Find(BackdropObjectName);
        if (oldBackdrop != null) toDelete.Add(oldBackdrop.gameObject);

        Transform oldWindow = pausePanel.transform.Find(WindowObjectName);
        if (oldWindow != null) toDelete.Add(oldWindow.gameObject);

        for (int i = 0; i < pausePanel.transform.childCount; i++)
        {
            Transform child = pausePanel.transform.GetChild(i);
            if (settingsRoot != null && child == settingsRoot)
                continue;

            if (child.name.StartsWith(SettingsPanelObjectName, StringComparison.OrdinalIgnoreCase)
                || child.GetComponent<GameSettings>() != null)
            {
                toDelete.Add(child.gameObject);
            }
        }

        if (pausePanel.transform.parent != null)
        {
            Transform parent = pausePanel.transform.parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform sibling = parent.GetChild(i);
                if (sibling == pausePanel.transform)
                    continue;

                if (sibling.name.StartsWith(SettingsPanelObjectName, StringComparison.OrdinalIgnoreCase)
                    && sibling.GetComponent<GameSettings>() != null)
                {
                    toDelete.Add(sibling.gameObject);
                }
            }
        }

        var buttons = pausePanel.GetComponentsInChildren<Button>(true);
        for (int i = 0; i < buttons.Length; i++)
        {
            Button b = buttons[i];
            if (b == null) continue;
            if (confirmRoot != null && (b.transform == confirmRoot || b.transform.IsChildOf(confirmRoot))) continue;
            if (settingsRoot != null && (b.transform == settingsRoot || b.transform.IsChildOf(settingsRoot))) continue;
            if (!toDelete.Contains(b.gameObject))
                toDelete.Add(b.gameObject);
        }

        for (int i = 0; i < toDelete.Count; i++)
        {
            if (toDelete[i] == null) continue;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                if (recordUndo) Undo.DestroyObjectImmediate(toDelete[i]);
                else DestroyImmediate(toDelete[i]);
                continue;
            }
#endif
            Destroy(toDelete[i]);
        }
    }

    private static GameObject CreateUINode(string name, Transform parent, bool recordUndo)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        go.transform.localScale = Vector3.one;
#if UNITY_EDITOR
        if (recordUndo && !Application.isPlaying)
            Undo.RegisterCreatedObjectUndo(go, "Создать " + name);
#endif
        return go;
    }

    private static void DestroySafe(GameObject go)
    {
        if (go == null) return;
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            DestroyImmediate(go);
            return;
        }
#endif
        Destroy(go);
    }

    private static Font GetBuiltinFallbackFont()
    {
        Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (f == null) f = Resources.GetBuiltinResource<Font>("Arial.ttf");
        return f;
    }

    private void BindButtonAction(Button btn, UnityAction action, bool recordUndo)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            if (recordUndo)
                Undo.RecordObject(btn, "Привязать событие кнопки");

            for (int i = btn.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
                UnityEventTools.RemovePersistentListener(btn.onClick, i);

            if (action != null)
                UnityEventTools.AddPersistentListener(btn.onClick, action);

            EditorUtility.SetDirty(btn);
            return;
        }
#endif
        btn.onClick.RemoveAllListeners();
        if (action != null)
            btn.onClick.AddListener(action);
    }

    private static void SetButtonLabel(GameObject btnObj, string text, int fontSize, Color? textColor)
    {
        Text legacyText = btnObj.GetComponentInChildren<Text>(true);
        if (legacyText != null)
        {
            legacyText.text = text;
            if (fontSize > 0) legacyText.fontSize = fontSize;
            if (textColor.HasValue) legacyText.color = textColor.Value;
            return;
        }

        Component[] comps = btnObj.GetComponentsInChildren<Component>(true);
        for (int i = 0; i < comps.Length; i++)
        {
            if (comps[i] == null) continue;
            Type type = comps[i].GetType();
            if (type.Name == "TextMeshProUGUI" || type.Name == "TMP_Text")
            {
                type.GetProperty("text")?.SetValue(comps[i], text);
                if (fontSize > 0) type.GetProperty("fontSize")?.SetValue(comps[i], (float)fontSize);
                if (textColor.HasValue) type.GetProperty("color")?.SetValue(comps[i], textColor.Value);
                return;
            }
        }
    }
}

#if UNITY_EDITOR
[CustomEditor(typeof(PauseMenuManager))]
public class PauseMenuManagerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space(10f);
        var mgr = (PauseMenuManager)target;

        if (GUILayout.Button("Сгенерировать / обновить стилизованное меню", GUILayout.Height(36)))
        {
            mgr.GenerateAllMenuButtons(true);
            EditorUtility.SetDirty(mgr);
            if (mgr.pausePanel != null)
                EditorUtility.SetDirty(mgr.pausePanel);
        }
    }
}
#endif
