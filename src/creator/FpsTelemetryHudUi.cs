using UnityEngine;

namespace CreatorToolkit;

// Compact on-screen telemetry HUD (Avg FPS, 1% Low FPS, frame time ms, active relief tier).
// Zero per-repaint allocations: widths and strings refresh only when FpsTelemetry.Revision changes.
// Uses only L.Label / L.Box wrappers so every label honours the mod's UI contract.
internal sealed partial class ToolkitUi
{
    private GUIStyle _telValue, _telUnit, _telDetail, _telTier, _telPlain, _telPlainShadow;
    private int _telRevision = -1;
    private string _telMain = "—", _telDetailText = "", _telTierText = "", _telPlainLine = "";
    private float _telMainW, _telUnitW, _telDetailW, _telTierW;
    private readonly GUIContent _telMeasure = new();

    internal void DrawFpsTelemetryHud()
    {
        if (ModInterop.SlimeFpsPresent) return;
        FpsTelemetry.EnsureConfigLoaded(_app.DataDirectory);
        if (!FpsTelemetry.HudEnabled || Event.current == null || Event.current.type != EventType.Repaint) return;
        if (_app.Ready && _app.Cinema.HideHud) return;

        var matrix = GUI.matrix;
        var color = GUI.color;
        try
        {
            GUI.matrix = Matrix4x4.identity;
            if (_hudFrame != null && _hudLabel != null && _badgeCircle != null && !_badgeCircle.WasCollected)
                DrawThemedTelemetry();
            else
                DrawPlainTelemetry();
        }
        finally
        {
            GUI.matrix = matrix;
            GUI.color = color;
        }
    }

    private Rect TelemetryRect(float width, float height)
    {
        var cap = _app.Capture;
        int c = cap != null ? cap.FpsCorner : 1;
        bool stackWithBasic = cap != null && cap.ShowFps;
        float m = 12f;
        float x = c % 2 == 0 ? m : Screen.width - width - m;
        float offset = stackWithBasic ? 46f : 0f;
        float y = c < 2 ? m + offset : Screen.height - height - m - offset;
        return new Rect(x, y, width, height);
    }

    private void DrawThemedTelemetry()
    {
        if (_telValue == null)
        {
            _telValue = CopyStyle(_hudLabel);
            _telValue.fontSize = 20;
            _telValue.fontStyle = FontStyle.Bold;
            _telValue.alignment = TextAnchor.MiddleLeft;
            _telValue.wordWrap = false;
            _telValue.padding = new RectOffset(0, 0, 0, 0);

            _telUnit = CopyStyle(_telValue);
            _telUnit.fontSize = 13;
            _telUnit.normal.textColor = TextTint(_ink);

            _telDetail = CopyStyle(_telUnit);
            _telDetail.fontSize = 14;
            _telDetail.fontStyle = FontStyle.Normal;
            _telDetail.normal.textColor = TextTint(Hex(0x665749));

            _telTier = CopyStyle(_telUnit);
            _telTier.fontSize = 13;
            _telTier.fontStyle = FontStyle.Bold;
            _telTier.normal.textColor = TextTint(Hex(0x156D62));
            _telRevision = -1;
        }

        if (_telRevision != FpsTelemetry.Revision)
        {
            _telRevision = FpsTelemetry.Revision;
            _telMain = FpsTelemetry.HudMainText;
            _telDetailText = FpsTelemetry.HudDetailText;
            _telTierText = FpsTelemetry.HudTierText;
            _telMeasure.text = _telMain; _telMainW = Mathf.Ceil(_telValue.CalcSize(_telMeasure).x);
            _telMeasure.text = "FPS"; _telUnitW = Mathf.Ceil(_telUnit.CalcSize(_telMeasure).x);
            _telMeasure.text = _telDetailText; _telDetailW = _telDetailText.Length > 0 ? Mathf.Ceil(_telDetail.CalcSize(_telMeasure).x) : 0f;
            _telMeasure.text = _telTierText; _telTierW = _telTierText.Length > 0 ? Mathf.Ceil(_telTier.CalcSize(_telMeasure).x) : 0f;
        }

        float fps = FpsTelemetry.Current.AvgFps;
        Color state = fps <= 0 ? new Color(.62f, .66f, .70f)
            : fps >= 55 ? new Color(.16f, .62f, .40f)
            : fps >= 30 ? new Color(.80f, .56f, .08f)
            : new Color(.82f, .27f, .25f);

        float bh = 38f, dot = 12f;
        float bw = 14f + dot + 8f + _telMainW + 4f + _telUnitW
            + (_telDetailW > 0 ? 10f + _telDetailW : 0f)
            + (_telTierW > 0 ? 10f + _telTierW : 0f) + 16f;
        Rect rect = TelemetryRect(bw, bh);

        GUI.color = Color.white;
        L.Box(rect, GUIContent.none, _hudFrame);
        float x = rect.x + 14f;
        GUI.color = new Color(Mathf.Min(1f, state.r * 1.25f), Mathf.Min(1f, state.g * 1.25f), Mathf.Min(1f, state.b * 1.25f), 1f);
        GUI.DrawTexture(new Rect(x, rect.y + (bh - dot) / 2f, dot, dot), _badgeCircle);
        GUI.color = Color.white;
        x += dot + 8f;

        _telValue.normal.textColor = TextTint(state);
        L.Label(new Rect(x, rect.y, _telMainW + 2f, bh), _telMain, _telValue);
        x += _telMainW + 4f;
        L.Label(new Rect(x, rect.y + 1f, _telUnitW + 2f, bh), "FPS", _telUnit);
        x += _telUnitW + 10f;

        if (_telDetailW > 0f)
        {
            L.Label(new Rect(x, rect.y + 1f, _telDetailW + 2f, bh), _telDetailText, _telDetail);
            x += _telDetailW + 10f;
        }
        if (_telTierW > 0f)
            L.Label(new Rect(x, rect.y + 1f, _telTierW + 2f, bh), _telTierText, _telTier);
    }

    private void DrawPlainTelemetry()
    {
        if (_telPlain == null)
        {
            _telPlain = new GUIStyle { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _telPlainShadow = new GUIStyle { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _telPlainShadow.normal.textColor = new Color(0f, 0f, 0f, .85f);
        }
        if (_telRevision != FpsTelemetry.Revision)
        {
            _telRevision = FpsTelemetry.Revision;
            _telPlainLine = FpsTelemetry.HeaderLine.Length > 0 ? FpsTelemetry.HeaderLine : "FPS —";
        }
        float fps = FpsTelemetry.Current.AvgFps;
        _telPlain.normal.textColor = fps <= 0 ? Color.white
            : fps >= 55 ? new Color(.55f, 1f, .6f)
            : fps >= 30 ? new Color(1f, .9f, .45f)
            : new Color(1f, .5f, .45f);

        float bw = Mathf.Max(150f, _telPlainLine.Length * 9f + 22f), bh = 30f;
        Rect rect = TelemetryRect(bw, bh);
        GUI.color = new Color(0f, 0f, 0f, .58f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white;
        L.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), _telPlainLine, _telPlainShadow);
        L.Label(rect, _telPlainLine, _telPlain);
    }
}
