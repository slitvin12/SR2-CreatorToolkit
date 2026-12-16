namespace CreatorToolkit;

// Pure zero-allocation edge gate for Unity InputSystem ButtonControl reads across
// multi-pass OnGUI frames and Update ticks. Prevents a single physical click/key press
// from firing more than once when:
//  - OnGUI runs multiple events (Layout / MouseDown / Repaint) in the same frame,
//  - InputSystem keeps wasPressedThisFrame true across consecutive render frames
//    sharing the same m_UpdateCountLastPressed step,
//  - FixedUpdate or input-map updates re-pulse wasPressedThisFrame while the button
//    is still physically held down, or
//  - a menu / placement mode opens while the pointer or key is already held.
internal struct PointerPressGate
{
    internal bool HeldConsumed;
    internal bool WaitingForRelease;
    internal bool HasConsumedStep;
    internal uint ConsumedStep;
    internal int ConsumedFrame;
    internal int LastObservedFrame;
    internal bool CurFrameHeld;
    internal bool PrevFrameHeld;

    internal static PointerPressGate Create() => new PointerPressGate
    {
        ConsumedFrame = -1,
        LastObservedFrame = -1
    };

    internal void Reset()
    {
        HeldConsumed = false;
        WaitingForRelease = false;
        HasConsumedStep = false;
        ConsumedStep = 0;
        ConsumedFrame = -1;
        LastObservedFrame = -1;
        CurFrameHeld = false;
        PrevFrameHeld = false;
    }

    internal void Observe(bool isPressed, int frame)
    {
        if (frame != LastObservedFrame)
        {
            PrevFrameHeld = LastObservedFrame >= 0 && frame == LastObservedFrame + 1 && CurFrameHeld;
            CurFrameHeld = isPressed;
            LastObservedFrame = frame;
        }
        else
        {
            CurFrameHeld = isPressed;
        }

        if (!isPressed)
        {
            WaitingForRelease = false;
            HeldConsumed = false;
        }
    }

    internal void ArmFromCurrent(bool isPressed, bool hasStep, uint pressStep, int frame)
    {
        Observe(isPressed, frame);
        WaitingForRelease = isPressed;
        HeldConsumed = isPressed;
        ConsumedFrame = frame;
        if (hasStep)
        {
            HasConsumedStep = true;
            ConsumedStep = pressStep;
        }
    }

    internal bool CanConsume(bool isPressed, bool wasPressedThisFrame, bool hasStep, uint pressStep, int frame)
    {
        Observe(isPressed, frame);
        if (!wasPressedThisFrame) return false;
        if (WaitingForRelease || HeldConsumed) return false;
        if (isPressed && PrevFrameHeld) return false;
        if (ConsumedFrame == frame) return false;
        if (HasConsumedStep && hasStep && ConsumedStep == pressStep) return false;
        return true;
    }

    internal void Consume(bool isPressed, bool hasStep, uint pressStep, int frame)
    {
        Observe(isPressed, frame);
        ConsumedFrame = frame;
        HeldConsumed = isPressed;
        WaitingForRelease = isPressed;
        if (hasStep)
        {
            HasConsumedStep = true;
            ConsumedStep = pressStep;
        }
    }
}

internal static class PointerPressPolicy
{
    // Guards UI spawn triggers ("Создать перед камерой" / "Выбрать место…") against
    // physical mouse-switch micro-bounce and duplicate trigger bursts without blocking
    // rapid intentional clicks (>80 ms apart) or programmatic API/test spawns.
    internal const float SpawnDebounceSeconds = 0.08f;

    internal static bool AllowSpawnTrigger(int lastFrame, float lastUnscaledTime, int currentFrame, float currentUnscaledTime)
    {
        if (lastFrame == currentFrame) return false;
        if (!float.IsFinite(currentUnscaledTime)) return true;
        if (lastFrame < 0 || !float.IsFinite(lastUnscaledTime)) return true;
        float dt = currentUnscaledTime - lastUnscaledTime;
        if (dt >= 0f && dt < SpawnDebounceSeconds) return false;
        return true;
    }
}
