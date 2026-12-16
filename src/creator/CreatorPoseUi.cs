using System;
using UnityEngine;

namespace CreatorToolkit;

// Creator Toolkit v0.10.0 — Persistent Camera & Player Pose Bookmarks UI (sub-page of «Съёмка»).
internal sealed partial class ToolkitUi
{
    private bool _posePage;
    private string _poseName = "";
    private Vector2 _poseScroll;

    internal void ShowCameraPosesForTest()
    {
        ShowTabForTest(5);
        _timePage = _phenomenaPage = _capturePage = _stagePage = false;
        _posePage = true;
    }

    private void CameraPosesPage(Rect area)
    {
        var poses = CreatorPoseTools.Instance;
        if (poses == null) { _posePage = false; return; }
        poses.EnsureLoaded();

        float w = area.width;
        L.Label(new Rect(0, 0, w - 220f, 38), "Камера-закладки · " + poses.Poses.Count + " / " + CreatorV010Policy.MaxCameraPoses, _heading);
        if (Button(new Rect(w - 200f, 0, 200f, 40), "Назад", _button)) { _posePage = false; ClearInteraction(); return; }

        _poseName = TextBox("pose-name", new Rect(0, 52, w - 532f, 38), _poseName, CreatorV010Policy.MaxNameLength, "Название ракурса…");
        bool prev = GUI.enabled;
        GUI.enabled = prev && poses.Poses.Count < CreatorV010Policy.MaxCameraPoses;
        if (Button(new Rect(w - 518f, 50, 236f, 42), "Сохранить ракурс", _accentButton))
        {
            string name = _poseName;
            _app.Queue("pose save", () => poses.SaveCurrent(name));
            _poseName = "";
        }
        GUI.enabled = prev;
        if (Button(new Rect(w - 270f, 50, 270f, 42),
            poses.ApplyFovOnRestore ? "Восстанавливать FOV: ВКЛ" : "Восстанавливать FOV: ВЫКЛ",
            poses.ApplyFovOnRestore ? _selectedButton : _button))
            poses.SetApplyFov(!poses.ApplyFovOnRestore);

        const float listTop = 104f, listH = 436f, rowH = 68f;
        L.Box(new Rect(0, listTop, w, listH), GUIContent.none, _card);
        var list = poses.Poses;
        Rect view = new(12, listTop + 10, w - 24, listH - 20);
        _poseScroll = BeginScroll(81, view, _poseScroll, list.Count * rowH, rowH);
        try
        {
            if (list.Count == 0)
            {
                L.Label(new Rect(14, 14, view.width - 70, 90),
                    "Пока нет сохранённых ракурсов. Введите название и нажмите «Сохранить ракурс» — сохранятся позиция, углы камеры и FOV.", _muted);
            }
            else
            {
                float rowW = view.width - 54f;
                for (int i = 0; i < list.Count; i++)
                {
                    float y = i * rowH - _poseScroll.y;
                    if (y + rowH <= 0 || y >= view.height) continue;
                    var p = list[i];
                    L.Box(new Rect(0, y, rowW, rowH - 8), GUIContent.none, _card);
                    L.Label(new Rect(14, y + 4, rowW - 356, 28), p.Name, _label);
                    string meta = $"X {p.X:0.0}  Y {p.Y:0.0}  Z {p.Z:0.0}  ·  Yaw {p.Yaw:0}°  Pitch {p.Pitch:0}°  ·  FOV {p.Fov:0}°" + (p.Flying ? " · Полёт" : "");
                    L.Label(new Rect(14, y + 32, rowW - 356, 24), meta, _small);
                    string id = p.Id;
                    if (Button(new Rect(rowW - 336, y + 10, 140, 40), "Перейти", _accentButton))
                        _app.Queue("pose apply", () => poses.ApplyPose(id));
                    if (Button(new Rect(rowW - 188, y + 10, 126, 40), "Обновить", _button))
                        _app.Queue("pose overwrite", () => poses.Overwrite(id));
                    if (Button(new Rect(rowW - 54, y + 10, 44, 40), "×", _button))
                        _app.Queue("pose delete", () => poses.Delete(id));
                }
            }
        }
        finally { EndGroup(); }

        L.Label(new Rect(0, listTop + listH + 10f, w, 34f), poses.Status, _muted);
    }
}
