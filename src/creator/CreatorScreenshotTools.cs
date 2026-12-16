using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Il2CppMonomiPark.ScriptedValue;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CreatorToolkit;

// Creator Toolkit v0.10.0 — Clean HUD-less Max-Quality Lossless PNG Screenshots to Custom Folder.
// Suppresses native HUD + Vacpack AND all mod IMGUI overlays for clean HDRP frames, captures
// lossless PNG via ScreenCapture.CaptureScreenshot (1x / 2x / 4x), verifies PNG IHDR+IEND completion,
// saves atomically as SR2_YYYY-MM-DD_HH-mm-ss_NNN.png, restores prior UI/HUD, and only then shows a toast.
internal sealed class CreatorScreenshotTools
{
    internal static CreatorScreenshotTools Instance { get; private set; }
    internal static bool SuppressOverlays { get; private set; }
    internal static void Init(ToolkitMod app) => Instance = new CreatorScreenshotTools(app);

    private enum ShotPhase { Idle, PreHide, PostShotWait, WaitingFile }

    private readonly ToolkitMod _app;
    private ShotPhase _phase;
    private int _waitFrames;
    private ScriptedBool _hud, _vac;
    private bool _savedNativeHud, _prevHudVisible, _prevVacVisible;
    private string _tempPath = "", _finalPath = "", _finalName = "";
    private float _fileDeadline, _nextPollAt;
    private long _lastTempSize = -1;
    private int _stableChecks;
    private float _toastUntil = -10f;
    private volatile bool _browseBusy;
    private volatile bool _browseDone;
    private string _browsePath;
    private string _browseError;

    internal string Folder { get; private set; } = "";
    internal string Hotkey { get; private set; } = CreatorV010Policy.DefaultScreenshotHotkey;
    internal int Scale { get; private set; } = 1;
    internal bool HideHud { get; private set; } = true;
    internal bool ShowToast { get; private set; } = true;
    internal bool Capturing { get; private set; }
    internal bool Busy => _phase != ShotPhase.Idle;
    internal bool BrowsePending => _browseBusy;
    internal int FolderRevision { get; private set; }

    internal int TotalCaptured { get; private set; }
    internal string LastFileName { get; private set; } = "";
    internal string LastFilePath { get; private set; } = "";
    internal int LastWidth { get; private set; }
    internal int LastHeight { get; private set; }
    internal long LastBytes { get; private set; }
    internal string Status { get; private set; } = "Готов к съёмке чистого PNG";
    internal string ToastText { get; private set; } = "";
    internal float ToastRemaining => Mathf.Max(0f, _toastUntil - Time.unscaledTime);
    internal bool ToastVisible => ShowToast && !SuppressOverlays && ToastRemaining > 0f && ToastText.Length > 0;

    internal string HotkeyDisplay => ActionHotkeyPolicy.Display(Hotkey);
    internal bool HotkeyBlocked => !string.IsNullOrEmpty(Hotkey) && !ActionHotkeyPolicy.Active(Hotkey, _app.Hotkey?.Key);

    private CreatorScreenshotTools(ToolkitMod app)
    {
        _app = app;
        Folder = DefaultFolder();
    }

    private string ConfigPath() => string.IsNullOrEmpty(_app.DataDirectory)
        ? ""
        : Path.Combine(_app.DataDirectory, CreatorV010Policy.ScreenshotConfigFile);

    internal string DefaultFolder()
    {
        string pic = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (!string.IsNullOrWhiteSpace(pic)) return Path.Combine(pic, "SlimeRancher2");
        return Path.Combine(_app.DataDirectory ?? "", "Screenshots");
    }

    internal string PresetFolder(int index)
    {
        switch (index)
        {
            case 0: return DefaultFolder();
            case 1:
            {
                string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                return !string.IsNullOrWhiteSpace(desk) ? Path.Combine(desk, "SR2_Screenshots") : DefaultFolder();
            }
            case 2:
            {
                string vid = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                return !string.IsNullOrWhiteSpace(vid) ? Path.Combine(vid, "SR2_Screenshots") : DefaultFolder();
            }
            default:
                return Path.Combine(_app.DataDirectory ?? "", "Screenshots");
        }
    }

