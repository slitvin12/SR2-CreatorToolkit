using System;
using System.Globalization;
using UnityEngine;

namespace CreatorToolkit;

// Creator Toolkit v0.10.0 — Smooth Cinematic Camera & Clean HUD-less Screenshots UI
// (sub-tabs 1 & 2 inside «Съёмка → Камера и запись…» plus post-capture toast pill).
internal sealed partial class ToolkitUi
{
    private int _captureTab; // 0 = FOV & recording, 1 = smooth camera & auto-pan, 2 = clean screenshots
    private string _shotFolderDraft = "";
    private int _shotFolderDraftRev = -1;

    private static readonly string[] CaptureTabTitles = { "FOV и запись", "Плавная камера", "Скриншоты" };
    private static readonly string[] ShotScaleTitles = { "1× Натив", "2× (4K)", "4× (8K)" };
    private static readonly string[] ShotPresetTitles = { "Изображения", "Рабочий стол", "Видео", "Папка мода" };
    private static readonly float[] SmoothPresetValues = { 0.30f, 0.65f, 0.88f };
    private static readonly string[] SmoothPresetTitles = { "Лёгкая", "Кино", "Шёлк" };
    private static readonly float[] AutoPanYawPresets = { -25f, -10f, 0f, 10f, 25f };
    private static readonly string[] AutoPanYawLabels = { "← 25", "← 10", "0", "10 →", "25 →" };

    private void ResetV010CaptureUi()
    {
        _captureTab = 0;
        _shotFolderDraftRev = -1;
        _shotFolderDraft = "";
    }

    internal void ShowSmoothCameraForTest()
    {
        ShowTabForTest(5);
        _timePage = _phenomenaPage = _stagePage = _posePage = false;
        _capturePage = true;
        _captureTab = 1;
    }

    internal void ShowScreenshotsForTest()
    {
        ShowTabForTest(5);
        _timePage = _phenomenaPage = _stagePage = _posePage = false;
        _capturePage = true;
        _captureTab = 2;
    }

