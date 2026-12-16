using System;
using System.IO;
using System.Linq;

namespace CreatorToolkit;

// 0.10.0 offline regression: Smart Ranch & Plort Logistics, Scene Staging & Radius Actor Director,
// Persistent Camera & Player Pose Bookmarks, Vacpack Loadout Presets, and expanded action hotkeys.
// Pure policies + JSON schema validation + source wiring; no Unity, no game process, no saves.
internal static class CreatorV010Regression
{
    internal static void Run(Action<bool, string> check, string root)
    {
        void C(bool ok, string name) => check(ok, "0.10.0 / " + name);
        string dir = Path.Combine(root, "src", "creator");
        string R(string name) => File.ReadAllText(Path.Combine(dir, name)).Replace("\r\n", "\n");

        // 1. Radius / cap clamping & angle normalization.
        C(CreatorV010Policy.ClampRanchRadius(10f) == 25f && CreatorV010Policy.ClampRanchRadius(55f) == 50f &&
          CreatorV010Policy.ClampRanchRadius(999f) == 120f && CreatorV010Policy.ClampRanchRadius(float.NaN) == 50f,
          "ranch radius snaps to discrete safe presets and rejects NaN");
        C(CreatorV010Policy.ClampStageRadius(5f) == 15f && CreatorV010Policy.ClampStageRadius(33f) == 30f &&
          CreatorV010Policy.ClampStageRadius(500f) == 100f && CreatorV010Policy.ClampStageRadius(float.PositiveInfinity) == 30f,
          "stage radius snaps to discrete presets and rejects nonfinite");
        C(CreatorV010Policy.ClampHenCap(1) == 4 && CreatorV010Policy.ClampHenCap(9) == 8 && CreatorV010Policy.ClampHenCap(99) == 16 &&
          CreatorV010Policy.ClampRoostroCap(0) == 1 && CreatorV010Policy.ClampRoostroCap(2) == 2 && CreatorV010Policy.ClampRoostroCap(10) == 4,
          "coop population caps snap to valid presets");
        C(CreatorV010Policy.NormalizeYaw(-90f) == 270f && CreatorV010Policy.NormalizeYaw(360f) == 0f &&
          CreatorV010Policy.NormalizeYaw(450f) == 90f && CreatorV010Policy.NormalizeYaw(float.NaN) == 0f,
          "yaw normalizes cleanly into [0, 360)");
        C(CreatorV010Policy.ClampPitch(350f) == -10f && CreatorV010Policy.ClampPitch(20f) == 20f &&
          CreatorV010Policy.ClampPitch(120f) == 89f && CreatorV010Policy.ClampPitch(260f) == -89f &&
          CreatorV010Policy.ClampPitch(float.NaN) == 0f,
          "pitch converts Unity euler X and clamps to [-89, 89]");
        C(CreatorV010Policy.LightingPresets.Length == 4 && CreatorV010Policy.LightingPresets.All(p => p.Hour >= 0f && p.Hour < 24f && !string.IsNullOrWhiteSpace(p.Title)),
          "four filming lighting presets have valid hours and titles");

        // 2. Chicken & Tarr classification + Coop trim math.
        C(CreatorV010Policy.ClassifyChicken("IdentifiableType.ElderHen") == ChickenKind.Elder &&
          CreatorV010Policy.ClassifyChicken("IdentifiableType.ElderRooster") == ChickenKind.Elder &&
          CreatorV010Policy.ClassifyChicken("IdentifiableType.BriarHen") == ChickenKind.Hen &&
          CreatorV010Policy.ClassifyChicken("IdentifiableType.Rooster") == ChickenKind.Roostro &&
          CreatorV010Policy.ClassifyChicken("IdentifiableType.PaintedChick") == ChickenKind.Chick &&
          CreatorV010Policy.ClassifyChicken("SlimeDefinition.Pink") == ChickenKind.None &&
          CreatorV010Policy.ClassifyChicken("") == ChickenKind.None,
          "chicken classifier distinguishes elders, hens, roostros, chicks and non-chickens");
        C(CreatorV010Policy.IsTarrReference("SlimeDefinition.Tarr") && CreatorV010Policy.IsTarrReference("Tarr") &&
          !CreatorV010Policy.IsTarrReference("SlimeDefinition.Pink") && !CreatorV010Policy.IsTarrReference(null),
          "tarr classifier matches Tarr references cleanly");

        CreatorV010Policy.ComputeCoopTrim(3, 14, 5, 6, 8, 2, true, out int re, out int rh, out int rr, out int rc);
        C(re == 3 && rh == 6 && rr == 3 && rc == 0,
          "coop trim removes elders and excess adults while preserving chicks below double cap");
        CreatorV010Policy.ComputeCoopTrim(3, 10, 2, 30, 8, 2, false, out int re2, out int rh2, out int rr2, out int rc2);
        C(re2 == 0 && rh2 == 2 && rr2 == 0 && rc2 == 23,
          "coop trim preserves elders when disabled and trims runaway chick swarms");

        // 3. CameraPoseStore persistence & validation.
        var poseStore = new CameraPoseStore { Save = "20261013155400_5" };
        poseStore.Poses.Add(new CameraPoseRecord
        {
            Id = "p1", Name = "Conservatory Overview", Group = "zoneCore",
            X = 12.5f, Y = 4.2f, Z = -18.0f, Yaw = 135f, Pitch = -12f, Fov = 80f, CustomFov = true, Flying = true, Created = 100
        });
        string poseJson = poseStore.Json();
        var poseBack = CameraPoseStore.Read(poseJson, poseStore.Save);
        C(poseBack.Poses.Count == 1 && poseBack.Poses[0].Name == "Conservatory Overview" &&
          poseBack.Poses[0].Yaw == 135f && poseBack.Poses[0].Pitch == -12f && poseBack.Poses[0].Fov == 80f && poseBack.Poses[0].Flying,
          "camera poses round-trip all position, angle, FOV and flight fields");
        void RejectPose(Action<CameraPoseStore> mutate, string label)
        {
            var s = CameraPoseStore.Read(poseJson, poseStore.Save);
            mutate(s);
            bool rejected = false;
            try { s.Validate(poseStore.Save); } catch (InvalidDataException) { rejected = true; }
            C(rejected, label);
        }
        RejectPose(s => s.Save = "other_save", "camera poses refuse cross-save bleed");
        RejectPose(s => s.Version = 2, "camera poses reject unknown schema versions");
        RejectPose(s => s.Poses[0].X = float.NaN, "camera poses reject NaN coordinates");
        RejectPose(s => s.Poses[0].Yaw = float.PositiveInfinity, "camera poses reject nonfinite camera angles");
        RejectPose(s => s.Poses[0].Name = "bad\nname", "camera poses reject control characters in names");
        RejectPose(s => s.Poses.Add(new CameraPoseRecord { Id = "p1", Name = "Dup", Group = "zoneCore" }), "camera poses reject duplicate IDs");

        // 4. VacLoadoutStore persistence & validation.
        var vacStore = new VacLoadoutStore();
        vacStore.Loadouts.Add(new VacLoadoutRecord
        {
            Id = "v1", Name = "Ranch Care", Created = 100,
            Slots = { new VacSlotRecord { Index = 0, ReferenceId = "IdentifiableType.PogoFruit", Name = "Pogofruit", Count = 100 },
                      new VacSlotRecord { Index = 1, ReferenceId = "IdentifiableType.CarrotVeggie", Name = "Carrot", Count = 50 } }
        });
        string vacJson = vacStore.Json();
        var vacBack = VacLoadoutStore.Read(vacJson);
        C(vacBack.Loadouts.Count == 1 && vacBack.Loadouts[0].Slots.Count == 2 &&
          vacBack.Loadouts[0].Slots[0].Count == 100 && vacBack.Loadouts[0].Slots[1].Index == 1,
          "vacpack loadouts round-trip slots, counts and names");
        void RejectVac(Action<VacLoadoutStore> mutate, string label)
        {
            var s = VacLoadoutStore.Read(vacJson);
            mutate(s);
            bool rejected = false;
            try { s.Validate(); } catch (InvalidDataException) { rejected = true; }
            C(rejected, label);
        }
        RejectVac(s => s.Version = 9, "vacpack loadouts reject unknown schema versions");
        RejectVac(s => s.Loadouts[0].Slots[0].Count = 0, "vacpack loadouts reject zero counts");
        RejectVac(s => s.Loadouts[0].Slots[0].Index = -1, "vacpack loadouts reject negative slot index");
        RejectVac(s => s.Loadouts[0].Slots.Add(new VacSlotRecord { Index = 0, ReferenceId = "x", Name = "x", Count = 1 }), "vacpack loadouts reject duplicate slot indexes");

        // 5. Source wiring, IL2CPP API usage, SlimeFPS/SlimeMap static isolation & localization.
        string mod = R("ToolkitMod.cs"), ui = R("ToolkitUi.cs");
        string ranch = R("CreatorRanchTools.cs"), stage = R("CreatorStageTools.cs"),
               poses = R("CreatorPoseTools.cs"), loadouts = R("CreatorVacLoadoutTools.cs");
        C(mod.Contains("CreatorRanchTools.Init(this);") && mod.Contains("CreatorStageTools.Init(this);") &&
          mod.Contains("CreatorPoseTools.Init(this);") && mod.Contains("CreatorVacLoadoutTools.Init(this);") &&
          mod.Contains("CreatorRanchTools.Instance?.Reset()") && mod.Contains("CreatorStageTools.Instance?.Reset()"),
          "ToolkitMod initializes, ticks and resets all v0.10.0 tools via static Instance (SlimeFPS/SlimeMap safe)");
        C(!ranch.Contains("FindObjectsOfType") && !stage.Contains("FindObjectsOfType") &&
          ranch.Contains("GameModel?.identifiablesByIdent") && stage.Contains("GameModel?.identifiablesByIdent"),
          "ranch and scene director use authoritative native indices without FindObjectsOfType");
        C(ranch.Contains("econ.TrySell(") && ranch.Contains("director.AddItem(") &&
          ranch.Contains("silo.MaybeAddAsResource(") && ranch.Contains("cycle.ImmediatelyRipen(0f)"),
          "ranch logistics integrates real SR2 PlortEconomyDirector, GadgetDirector, SiloStorage and ResourceCycle APIs");
        C(stage.Contains("SlimeEmotions.Emotion.HUNGER") && stage.Contains("feral.ClearFeral(true)") &&
          stage.Contains("LandPlot.Id.CORRAL") && stage.Contains("LandPlot.Id.COOP"),
          "scene director calms emotions/ferals and protects corrals and coops during cleanup");
        C(poses.Contains("camCtrl.SetRotation(Quaternion.Euler(") && poses.Contains("_app.Map.RequestTeleport(") &&
          loadouts.Contains("ammo.MaybeAddResource(") && loadouts.Contains("slot.SetFromMetadata(beforeMeta)"),
          "camera poses use native SRCameraController + safe transit; vac loadouts roll back on slot failure");
        C(ui.Contains("Пресеты вакпака…") && ui.Contains("Режиссёр сцены…") &&
          ui.Contains("Камера-закладки…") && ui.Contains("RanchLogisticsPage("),
          "ToolkitUi wires all four v0.10.0 sub-pages cleanly");

        string tsv = R("LocEnglish.tsv");
        foreach (string key in new[] { "Заморозка сцены", "Логистика и сады", "Сбор свободных плортов", "Умный курятник", "Созреть все сады",
            "Режиссёр сцены…", "Камера-закладки…", "Пресеты вакпака…", "Золотой час · 06:30", "Повернуть к камере", "Успокоить слаймов",
            "Плавная камера", "Автоповорот", "Скриншоты", "Скриншоты…", "Сделать чистый скриншот", "Папка сохранения PNG", "Масштаб PNG" })
            C(tsv.Contains("\n" + key + "\t"), "LocEnglish.tsv contains v0.10.0 key: " + key);

        // 6. Smooth Cinematic Camera & Auto-Pan policy.
        C(CreatorV010Policy.MinCameraSmoothness == 0.05f &&
          CreatorV010Policy.MaxCameraSmoothness == 0.95f &&
          CreatorV010Policy.ClampCameraSmoothness(0.01f) == CreatorV010Policy.MinCameraSmoothness &&
          CreatorV010Policy.ClampCameraSmoothness(5f) == CreatorV010Policy.MaxCameraSmoothness &&
          CreatorV010Policy.ClampCameraSmoothness(float.NaN) == CreatorV010Policy.DefaultCameraSmoothness &&
          MathF.Abs(CreatorV010Policy.CameraTauSeconds(0.05f) - 0.04f) < 0.001f &&
          MathF.Abs(CreatorV010Policy.CameraTauSeconds(0.95f) - 0.48f) < 0.001f &&
          CreatorV010Policy.CameraTauSeconds(0.05f) < CreatorV010Policy.CameraTauSeconds(0.30f) &&
          CreatorV010Policy.CameraTauSeconds(0.30f) < CreatorV010Policy.CameraTauSeconds(0.65f) &&
          CreatorV010Policy.CameraTauSeconds(0.65f) < CreatorV010Policy.CameraTauSeconds(0.95f),
          "smooth camera: smoothness clamps to 0.05..0.95 and maps monotonically to 0.04s..0.48s tau");
        C(CreatorV010Policy.ClampAutoPanYaw(-90f) == -45f && CreatorV010Policy.ClampAutoPanYaw(90f) == 45f &&
          CreatorV010Policy.ClampAutoPanYaw(float.NaN) == CreatorV010Policy.DefaultAutoPanYaw &&
          CreatorV010Policy.ClampAutoPanPitch(-30f) == -15f && CreatorV010Policy.ClampAutoPanPitch(30f) == 15f &&
          CreatorV010Policy.ClampAutoPanPitch(float.NaN) == 0f,
          "auto-pan: yaw and pitch rates clamped safely");
        C(MathF.Abs(CreatorV010Policy.DeltaAngle(350f, 10f) - 20f) < 0.001f &&
          MathF.Abs(CreatorV010Policy.DeltaAngle(10f, 350f) - (-20f)) < 0.001f &&
          CreatorV010Policy.DeltaAngle(float.NaN, 10f) == 0f,
          "delta angle handles 0/360 wraparound and NaN");

        // Critically-damped spring: zero overshoot, convergence, frame-rate independence.
        float c1 = 0f, v1 = 0f;
        bool overshot = false;
        for (int i = 0; i < 180; i++)
        {
            CreatorV010Policy.StepCriticallyDampedScalar(ref c1, ref v1, 30f, 0.18f, 1f / 60f);
            if (c1 > 30.001f) overshot = true;
        }
        C(!overshot && MathF.Abs(c1 - 30f) < 0.01f && MathF.Abs(v1) < 0.01f,
          "critically damped spring converges cleanly with zero overshoot");
        float aPos = 0f, aVel = 0f, bPos = 0f, bVel = 0f;
        CreatorV010Policy.StepCriticallyDampedScalar(ref aPos, ref aVel, 45f, 0.2f, 1f / 30f);
        CreatorV010Policy.StepCriticallyDampedScalar(ref bPos, ref bVel, 45f, 0.2f, 1f / 60f);
        CreatorV010Policy.StepCriticallyDampedScalar(ref bPos, ref bVel, 45f, 0.2f, 1f / 60f);
        C(MathF.Abs(aPos - bPos) < 0.01f && MathF.Abs(aVel - bVel) < 0.05f,
          "critically damped spring is frame-rate independent (1x33ms == 2x16.6ms)");
        float yawCur = 350f, yawVel = 0f;
        for (int i = 0; i < 120; i++)
            CreatorV010Policy.StepCriticallyDampedAngle(ref yawCur, ref yawVel, 10f, 0.15f, 1f / 60f);
        C(MathF.Abs(CreatorV010Policy.DeltaAngle(yawCur, 10f)) < 0.05f,
          "critically damped yaw wraps cleanly across 360->0 boundary");
        float nanVal = float.NaN, nanVel = float.PositiveInfinity;
        CreatorV010Policy.StepCriticallyDampedScalar(ref nanVal, ref nanVel, 12f, 0.2f, 0.016f);
        C(nanVal == 12f && nanVel == 0f, "critically damped spring recovers from NaN/Inf state");

        // Multi-frame Smooth Camera raw-delta accumulation (SRCameraController planar/pitch model):
        // 0% eaten total rotation across 360->0 wrap, smooth monotonic inertia coasting after input stops.
        var srCam = new CreatorV010Policy.SmoothCameraState();
        float simYaw = 340f, simPitch = 10f;
        bool initApply = CreatorV010Policy.StepSmoothCamera(ref srCam, simYaw, simPitch, -89f, 89f, 1f / 60f, true, 0.70f, false, 0f, 0f);
        for (int i = 0; i < 15; i++)
        {
            simYaw = CreatorV010Policy.NormalizeYaw(simYaw + 4f);
            simPitch -= 2f;
            CreatorV010Policy.StepSmoothCamera(ref srCam, simYaw, simPitch, -89f, 89f, 1f / 60f, true, 0.70f, false, 0f, 0f);
        }
        float lagAtStopYaw = CreatorV010Policy.DeltaAngle(srCam.CurrentYaw, 40f);
        float lagAtStopPitch = -20f - srCam.CurrentPitch;
        bool trailingWithMomentum = lagAtStopYaw > 5f && srCam.VelocityYaw > 20f && lagAtStopPitch < -2f && srCam.VelocityPitch < -10f;
        bool monotonicCoast = true;
        float prevRemYaw = lagAtStopYaw;
        float prevRemPitch = MathF.Abs(lagAtStopPitch);
        for (int i = 0; i < 240; i++)
        {
            CreatorV010Policy.StepSmoothCamera(ref srCam, simYaw, simPitch, -89f, 89f, 1f / 60f, true, 0.70f, false, 0f, 0f);
            float remYaw = CreatorV010Policy.DeltaAngle(srCam.CurrentYaw, 40f);
            float remPitch = MathF.Abs(-20f - srCam.CurrentPitch);
            if (remYaw < -0.002f || remYaw > prevRemYaw + 0.002f) monotonicCoast = false;
            if (remPitch > prevRemPitch + 0.002f) monotonicCoast = false;
            prevRemYaw = remYaw;
            prevRemPitch = remPitch;
        }
        C(!initApply && trailingWithMomentum && monotonicCoast &&
          MathF.Abs(CreatorV010Policy.DeltaAngle(srCam.CurrentYaw, 40f)) < 0.01f &&
          MathF.Abs(srCam.CurrentPitch - (-20f)) < 0.01f,
          "smooth camera accumulates 100% raw yaw/pitch across 360 wrap and coasts monotonically with 0% eaten input");

        // Multi-frame FreeCam transform write-back model: next frame game rotation starts from smoothed output + raw delta.
        var freeCam = new CreatorV010Policy.SmoothCameraState();
        float freeWrittenYaw = 100f, freeWrittenPitch = -15f;
        CreatorV010Policy.StepSmoothCamera(ref freeCam, freeWrittenYaw, freeWrittenPitch, -89f, 89f, 1f / 60f, true, 0.75f, false, 0f, 0f);
        for (int i = 0; i < 20; i++)
        {
            float observedYaw = CreatorV010Policy.NormalizeYaw(freeWrittenYaw + 3f);
            float observedPitch = freeWrittenPitch + 1.5f;
            if (CreatorV010Policy.StepSmoothCamera(ref freeCam, observedYaw, observedPitch, -89f, 89f, 1f / 60f, true, 0.75f, false, 0f, 0f))
            {
                freeWrittenYaw = freeCam.CurrentYaw;
                freeWrittenPitch = freeCam.CurrentPitch;
                freeCam.LastObservedYaw = freeWrittenYaw;
                freeCam.LastObservedPitch = freeWrittenPitch;
            }
        }
        for (int i = 0; i < 240; i++)
        {
            if (CreatorV010Policy.StepSmoothCamera(ref freeCam, freeWrittenYaw, freeWrittenPitch, -89f, 89f, 1f / 60f, true, 0.75f, false, 0f, 0f))
            {
                freeWrittenYaw = freeCam.CurrentYaw;
                freeWrittenPitch = freeCam.CurrentPitch;
                freeCam.LastObservedYaw = freeWrittenYaw;
                freeCam.LastObservedPitch = freeWrittenPitch;
            }
        }
        C(MathF.Abs(CreatorV010Policy.DeltaAngle(freeWrittenYaw, 160f)) < 0.01f &&
          MathF.Abs(freeWrittenPitch - 15f) < 0.01f,
          "smooth camera FreeCam write-back loop eats 0% of total rotation over 20 frames + inertia coast");

        // Variable dt stability (including 250 ms hitch clamped to 50 ms) and teleport cut-reset (>75 deg yaw / ExternalJump).
        var varCam = new CreatorV010Policy.SmoothCameraState();
        float[] jitterDts = { 0.006f, 0.024f, 0.011f, 0.045f, 0.250f, 0.008f, 0.016f, 0.033f };
        CreatorV010Policy.StepSmoothCamera(ref varCam, 0f, 0f, -85f, 85f, 1f / 60f, true, 0.65f, false, 0f, 0f);
        bool varStable = true;
        float varGameYaw = 0f;
        for (int i = 0; i < 240; i++)
        {
            if (i < 10) varGameYaw = CreatorV010Policy.NormalizeYaw(varGameYaw + 5f);
            float dt = jitterDts[i % jitterDts.Length];
            CreatorV010Policy.StepSmoothCamera(ref varCam, varGameYaw, 0f, -85f, 85f, dt, true, 0.65f, false, 0f, 0f);
            float rem = CreatorV010Policy.DeltaAngle(varCam.CurrentYaw, varGameYaw);
            if (!float.IsFinite(varCam.CurrentYaw) || !float.IsFinite(varCam.VelocityYaw) || rem < -0.02f) varStable = false;
        }
        C(varStable && MathF.Abs(CreatorV010Policy.DeltaAngle(varCam.CurrentYaw, 50f)) < 0.02f,
          "smooth camera stays stable and overshoot-free under variable dt and 250 ms frame hitches");

        var cutCam = new CreatorV010Policy.SmoothCameraState();
        CreatorV010Policy.StepSmoothCamera(ref cutCam, 10f, 0f, -89f, 89f, 1f / 60f, true, 0.80f, false, 0f, 0f);
        CreatorV010Policy.StepSmoothCamera(ref cutCam, 30f, 5f, -89f, 89f, 1f / 60f, true, 0.80f, false, 0f, 0f);
        bool teleportApplied = CreatorV010Policy.StepSmoothCamera(ref cutCam, 150f, -10f, -89f, 89f, 1f / 60f, true, 0.80f, false, 0f, 0f);
        bool snappedOnCut = !teleportApplied && MathF.Abs(cutCam.CurrentYaw - 150f) < 0.001f &&
            MathF.Abs(cutCam.TargetYaw - 150f) < 0.001f && cutCam.VelocityYaw == 0f && cutCam.VelocityPitch == 0f;
        cutCam.ExternalJump = true;
        bool extApplied = CreatorV010Policy.StepSmoothCamera(ref cutCam, 210f, 12f, -89f, 89f, 1f / 60f, true, 0.80f, false, 0f, 0f);
        C(snappedOnCut && !extApplied && MathF.Abs(cutCam.CurrentYaw - 210f) < 0.001f && MathF.Abs(cutCam.CurrentPitch - 12f) < 0.001f,
          "smooth camera snaps cleanly on >75 deg teleport cut or ExternalJump without lurching");

        // Auto-Pan ramp-in composes smoothly with manual input and respects pitch bounds.
        var panCam = new CreatorV010Policy.SmoothCameraState();
        CreatorV010Policy.StepSmoothCamera(ref panCam, 0f, 0f, -85f, 85f, 1f / 60f, true, 0.50f, true, 20f, -5f);
        for (int i = 0; i < 60; i++)
            CreatorV010Policy.StepSmoothCamera(ref panCam, 0f, 0f, -85f, 85f, 1f / 60f, true, 0.50f, true, 20f, -5f);
        C(panCam.AutoPanBlend >= 0.99f && panCam.TargetYaw > 14f && panCam.CurrentYaw > 8f && panCam.CurrentPitch < -2f,
          "smooth camera auto-pan ramps smoothly and drives both yaw and pitch");

        var rigCfg = new CreatorV010Policy.CameraRigConfig { SmoothEnabled = true, Smoothness = 0.78f, AutoPanYaw = -18.5f, AutoPanPitch = 4.5f };
        var rigBack = CreatorV010Policy.ParseCameraRigConfig(CreatorV010Policy.SerializeCameraRigConfig(rigCfg));
        C(rigBack.SmoothEnabled && MathF.Abs(rigBack.Smoothness - 0.78f) < 0.001f &&
          MathF.Abs(rigBack.AutoPanYaw - (-18.5f)) < 0.01f && MathF.Abs(rigBack.AutoPanPitch - 4.5f) < 0.01f,
          "camera-rig.cfg round-trips cleanly");

        // Spawn UI quantity row non-clipping budget & 9-language single-line fit.
        CreatorV010Policy.ComputeSpawnQuantityRow(CreatorV010Policy.SpawnRightPanelWidth,
            out float sqLabelX, out float sqLabelW, out float sqBtnX, out float sqBtnW, out float sqRowH);
        bool qtyRowBudgetOk = sqRowH >= 36f && sqLabelW >= 148f && sqBtnW >= 168f &&
            sqLabelX == CreatorV010Policy.SpawnCardPad &&
            sqLabelX + sqLabelW + CreatorV010Policy.SpawnQuantityRowGap <= sqBtnX + 0.01f &&
            sqBtnX + sqBtnW <= CreatorV010Policy.SpawnRightPanelWidth - CreatorV010Policy.SpawnCardPad + 0.01f;
        bool allQtySingleLine = true;
        foreach (string fname in new[] { "LocEnglish.tsv", "LocFrench.tsv", "LocGerman.tsv", "LocSpanish.tsv",
            "LocChinese.tsv", "LocJapanese.tsv", "LocKorean.tsv", "LocPortuguese.tsv" })
        {
            string tbl = R(fname);
            string qtyVal = tbl.Split('\n').FirstOrDefault(l => l.StartsWith("Количество · \t", StringComparison.Ordinal))?.Split('\t')[1] ?? "";
            string placeVal = tbl.Split('\n').FirstOrDefault(l => l.StartsWith("Выбрать место…\t", StringComparison.Ordinal))?.Split('\t')[1] ?? "";
            if (qtyVal.Length == 0 || qtyVal.Contains('\n') || (qtyVal + "250").Length > 20 ||
                placeVal.Length == 0 || placeVal.Contains('\n') || placeVal.Length > 20)
                allQtySingleLine = false;
        }
        C(qtyRowBudgetOk && allQtySingleLine,
          "spawn quantity row gives >=148x38px non-overlapping single-line budget across all 9 languages");

        // 7. Clean HUD-less Lossless PNG Screenshot policy.
        C(CreatorV010Policy.ClampScreenshotScale(1) == 1 && CreatorV010Policy.ClampScreenshotScale(2) == 2 &&
          CreatorV010Policy.ClampScreenshotScale(3) == 2 && CreatorV010Policy.ClampScreenshotScale(8) == 4,
          "screenshot scale clamps to 1x / 2x / 4x");
        C(CreatorV010Policy.ValidateScreenshotFolder(@"C:\Users\Test\Pictures\SR2\", out string normFolder, out _) &&
          normFolder == @"C:\Users\Test\Pictures\SR2" &&
          !CreatorV010Policy.ValidateScreenshotFolder("", out _, out _) &&
          !CreatorV010Policy.ValidateScreenshotFolder(@"relative\folder", out _, out _) &&
          !CreatorV010Policy.ValidateScreenshotFolder(@"C:\Users\..\Secret", out _, out _) &&
          !CreatorV010Policy.ValidateScreenshotFolder("C:\\Bad|Path", out _, out _) &&
          !CreatorV010Policy.ValidateScreenshotFolder("C:\\" + new string('a', 250), out _, out _),
          "screenshot folder validator accepts clean absolute paths and rejects relative, traversal and invalid paths");
        C(CreatorV010Policy.BuildScreenshotFileName(new DateTime(2026, 12, 16, 2, 35, 9), 7) == "SR2_2026-12-16_02-35-09_007.png",
          "screenshot filename format matches SR2_YYYY-MM-DD_HH-mm-ss_NNN.png");

        byte[] goodHdr = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0x0F, 0x00, 0, 0, 0x08, 0x70 };
        byte[] goodTail = { 0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0xAE, 0x42, 0x60, 0x82 };
        byte[] badTail = { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        C(CreatorV010Policy.IsCompletePng(goodHdr, goodTail, out int pw, out int ph) && pw == 3840 && ph == 2160 &&
          !CreatorV010Policy.IsCompletePng(goodHdr, badTail, out _, out _) &&
          !CreatorV010Policy.IsCompletePng(badTail, goodTail, out _, out _),
          "PNG completeness check verifies signature, IHDR dimensions and IEND trailer");

        var shotCfg = new CreatorV010Policy.ScreenshotConfig { Folder = @"C:\Shots\SR2", Hotkey = "F11", Scale = 2, HideHud = true, ShowToast = false };
        var shotBack = CreatorV010Policy.ParseScreenshotConfig(CreatorV010Policy.SerializeScreenshotConfig(shotCfg), @"C:\Default");
        var shotUnbound = CreatorV010Policy.ParseScreenshotConfig("hotkey=\nscale=4\n", @"C:\Default");
        C(shotBack.Folder == @"C:\Shots\SR2" && shotBack.Hotkey == "F11" && shotBack.Scale == 2 && shotBack.HideHud && !shotBack.ShowToast &&
          shotUnbound.Hotkey == "" && shotUnbound.Scale == 4 && shotUnbound.Folder == @"C:\Default",
          "screenshots.cfg round-trips folder, hotkey (including unbound), scale and flags");

        // 8. Filming & QA-fix wiring checks.
        string rigSrc = R("CreatorCameraRigTools.cs"), shotSrc = R("CreatorScreenshotTools.cs"),
               shotUi = R("CreatorCameraShotUi.cs"), capUi = R("CaptureUi.cs"),
               stageUi = R("CreatorStageUi.cs"), ranchUi = R("CreatorRanchUi.cs"),
               typoSrc = R("NativeTypography.cs");
        C(rigSrc.Contains("nameof(KFCCameraHandler.CameraLateUpdate)") &&
          rigSrc.Contains("HarmonyLib.Priority.Last") &&
          rigSrc.Contains("HookCoexistence.Track(") &&
          rigSrc.Contains("HookCoexistence.Fault(nameof(AfterCameraLateUpdate)") &&
          CoexistencePolicy.Feature("AfterCameraLateUpdate") == "Плавная камера" &&
          !rigSrc.Contains("camCtrl.SetRotation(") &&
          rigSrc.Contains("camCtrl._planarDirection") &&
          rigSrc.Contains("camCtrl._targetVerticalAngle") &&
          rigSrc.Contains("camCtrl.CameraSpringEffect") &&
          rigSrc.Contains("Cursor.lockState != CursorLockMode.Locked") &&
          rigSrc.Contains("AutoPanActive = false;") &&
          mod.Contains("CreatorCameraRigHooks.Install(HarmonyInstance)"),
          "smooth camera rig uses cooperative boot-time KFCCameraHandler.CameraLateUpdate Postfix, avoids SetRotation corruption, preserves spring effect, pauses on menus/unlocked cursor, and never auto-spins on load");
        C(ui.Contains("_label.wordWrap = false;") &&
          ui.Contains("private void SingleLineLabel(") &&
          ui.Contains("CreatorV010Policy.ComputeSpawnQuantityRow(") &&
          ui.Contains("SingleLineLabel(new Rect(x+qtyX,top+168,qtyW,rowH),\"Количество · \"+_quantity)") &&
          typoSrc.Contains("_singleLabel20,_singleLabel18,_singleLabel16,_singleLabel15,_singleLabel14,_singleMuted17,_singleMuted15,_singleMuted14"),
          "Spawn UI quantity row and single-line labels disable wordWrap, auto-fit width, and sync CJK locale fonts");
        C(shotSrc.Contains("ScreenCapture.CaptureScreenshot(_tempPath, Scale)") && shotSrc.Contains("SuppressOverlays = true;") &&
          shotSrc.Contains("SuppressOverlays = false;") && shotSrc.Contains("FolderBrowserDialog") && shotSrc.Contains("File.Move(_tempPath, _finalPath, true)"),
          "clean screenshots suppress all overlays, capture lossless PNG atomically, and browse folder out-of-process");
        C(mod.Contains("if (CreatorScreenshotTools.SuppressOverlays) return;") && mod.Contains("_ui.DrawScreenshotToast()") &&
          mod.Contains("CreatorCameraRigTools.Init(this);") && mod.Contains("CreatorScreenshotTools.Init(this);") &&
          mod.Contains("case \"menu-smooth-cam\":") && mod.Contains("case \"menu-screenshots\":"),
          "ToolkitMod suppresses all IMGUI overlays during capture and wires smooth camera & screenshot lifecycles");
        C(capUi.Contains("SmoothCameraSubPage(area)") && capUi.Contains("ScreenshotsSubPage(area)") &&
          shotUi.Contains("Slider(67,") && shotUi.Contains("Slider(68,") && shotUi.Contains("Slider(69,"),
          "CaptureUi wires smooth camera and screenshot sub-tabs with non-conflicting slider IDs 67..69");
        C(stage.Contains("SubbehaviourPlexer") && stage.Contains("if (!body.isKinematic)") &&
          stageUi.Contains("\"Радиус сцены\", _label") && ranchUi.Contains("RanchTargetTitles[0]"),
          "live QA fixes applied: kinematic/plexer guard, Stage radius label and weighted Ranch target pills");
    }
}