    internal void Load()
    {
        Folder = DefaultFolder();
        string path = ConfigPath();
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        try
        {
            var cfg = CreatorV010Policy.ParseScreenshotConfig(File.ReadAllText(path, Encoding.UTF8), DefaultFolder());
            Folder = cfg.Folder;
            Hotkey = cfg.Hotkey;
            Scale = cfg.Scale;
            HideHud = cfg.HideHud;
            ShowToast = cfg.ShowToast;
            FolderRevision++;
        }
        catch (Exception e) { _app.LoggerInstance.Warning("[screenshots] load: " + e.Message); }
    }

    private bool SaveConfig()
    {
        string path = ConfigPath();
        if (string.IsNullOrEmpty(path)) return false;
        try
        {
            Directory.CreateDirectory(_app.DataDirectory);
            var cfg = new CreatorV010Policy.ScreenshotConfig
            {
                Folder = Folder,
                Hotkey = Hotkey,
                Scale = Scale,
                HideHud = HideHud,
                ShowToast = ShowToast,
            };
            string temp = path + ".tmp";
            File.WriteAllText(temp, CreatorV010Policy.SerializeScreenshotConfig(cfg), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            return true;
        }
        catch (Exception e) { _app.LoggerInstance.Warning("[screenshots] save: " + e.Message); return false; }
    }

    internal void SetScale(int scale)
    {
        int clamped = CreatorV010Policy.ClampScreenshotScale(scale);
        if (clamped == Scale) return;
        Scale = clamped;
        SaveConfig();
    }

    internal void SetHideHud(bool hide)
    {
        if (HideHud == hide) return;
        HideHud = hide;
        SaveConfig();
    }

    internal void SetShowToast(bool show)
    {
        if (ShowToast == show) return;
        ShowToast = show;
        if (!ShowToast) _toastUntil = -10f;
        SaveConfig();
    }

    internal bool SetFolder(string raw, bool notify = true)
    {
        if (!CreatorV010Policy.ValidateScreenshotFolder(raw, out string normalized, out string error))
        {
            Status = error;
            if (notify) _app.Notify(error);
            return false;
        }
        try { Directory.CreateDirectory(normalized); }
        catch (Exception e)
        {
            Status = "Не удалось создать папку: " + e.Message;
            if (notify) _app.Notify(Status);
            return false;
        }
        Folder = normalized;
        FolderRevision++;
        SaveConfig();
        Status = "Папка скриншотов сохранена";
        if (notify) _app.Notify("Папка скриншотов: " + Folder);
        return true;
    }

    internal void ApplyPreset(int index) => SetFolder(PresetFolder(index), true);

    internal void PasteFolderFromClipboard()
    {
        string clip = "";
        try { clip = GUIUtility.systemCopyBuffer ?? ""; } catch { }
        if (string.IsNullOrWhiteSpace(clip)) { _app.Notify("Буфер обмена пуст."); return; }
        SetFolder(clip, true);
    }

    internal void BrowseFolderAsync()
    {
        if (_browseBusy) { _app.Notify("Окно выбора папки уже открыто."); return; }
        _browseBusy = true;
        _browseDone = false;
        _browsePath = null;
        _browseError = null;
        string initial = Folder;
        var thread = new Thread(() =>
        {
            try
            {
                const string script =
                    "Add-Type -AssemblyName System.Windows.Forms; " +
                    "$d = New-Object System.Windows.Forms.FolderBrowserDialog; " +
                    "$d.Description = 'Creator Toolkit - Screenshots Folder'; " +
                    "$d.ShowNewFolderButton = $true; " +
                    "if ($env:SR2_SHOT_INIT_DIR -and (Test-Path -LiteralPath $env:SR2_SHOT_INIT_DIR)) { $d.SelectedPath = $env:SR2_SHOT_INIT_DIR }; " +
                    "if ($d.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) { [Console]::Out.Write($d.SelectedPath) }";
                var psi = new ProcessStartInfo("powershell.exe")
                {
                    Arguments = "-NoProfile -STA -WindowStyle Hidden -Command \"" + script + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                };
                if (!string.IsNullOrEmpty(initial)) psi.Environment["SR2_SHOT_INIT_DIR"] = initial;
                using var proc = Process.Start(psi);
                if (proc == null) { _browseError = "Не удалось запустить диалог выбора папки."; return; }
                string output = proc.StandardOutput.ReadToEnd().Trim();
                proc.WaitForExit(120000);
                if (!proc.HasExited) { try { proc.Kill(); } catch { } }
                if (output.Length > 0) _browsePath = output;
            }
            catch (Exception e) { _browseError = e.Message; }
            finally { _browseDone = true; _browseBusy = false; }
        }) { IsBackground = true, Name = "CreatorToolkit.FolderPicker" };
        thread.Start();
        Status = "Открыто окно выбора папки…";
    }

    internal void OpenFolder()
    {
        string dir = Folder;
        if (!CreatorV010Policy.ValidateScreenshotFolder(dir, out string normalized, out string err))
        { _app.Notify(err); return; }
        try
        {
            Directory.CreateDirectory(normalized);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + normalized + "\"") { UseShellExecute = true });
        }
        catch (Exception e) { _app.Notify("Не удалось открыть папку: " + e.Message); }
    }

    // ── Rebindable Screenshot Hotkey ──────────────────────────────────────────────────────
    internal void StartCapture()
    {
        _app.Hotkey?.CancelCapture();
        _app.Shortcuts?.CancelCapture();
        Capturing = true;
    }

    internal void CancelCapture() => Capturing = false;

    internal void ResetHotkey()
    {
        Capturing = false;
        string def = CreatorV010Policy.DefaultScreenshotHotkey;
        if (string.Equals(def, MenuHotkeyPolicy.Normalize(_app.Hotkey?.Key), StringComparison.Ordinal))
        { _app.Notify("Клавиша F9 сейчас занята меню."); return; }
        Hotkey = def;
        SaveConfig();
        _app.Notify("Клавиша скриншота: " + HotkeyDisplay);
    }

    internal void ClearHotkey()
    {
        Capturing = false;
        if (string.IsNullOrEmpty(Hotkey)) return;
        Hotkey = "";
        SaveConfig();
        _app.Notify("Клавиша скриншота снята");
    }

    internal void TickCapture(Keyboard kb)
    {
        if (!Capturing || kb == null) return;
        if (kb.escapeKey.wasPressedThisFrame) { Capturing = false; _app.Notify("Клавиша скриншота не изменена"); return; }
        foreach (var name in MenuHotkeyPolicy.Keys)
        {
            var control = MenuHotkey.Control(kb, name);
            if (control == null || !control.wasPressedThisFrame) continue;
            Capturing = false;
            string k = ActionHotkeyPolicy.Key(name);
            if (k == null) { _app.Notify("Эта клавиша не подходит: Esc, F1, Tab, Enter, пробел и стрелки заняты."); return; }
            if (string.Equals(k, MenuHotkeyPolicy.Normalize(_app.Hotkey?.Key), StringComparison.Ordinal))
            { _app.Notify("Эта клавиша уже открывает меню."); return; }
            Hotkey = k;
            bool saved = SaveConfig();
            _app.Notify("Клавиша скриншота: " + HotkeyDisplay + (saved ? "" : " (не сохранено)"));
            return;
        }
    }

    internal void TickHotkey(Keyboard kb, bool textFocused)
    {
        if (kb == null || Capturing || Busy || string.IsNullOrEmpty(Hotkey)) return;
        if (_app.Coop?.ChatOpen == true || _app.Coop?.UiOpen == true) return;
        if (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed || kb.leftAltKey.isPressed || kb.rightAltKey.isPressed) return;
        if (!ActionHotkeyPolicy.Active(Hotkey, _app.Hotkey?.Key)) return;
        textFocused |= NativeUiPriority.ExternalTextFocused;
        if (textFocused && MenuHotkeyPolicy.Typing(Hotkey)) return;
        var control = MenuHotkey.Control(kb, Hotkey);
        if (control != null && control.wasPressedThisFrame) TriggerCapture();
    }

    // ── Clean HUD-less Lossless PNG Capture Pipeline ──────────────────────────────────────
    internal bool TriggerCapture()
    {
        if (_phase != ShotPhase.Idle)
        {
            _app.Notify("Скриншот уже сохраняется…");
            return false;
        }
        string targetDir = Folder;
        if (!CreatorV010Policy.ValidateScreenshotFolder(targetDir, out targetDir, out _))
            targetDir = DefaultFolder();
        try { Directory.CreateDirectory(targetDir); }
        catch (Exception e)
        {
            Status = "Нет доступа к папке: " + e.Message;
            _app.Notify(Status);
            return false;
        }

        DateTime now = DateTime.Now;
        string name = "";
        string finalPath = "";
        for (int seq = 1; seq <= 999; seq++)
        {
            name = CreatorV010Policy.BuildScreenshotFileName(now, seq);
            finalPath = Path.Combine(targetDir, name);
            if (!File.Exists(finalPath)) break;
        }
        _finalName = name;
        _finalPath = finalPath;
        _tempPath = Path.Combine(targetDir, ".sr2_shot_" + Guid.NewGuid().ToString("N") + ".tmp.png");
        _toastUntil = -10f; // Ensure previous toast cannot bleed into frame.

        _savedNativeHud = false;
        _hud = null;
        _vac = null;
        if (HideHud && _app.Ready && _app.Context != null && !_app.Context.WasCollected)
        {
            try
            {
                _hud = _app.Context.HudVisible;
                _vac = _app.Context.VacVisible;
                if (_hud != null && !_hud.WasCollected)
                {
                    _prevHudVisible = _hud.Value;
                    _prevVacVisible = _vac != null && !_vac.WasCollected && _vac.Value;
                    _savedNativeHud = true;
                    _hud.Value = false;
                    if (_vac != null && !_vac.WasCollected) _vac.Value = false;
                }
            }
            catch { _savedNativeHud = false; _hud = null; _vac = null; }
        }

        SuppressOverlays = true;
        _waitFrames = 3; // Flush HDRP TAA + IMGUI overlays before calling ScreenCapture.
        _phase = ShotPhase.PreHide;
        Status = "Скрытие HUD и съёмка…";
        return true;
    }

    private void EnforceHiddenHud()
    {
        if (!HideHud || !_savedNativeHud) return;
        try
        {
            if (_hud != null && !_hud.WasCollected && _hud.Value) _hud.Value = false;
            if (_vac != null && !_vac.WasCollected && _vac.Value) _vac.Value = false;
        }
        catch { }
    }

    private void RestoreVisibility()
    {
        SuppressOverlays = false;
        if (_savedNativeHud)
        {
            _savedNativeHud = false;
            bool keepHidden = _app.Cinema?.HideHud ?? false;
            try
            {
                if (!keepHidden)
                {
                    if (_hud != null && !_hud.WasCollected) _hud.Value = _prevHudVisible;
                    if (_vac != null && !_vac.WasCollected) _vac.Value = _prevVacVisible;
                }
            }
            catch { }
        }
        _hud = null;
        _vac = null;
    }

    private void CleanupTemp()
    {
        if (string.IsNullOrEmpty(_tempPath)) return;
        try { if (File.Exists(_tempPath)) File.Delete(_tempPath); } catch { }
        _tempPath = "";
    }

    internal void Tick()
    {
        if (_browseDone)
        {
            _browseDone = false;
            string chosen = _browsePath;
            string err = _browseError;
            _browsePath = null;
            _browseError = null;
            if (!string.IsNullOrEmpty(chosen)) SetFolder(chosen, true);
            else if (!string.IsNullOrEmpty(err)) { Status = err; _app.Notify(err); }
            else Status = "Выбор папки отменён";
        }

        switch (_phase)
        {
            case ShotPhase.Idle:
                return;

            case ShotPhase.PreHide:
                EnforceHiddenHud();
                if (--_waitFrames > 0) return;
                try
                {
                    ScreenCapture.CaptureScreenshot(_tempPath, Scale);
                    _waitFrames = 2; // Keep overlays/HUD hidden while Unity grabs the clean frame.
                    _phase = ShotPhase.PostShotWait;
                }
                catch (Exception e)
                {
                    RestoreVisibility();
                    CleanupTemp();
                    _phase = ShotPhase.Idle;
                    Status = "Ошибка скриншота: " + e.Message;
                    _app.Fail("clean screenshot", e);
                }
                return;

            case ShotPhase.PostShotWait:
                EnforceHiddenHud();
                if (--_waitFrames > 0) return;
                RestoreVisibility();
                _fileDeadline = Time.unscaledTime + 15f;
                _nextPollAt = Time.unscaledTime + 0.05f;
                _lastTempSize = -1;
                _stableChecks = 0;
                _phase = ShotPhase.WaitingFile;
                Status = "Сохранение PNG…";
                return;

            case ShotPhase.WaitingFile:
                if (Time.unscaledTime < _nextPollAt) return;
                _nextPollAt = Time.unscaledTime + 0.06f;
                if (TryFinalizePng()) return;
                if (Time.unscaledTime >= _fileDeadline)
                {
                    CleanupTemp();
                    _phase = ShotPhase.Idle;
                    Status = "Скриншот не завершился вовремя — проверьте папку";
                    _app.Notify(Status);
                }
                return;
        }
    }

    private bool TryFinalizePng()
    {
        if (string.IsNullOrEmpty(_tempPath) || !File.Exists(_tempPath)) return false;
        long len;
        try { len = new FileInfo(_tempPath).Length; }
        catch { return false; }
        if (len < 64) return false;
        if (len != _lastTempSize) { _lastTempSize = len; _stableChecks = 0; return false; }
        if (++_stableChecks < 2) return false;

        int width, height;
        try
        {
            byte[] header = new byte[24], tail = new byte[12];
            using var fs = new FileStream(_tempPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (fs.Length < 40) return false;
            if (fs.Read(header, 0, header.Length) < header.Length) return false;
            fs.Seek(-tail.Length, SeekOrigin.End);
            if (fs.Read(tail, 0, tail.Length) < tail.Length) return false;
            if (!CreatorV010Policy.IsCompletePng(header, tail, out width, out height)) return false;
        }
        catch { return false; }

        try
        {
            File.Move(_tempPath, _finalPath, true);
        }
        catch
        {
            // Unity's background PNG writer may still be closing its file handle for a frame; retry next poll.
            return false;
        }

        _tempPath = "";
        LastFileName = _finalName;
        LastFilePath = _finalPath;
        LastWidth = width;
        LastHeight = height;
        LastBytes = len;
        TotalCaptured++;
        _phase = ShotPhase.Idle;

        string sizeText = FormatFileSize(len);
        Status = LastFileName + " · " + width + "×" + height + " · " + sizeText;
        ToastText = "Скриншот: " + LastFileName + " · " + width + "×" + height + " (" + sizeText + ")";
        if (ShowToast) _toastUntil = Time.unscaledTime + 3.8f;
        _app.Notify(ToastText);
        return true;
    }

    private static string FormatFileSize(long bytes)
    {
        if (bytes >= 1024 * 1024)
            return (bytes / (1024f * 1024f)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        return Math.Max(1, bytes / 1024).ToString(CultureInfo.InvariantCulture) + " KB";
    }

    internal bool Handle(string command)
    {
        if (command == "clean-screenshot")
        {
            TriggerCapture();
            return true;
        }
        return false;
    }

    internal string Diagnostics() =>
        $"Screenshots: total={TotalCaptured} hotkey={(string.IsNullOrEmpty(Hotkey) ? "-" : Hotkey)} scale={Scale}x hideHud={HideHud} busy={Busy} suppress={SuppressOverlays} last={(string.IsNullOrEmpty(LastFileName) ? "-" : LastFileName + "(" + LastWidth + "x" + LastHeight + ")")} folder={Folder}\n";

    internal void Reset()
    {
        Capturing = false;
        RestoreVisibility();
        if (_phase == ShotPhase.PreHide || _phase == ShotPhase.PostShotWait)
        {
            CleanupTemp();
            _phase = ShotPhase.Idle;
        }
    }

    internal void Shutdown()
    {
        Capturing = false;
        RestoreVisibility();
        CleanupTemp();
        _phase = ShotPhase.Idle;
        _toastUntil = -10f;
    }
}