    private void SmoothCameraSubPage(Rect area)
    {
        var rig = CreatorCameraRigTools.Instance;
        if (rig == null) return;
        bool help = DetailedHelp;
        float w = area.width, col = (w - 24f) / 2f, x = col + 24f, lw = col - 36f;
        const float top = 56f;
        float cardH = help ? 412f : 308f;

        // ── Left card: Smooth Cinematic Look (Inertia) ────────────────────────────────────
        L.Box(new Rect(0, top, col, cardH), GUIContent.none, _card);
        L.Label(new Rect(18, top + 14, lw, 38), "Плавный поворот камеры", _heading);
        if (Button(new Rect(18, top + 58, lw, 44),
            rig.SmoothLook ? "Плавный поворот: ВКЛ" : "Плавный поворот: ВЫКЛ",
            rig.SmoothLook ? _selectedButton : _button))
        {
            bool on = !rig.SmoothLook;
            _app.Queue("smooth camera", () => rig.SetSmoothLook(on));
        }

        int smoothPct = Mathf.RoundToInt(rig.Smoothness * 100f);
        SingleLineLabel(new Rect(18, top + 116, 174, 36), "Инерция · " + smoothPct + "%", true);
        float nextSmooth = Slider(67, new Rect(196, top + 120, lw - 178, 28),
            rig.Smoothness, CreatorV010Policy.MinCameraSmoothness, CreatorV010Policy.MaxCameraSmoothness);
        if (Math.Abs(nextSmooth - rig.Smoothness) > 0.005f) rig.SetSmoothness(nextSmooth);

        float pw = (lw - 16f) / 3f;
        for (int i = 0; i < SmoothPresetValues.Length; i++)
        {
            bool active = Math.Abs(rig.Smoothness - SmoothPresetValues[i]) < 0.02f;
            if (Button(new Rect(18 + i * (pw + 8f), top + 168, pw, 40), SmoothPresetTitles[i], active ? _selectedButton : _button))
                rig.SetSmoothness(SmoothPresetValues[i]);
        }

        float tauMs = CreatorV010Policy.CameraTauSeconds(rig.Smoothness) * 1000f;
        SingleLineLabel(new Rect(18, top + 222, lw, 32), "Отклик затухания · " + tauMs.ToString("0", CultureInfo.InvariantCulture) + " мс", true);
        L.Label(new Rect(18, top + 260, lw, 34), rig.SmoothLook ? "Активно пешком и в полёте" : "Мгновенный стандартный обзор", _small);
        Hint(new Rect(18, top + 300, lw, 98),
            "Сглаживает вращение камеры с кинематографичной инерцией без рывков. Не мешает меню и карте; при выключении сразу возвращает обычный обзор.", _atlasDetail);

        // ── Right card: Constant-Speed Auto-Pan ───────────────────────────────────────────
        L.Box(new Rect(x, top, col, cardH), GUIContent.none, _card);
        L.Label(new Rect(x + 18, top + 14, lw, 38), "Автоповорот для подсъёмов", _heading);
        if (Button(new Rect(x + 18, top + 58, lw, 44),
            rig.AutoPanActive ? "Автоповорот: ВКЛ" : "Автоповорот: ВЫКЛ",
            rig.AutoPanActive ? _selectedButton : _button))
        {
            bool on = !rig.AutoPanActive;
            _app.Queue("auto pan", () => rig.SetAutoPan(on));
        }

        string yawSign = rig.AutoPanYaw > 0f ? "+" : "";
        SingleLineLabel(new Rect(x + 18, top + 114, 214, 36),
            "Горизонталь · " + yawSign + rig.AutoPanYaw.ToString("0.#", CultureInfo.InvariantCulture) + "°/с", true);
        float nextYaw = Slider(68, new Rect(x + 236, top + 118, lw - 218, 28),
            rig.AutoPanYaw, CreatorV010Policy.MinAutoPanYaw, CreatorV010Policy.MaxAutoPanYaw);
        if (Math.Abs(nextYaw - rig.AutoPanYaw) > 0.1f) rig.SetAutoPanYaw(nextYaw);

        float bw = (lw - 24f) / 5f;
        for (int i = 0; i < AutoPanYawPresets.Length; i++)
        {
            bool match = Math.Abs(rig.AutoPanYaw - AutoPanYawPresets[i]) < 0.25f;
            if (Button(new Rect(x + 18 + i * (bw + 6f), top + 162, bw, 38), AutoPanYawLabels[i], match ? _selectedButton : _button))
                rig.SetAutoPanYaw(AutoPanYawPresets[i]);
        }

        string pitchSign = rig.AutoPanPitch > 0f ? "+" : "";
        SingleLineLabel(new Rect(x + 18, top + 214, 196, 36),
            "Наклон · " + pitchSign + rig.AutoPanPitch.ToString("0.#", CultureInfo.InvariantCulture) + "°/с", true);
        float nextPitch = Slider(69, new Rect(x + 218, top + 218, lw - 268, 28),
            rig.AutoPanPitch, CreatorV010Policy.MinAutoPanPitch, CreatorV010Policy.MaxAutoPanPitch);
        if (Math.Abs(nextPitch - rig.AutoPanPitch) > 0.1f) rig.SetAutoPanPitch(nextPitch);
        if (Button(new Rect(x + 18 + lw - 60f, top + 214, 60f, 36), "0", Math.Abs(rig.AutoPanPitch) < 0.1f ? _selectedButton : _button))
            rig.SetAutoPanPitch(0f);

        L.Label(new Rect(x + 18, top + 260, lw, 34), "Всегда выключен при загрузке сейва", _small);
        Hint(new Rect(x + 18, top + 300, lw, 98),
            "Постоянная скорость панорамы в °/с. Клавиши для плавной камеры и автоповорота можно назначить во вкладке «Настройки».", _atlasDetail);

        // ── Compact bottom status bar ─────────────────────────────────────────────────────
        float sy = top + cardH + 14f;
        L.Box(new Rect(0, sy, w, 58f), GUIContent.none, _card);
        SingleLineLabel(new Rect(18, sy + 11, w - 268f, 36f), rig.Status, true);
        if (Button(new Rect(w - 238f, sy + 9, 220f, 40f), "Клавиши в Настройках →", _button))
        { ShowPage(8); return; }
    }

