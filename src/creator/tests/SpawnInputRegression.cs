using System;
using System.IO;
using CreatorToolkit;

internal static class SpawnInputRegression
{
    internal static void Run(Action<bool, string> check, string root)
    {
        void C(bool condition, string name) => check(condition, "spawn-input / " + name);

        // 1. Multi-pass OnGUI within a single frame (Layout -> MouseDown -> Repaint) fires once.
        var g = PointerPressGate.Create();
        g.Observe(false, 9);
        g.Observe(true, 10); // OnUpdate TickPlayerReadouts observes press on frame 10 before OnGUI
        bool p1 = g.CanConsume(true, true, true, 50, 10);
        if (p1) g.Consume(true, true, 50, 10);
        bool p2 = g.CanConsume(true, true, true, 50, 10); // MouseDown pass
        bool p3 = g.CanConsume(true, true, true, 50, 10); // Repaint pass
        C(p1 && !p2 && !p3 && g.ConsumedFrame == 10, "same-frame multi-pass OnGUI consumes a press exactly once");

        // 2. Multi-frame stale wasPressedThisFrame with same InputUpdate step is rejected.
        bool staleHeld = g.CanConsume(true, true, true, 50, 11);
        g.Observe(false, 12); // button released
        bool staleAfterRelease = g.CanConsume(false, true, true, 50, 12);
        C(!staleHeld && !staleAfterRelease, "stale InputUpdate press step never double-fires on later frames");

        // 3. Held button with a bumped InputUpdate step (e.g. FixedUpdate/map re-pulse) is rejected until release.
        var gHeld = PointerPressGate.Create();
        gHeld.Observe(false, 19);
        bool firstClick = gHeld.CanConsume(true, true, true, 70, 20);
        if (firstClick) gHeld.Consume(true, true, 70, 20);
        bool heldRepulse = gHeld.CanConsume(true, true, true, 71, 21);
        bool heldRepulse2 = gHeld.CanConsume(true, true, true, 72, 22);
        gHeld.Observe(false, 23); // physical release
        bool secondClick = gHeld.CanConsume(true, true, true, 73, 24);
        if (secondClick) gHeld.Consume(true, true, 73, 24);
        C(firstClick && !heldRepulse && !heldRepulse2 && secondClick, "held button cannot retrigger until physically released");

        // 4. Drag-in from empty area (button already held on previous frame) cannot fire a button.
        var gDrag = PointerPressGate.Create();
        gDrag.Observe(true, 30); // pressed on empty space, not consumed
        bool dragIntoButton = gDrag.CanConsume(true, true, true, 80, 31);
        C(!dragIntoButton, "dragging into a button with LMB already held on previous frame is ignored");

        // 5. Non-consecutive frame gap (menu closed then reopened later) does not falsely block a fresh click.
        var gGap = PointerPressGate.Create();
        gGap.Observe(true, 40);
        gGap.Observe(false, 41);
        bool afterGap = gGap.CanConsume(true, true, true, 90, 200);
        C(afterGap, "fresh click after non-consecutive frame gap succeeds");

        // 6. Sub-frame fast tap (pressed & released within same frame: isPressed=false, wasPressedThisFrame=true).
        var gTap = PointerPressGate.Create();
        gTap.Observe(false, 49);
        bool tap1 = gTap.CanConsume(false, true, true, 100, 50);
        if (tap1) gTap.Consume(false, true, 100, 50);
        bool tap1SecondPass = gTap.CanConsume(false, true, true, 100, 50);
        bool tap1StaleNextFrame = gTap.CanConsume(false, true, true, 100, 51);
        bool tap2NextClick = gTap.CanConsume(false, true, true, 101, 55);
        C(tap1 && !tap1SecondPass && !tap1StaleNextFrame && tap2NextClick, "sub-frame fast tap fires once and allows later distinct taps");

        // 7. ArmFromCurrent on entering "Выбрать место…" requires release + new step before placing.
        var gPlace = PointerPressGate.Create();
        gPlace.ArmFromCurrent(true, true, 200, 60);
        bool placeSameFrame = gPlace.CanConsume(true, true, true, 200, 60);
        bool placeHeldNext = gPlace.CanConsume(true, true, true, 201, 61);
        gPlace.Observe(false, 62); // released entry click
        bool placeStaleStep = gPlace.CanConsume(false, true, true, 200, 62);
        bool placeRealClick = gPlace.CanConsume(true, true, true, 202, 65);
        if (placeRealClick) gPlace.Consume(true, true, 202, 65);
        bool placeRealDuplicate = gPlace.CanConsume(true, true, true, 203, 66);
        C(!placeSameFrame && !placeHeldNext && !placeStaleStep && placeRealClick && !placeRealDuplicate,
            "placement mode armed from button click ignores entry click and fires once on real placement click");

        // 8. Sequential intentional clicks each fire exactly once.
        var gSeq = PointerPressGate.Create();
        int fires = 0;
        for (int click = 0; click < 3; click++)
        {
            int f = 100 + click * 10;
            uint step = (uint)(300 + click);
            gSeq.Observe(false, f - 1);
            for (int pass = 0; pass < 3; pass++)
                if (gSeq.CanConsume(true, true, true, step, f)) { gSeq.Consume(true, true, step, f); fires++; }
            if (gSeq.CanConsume(true, true, true, step, f + 1)) { gSeq.Consume(true, true, step, f + 1); fires++; }
            gSeq.Observe(false, f + 2);
        }
        C(fires == 3, "three distinct clicks with multi-pass OnGUI and hold frames produce exactly 3 fires");

        // 9. Micro-bounce debounce policy on spawn entrypoints.
        C(PointerPressPolicy.AllowSpawnTrigger(-1, -10f, 1, 0.01f), "first spawn trigger is always allowed");
        C(!PointerPressPolicy.AllowSpawnTrigger(10, 5.00f, 10, 5.00f), "same-frame duplicate spawn trigger is rejected");
        C(!PointerPressPolicy.AllowSpawnTrigger(10, 5.00f, 11, 5.02f), "20 ms micro-bounce spawn trigger is rejected");
        C(!PointerPressPolicy.AllowSpawnTrigger(10, 5.00f, 12, 5.079f), "79 ms micro-bounce spawn trigger is rejected");
        C(PointerPressPolicy.AllowSpawnTrigger(10, 5.00f, 13, 5.081f), "intentional click at >=80 ms is allowed");
        C(PointerPressPolicy.AllowSpawnTrigger(10, 5.00f, 14, 5.50f), "normal subsequent click is allowed");
        C(PointerPressPolicy.AllowSpawnTrigger(10, float.NaN, 11, 5.01f) &&
          PointerPressPolicy.AllowSpawnTrigger(10, 10.0f, 11, 1.0f), "NaN or non-monotonic clock never deadlocks spawn triggers");

        // 10. Static source wiring checks across ToolkitUi, SpawnPlacementTools, ActorTools and ExplorerUi.
        string dir = Path.Combine(root, "src", "creator");
        string R(string name) => File.ReadAllText(Path.Combine(dir, name)).Replace("\r\n", "\n");
        string ui = R("ToolkitUi.cs");
        string placement = R("SpawnPlacementTools.cs");
        string actors = R("ActorTools.cs");
        string explorer = R("ExplorerUi.cs");

        C(ui.Contains("private PointerPressGate _leftPressGate = PointerPressGate.Create();") &&
          ui.Contains("_leftPressGate.ArmFromCurrent(") &&
          ui.Contains("if (_leftPressGate.ConsumedFrame == frame)") &&
          ui.Contains("left.m_UpdateCountLastPressed") &&
          ui.Contains("_leftPressGate.CanConsume(") &&
          ui.Contains("PointerPressPolicy.AllowSpawnTrigger(_lastUiSpawnFrame,_lastUiSpawnTime"),
            "ToolkitUi gates Pressed() with PointerPressGate + m_UpdateCountLastPressed and debounces UI spawn");

        C(placement.Contains("ArmControl(ref _leftGate,mouse?.leftButton,frame);") &&
          placement.Contains("if(frame<=_armedFrame)") &&
          placement.Contains("TryConsumeControl(ref _leftGate,mouse.leftButton,frame)") &&
          placement.Contains("control.m_UpdateCountLastPressed") &&
          placement.Contains("PointerPressPolicy.AllowSpawnTrigger(_lastPlaceFrame,_lastPlaceTime,frame,now)"),
            "SpawnPlacementTools arms controls on Begin, skips entry frame, gates Tick presses, and debounces Place()");

        C(actors.Contains("private static GameObject InstantiateFromModel(ActorModel model)") &&
          actors.Contains("!existing.WasCollected") &&
          !actors.Contains("GetGameObject()??InstantiationHelpers") &&
          !actors.Contains("GetGameObject() ?? InstantiationHelpers"),
            "ActorTools uses Unity/IL2CPP-safe InstantiateFromModel instead of C# null-coalescing on GameObject");

        C(explorer.Contains("private PointerPressGate _radarRightGate=PointerPressGate.Create();") &&
          explorer.Contains("rightBtn.m_UpdateCountLastPressed") &&
          explorer.Contains("_radarRightGate.Consume("),
            "ExplorerUi radar right-click uses PointerPressGate");
    }
}
