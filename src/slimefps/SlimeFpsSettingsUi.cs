using UnityEngine;

namespace CreatorToolkit;

// SlimeFPS settings window: the Creator Toolkit optimization page (textures/LOD/distance/decor,
// post-effects, runtime FPS) reused unchanged inside a standalone card, plus an FPS-counter toggle.
internal sealed partial class ToolkitUi
{
    internal void DrawSlimeFpsSettings()
    {
        if (Event.current == null) return;
        Styles();
        var cap = _app.Capture;
        Matrix4x4 original = GUI.matrix;
        Color originalColor = GUI.color, originalContent = GUI.contentColor, originalBackground = GUI.backgroundColor;
        try
        {
            GUI.color = GUI.contentColor = GUI.backgroundColor = Color.white;
            float scale = Mathf.Max(.4f, Mathf.Min(1.1f, Mathf.Min((Screen.width - 48f) / 1180f, (Screen.height - 48f) / 720f)));
            _scale = scale;
            _groupOrigin = Vector2.zero;
            _groupOrigins.Clear(); _groupRects.Clear();
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1));
            float sw = Screen.width / scale, sh = Screen.height / scale;
            const float width = 1180, height = 720;
            Rect window = new((sw - width) / 2, (sh - height) / 2, width, height);
            Fill(new Rect(0, 0, sw, sh), new Color(.19f, .15f, .10f, .22f));
            L.Box(window, GUIContent.none, _frame);
            BeginGroup(window);
            try
            {
                if (cap != null && Button(new Rect(25, 16, 195, 40), cap.ShowFps ? "Счётчик FPS: ВКЛ" : "Счётчик FPS: ВЫКЛ", cap.ShowFps ? _selectedButton : _button))
                    cap.SetShowFps(!cap.ShowFps);
                FpsTelemetry.EnsureConfigLoaded(_app.DataDirectory);
                if (Button(new Rect(228, 16, 195, 40), FpsLocCatalog.T(FpsTelemetry.HudEnabled ? "hud.telemetry.on" : "hud.telemetry.off"), FpsTelemetry.HudEnabled ? _selectedButton : _button))
                    FpsTelemetry.SetHudEnabled(!FpsTelemetry.HudEnabled, _app.DataDirectory);
                var hotkey = _app.Hotkey;
                hotkey.EnsureLoaded();
                L.Label(new Rect(435, 16, 96, 40), "Клавиша", _muted);
                if (Button(new Rect(535, 16, 215, 40), hotkey.Capturing ? "Нажмите клавишу…" : hotkey.Display + " · изменить…", hotkey.Capturing ? _selectedButton : _button))
                { if (hotkey.Capturing) hotkey.CancelCapture(); else hotkey.StartCapture(); }
                GUI.enabled = !hotkey.IsDefault && !hotkey.Capturing;
                if (Button(new Rect(758, 16, 66, 40), "F8", _button)) hotkey.Reset();
                GUI.enabled = true;
                if (Button(new Rect(834, 16, 112, 40), Loc.CycleButtonLabel(), Loc.HasManualOverride ? _selectedButton : _button))
                    Loc.CycleManualLanguage(_app.DataDirectory);
                if (Button(new Rect(width - 172, 16, 44, 40), "?", DetailedHelp ? _selectedButton : _button))
                { DetailedHelp = !DetailedHelp; _app.Notify(DetailedHelp ? "Подсказки включены · пояснения под кнопками" : "Подсказки скрыты"); }
                if (Button(new Rect(width - 120, 16, 95, 40), "Закрыть", _button)) { _app.CloseMenu(); return; }
                _optimizationPage = true;
                OptimizationPage(new Rect(25, 66, width - 50, height - 90));
                if (!_optimizationPage) _app.CloseMenu(); // the page's own «Назад»
            }
            finally { EndGroup(); }
        }
        finally
        {
            GUI.matrix = original;
            GUI.color = originalColor; GUI.contentColor = originalContent; GUI.backgroundColor = originalBackground;
        }
    }
}