    private void ScreenshotsSubPage(Rect area)
    {
        var shots = CreatorScreenshotTools.Instance;
        if (shots == null) return;
        if (_shotFolderDraftRev != shots.FolderRevision)
        {
            _shotFolderDraftRev = shots.FolderRevision;
            _shotFolderDraft = shots.Folder ?? "";
        }

        bool help = DetailedHelp;
        bool enabled = GUI.enabled;
        float w = area.width, col = (w - 24f) / 2f, x = col + 24f, lw = col - 36f;
        const float top = 56f;
        float topH = help ? 268f : 194f;

        // ── Top-Left card: Capture Now & Hotkey ───────────────────────────────────────────
        L.Box(new Rect(0, top, col, topH), GUIContent.none, _card);
        L.Label(new Rect(18, top + 12, lw, 38), "Чистый скриншот без HUD", _heading);
        GUI.enabled = enabled && !shots.Busy;
        if (Button(new Rect(18, top + 56, lw, 48), shots.Busy ? "Сохранение PNG…" : "Сделать чистый скриншот", _accentButton))
            shots.TriggerCapture();
        GUI.enabled = enabled;

        SingleLineLabel(new Rect(18, top + 116, 118, 40), "Клавиша", true);
        string keyCaption = shots.Capturing
            ? "Нажмите клавишу…"
            : string.IsNullOrEmpty(shots.Hotkey)
                ? "Назначить…"
                : shots.HotkeyBlocked
                    ? shots.HotkeyDisplay + " · занята меню"
                    : shots.HotkeyDisplay + "  ·  изменить…";
        float keyBtnW = lw - 246f;
        if (Button(new Rect(140, top + 116, keyBtnW, 40), keyCaption, shots.Capturing ? _selectedButton : _button))
        {
            if (shots.Capturing) shots.CancelCapture();
            else shots.StartCapture();
        }
        if (Button(new Rect(140 + keyBtnW + 8f, top + 116, 60f, 40), "F9", _button))
            shots.ResetHotkey();
        GUI.enabled = enabled && !string.IsNullOrEmpty(shots.Hotkey) && !shots.Capturing;
        if (Button(new Rect(140 + keyBtnW + 76f, top + 116, 44f, 40), "×", _button))
            shots.ClearHotkey();
        GUI.enabled = enabled;

        Hint(new Rect(18, top + 168, lw, 88),
            "Скрывает интерфейс игры, вакпак и все оверлеи мода, ждёт чистые кадры и сохраняет PNG без потерь. Esc отменяет назначение клавиши.", _atlasDetail);

        // ── Top-Right card: Quality & Options ─────────────────────────────────────────────
        L.Box(new Rect(x, top, col, topH), GUIContent.none, _card);
        L.Label(new Rect(x + 18, top + 12, lw, 38), "Качество и поведение", _heading);
        SingleLineLabel(new Rect(x + 18, top + 56, 146, 38), "Масштаб PNG", true);
        int sIdx = Array.IndexOf(CreatorV010Policy.ScreenshotScales, shots.Scale);
        if (sIdx < 0) sIdx = 0;
        int nextScale = NavigationChoice(new Rect(x + 168, top + 56, lw - 150, 38), ShotScaleTitles, sIdx);
        if (nextScale >= 0 && nextScale != sIdx) shots.SetScale(CreatorV010Policy.ScreenshotScales[nextScale]);

        float half = (lw - 10f) / 2f;
        if (Button(new Rect(x + 18, top + 114, half, 42),
            shots.HideHud ? "Скрывать HUD: ВКЛ" : "Скрывать HUD: ВЫКЛ",
            shots.HideHud ? _selectedButton : _button))
            shots.SetHideHud(!shots.HideHud);
        if (Button(new Rect(x + 28 + half, top + 114, half, 42),
            shots.ShowToast ? "Уведомление: ВКЛ" : "Уведомление: ВЫКЛ",
            shots.ShowToast ? _selectedButton : _button))
            shots.SetShowToast(!shots.ShowToast);

        Hint(new Rect(x + 18, top + 168, lw, 88),
            "2× и 4× делают снимок в повышенном разрешении (4K/8K). Уведомление показывается только после сохранения PNG.", _atlasDetail);

        // ── Bottom Wide card: Custom Output Folder ────────────────────────────────────────
        float fy = top + topH + 14f;
        float fh = help ? 232f : 196f;
        L.Box(new Rect(0, fy, w, fh), GUIContent.none, _card);
        L.Label(new Rect(18, fy + 12, 480, 38), "Папка сохранения PNG", _heading);
        SingleLineLabel(new Rect(512, fy + 14, w - 530f, 34), "Снято за сеанс: " + shots.TotalCaptured, true);

        float presetW = (w - 36f - 24f) / 4f;
        for (int i = 0; i < ShotPresetTitles.Length; i++)
        {
            string presetPath = shots.PresetFolder(i);
            bool active = string.Equals(shots.Folder, presetPath, StringComparison.OrdinalIgnoreCase);
            if (Button(new Rect(18 + i * (presetW + 8f), fy + 54, presetW, 38), ShotPresetTitles[i], active ? _selectedButton : _button))
                shots.ApplyPreset(i);
        }

        _shotFolderDraft = TextBox("shot-folder", new Rect(18, fy + 104, w - 582f, 40), _shotFolderDraft, 240, "Путь к папке сохранения…");
        float bx = w - 554f;
        if (Button(new Rect(bx, fy + 104, 130f, 40), "Применить", _accentButton))
            shots.SetFolder(_shotFolderDraft, true);
        bx += 138f;
        if (Button(new Rect(bx, fy + 104, 114f, 40), "Вставить", _button))
            shots.PasteFolderFromClipboard();
        bx += 122f;
        GUI.enabled = enabled && !shots.BrowsePending;
        if (Button(new Rect(bx, fy + 104, 142f, 40), shots.BrowsePending ? "Ожидание…" : "Выбрать…", _violetButton))
            shots.BrowseFolderAsync();
        GUI.enabled = enabled;
        bx += 150f;
        if (Button(new Rect(bx, fy + 104, w - 18f - bx, 40), "Открыть", _button))
            shots.OpenFolder();

        SingleLineLabel(new Rect(18, fy + 152, w - 36f, 32), shots.Status, true);
        Hint(new Rect(18, fy + 188, w - 36f, 36), "Файлы сохраняются в формате SR2_ГГГГ-ММ-ДД_ЧЧ-мм-сс_NNN.png; папка создаётся автоматически.", _atlasDetail);
    }

    // Brief parchment notification pill shown AFTER a clean screenshot finishes saving.
    private GUIStyle _shotToastLabel;
    internal void DrawScreenshotToast()
    {
        var shots = CreatorScreenshotTools.Instance;
        if (shots == null || !shots.ToastVisible || Event.current == null || Event.current.type != EventType.Repaint) return;
        if (CreatorScreenshotTools.SuppressOverlays) return;
        Styles();
        var matrix = GUI.matrix; var color = GUI.color;
        try
        {
            GUI.matrix = Matrix4x4.identity;
            float alpha = Mathf.Clamp01(shots.ToastRemaining / 0.5f);
            if (_shotToastLabel == null)
            {
                _shotToastLabel = CopyStyle(_hudLabel ?? _label);
                _shotToastLabel.fontSize = 16;
                _shotToastLabel.fontStyle = FontStyle.Bold;
                _shotToastLabel.alignment = TextAnchor.MiddleLeft;
                _shotToastLabel.wordWrap = false;
                _shotToastLabel.padding = new RectOffset(0, 0, 0, 0);
            }
            string translated = Loc.T(shots.ToastText);
            float textW = Mathf.Ceil(_shotToastLabel.CalcSize(RawContent(translated)).x);
            float bh = 42f, dot = 12f;
            float bw = Mathf.Min(Screen.width - 48f, 18f + dot + 10f + textW + 20f);
            Rect rect = new((Screen.width - bw) * 0.5f, 18f, bw, bh);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            L.Box(rect, GUIContent.none, _hudFrame ?? _card);
            if (_badgeCircle != null && !_badgeCircle.WasCollected)
            {
                GUI.color = new Color(0.16f, 0.72f, 0.48f, alpha);
                GUI.DrawTexture(new Rect(rect.x + 16f, rect.y + (bh - dot) * 0.5f, dot, dot), _badgeCircle);
            }
            GUI.color = new Color(1f, 1f, 1f, alpha);
            L.Label(new Rect(rect.x + 16f + dot + 10f, rect.y, bw - (16f + dot + 26f), bh), RawContent(translated), _shotToastLabel);
        }
        finally { GUI.matrix = matrix; GUI.color = color; }
    }
}
