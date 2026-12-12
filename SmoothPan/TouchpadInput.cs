using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SmoothPan;

internal sealed class TouchpadInput : IDisposable
{
    private const int GetMessageHook = 3;
    private const nuint RemoveMessage = 1;
    private const nuint SubclassId = 0x535038;
    private const uint NonClientDestroy = 0x0082;
    private const uint CancelMode = 0x001F;
    private const uint KillFocus = 0x0008;
    private const uint CaptureChanged = 0x0215;
    private const uint PointerDown = 0x0246;
    private const uint PointerUpdate = 0x0245;
    private const uint PointerUp = 0x0247;
    private const uint PointerCaptureChanged = 0x024C;
    private const uint MouseWheel = 0x020A;
    private const uint MouseHorizontalWheel = 0x020E;
    private const uint InteractionBegin = 0x1;
    private const uint InteractionEnd = 0x2;
    private const uint InteractionCancel = 0x4;
    private const uint InteractionInertia = 0x8;
    private const int WheelReleaseMilliseconds = 70;

    private readonly Native.Hook hookProcedure;
    private readonly Native.Subclass subclassProcedure;
    private readonly Native.OutputCallback outputProcedure;
    private readonly Func<bool> canStart;
    private readonly Func<bool> canContinue;
    private readonly Func<double> sensitivity;
    private readonly Func<int> zoomDirection;
    private readonly Func<int> middleDelayMilliseconds;
    private readonly Action pinchStarted;
    private readonly Action pinchEnded;
    private readonly Action<string> log;
    private readonly SubpixelMotion motion = new();
    private readonly PinchSpeedMeter pinchSpeed = new();
    private readonly MiddleButtonGuard middleButtonGuard = new();
    private readonly System.Windows.Forms.Timer wheelReleaseTimer;
    private nint context;
    private nint hook;
    private nint targetWindow;
    private bool targetSubclassed;
    private bool threadRegistered;
    private bool mouseDown;
    private bool failed;
    private bool disposed;
    private bool processingPointer;
    private Exception? callbackFailure;
    private GestureMode gestureMode;
    private double bufferedX;
    private double bufferedY;
    private double bufferedLogScale;
    private double wheelRemainder;
    private double panObservedLogScale;
    private int panObservedFrames;
    private bool pinchActive;
    private bool middleDelayReported;

    internal nint Window { get; }
    internal long QueueMessages { get; private set; }
    internal long PointerMessages { get; private set; }
    internal long Frames { get; private set; }
    internal long FrameReadFailures { get; private set; }
    internal long Updates { get; private set; }
    internal long WheelEvents { get; private set; }
    internal long MouseMoves { get; private set; }
    internal long Starts { get; private set; }
    internal long PinchStarts { get; private set; }
    internal long ZoomEvents { get; private set; }
    internal long PanToPinchCorrections { get; private set; }
    internal long MiddlePressBlocks { get; private set; }
    internal int MiddleDelayRemaining { get; private set; }
    internal double LastScale { get; private set; } = 1;
    internal bool Active => mouseDown;
    internal bool PinchActive => pinchActive;
    internal int LastPinchSpeedRating { get; private set; } = 1;
    internal int PeakPinchSpeedRating { get; private set; } = 1;
    internal double LastPinchSpeedMultiplier { get; private set; } = 0.25;
    internal double LastPinchScaleRate { get; private set; }
    internal string LastInputMode { get; private set; } = "waiting";
    internal string TargetDescription { get; private set; } = "waiting";
    internal string LastFrameError { get; private set; } = "none";
    internal uint ThreadId { get; }

    internal TouchpadInput(nint window, Func<bool> canStart, Func<bool> canContinue,
        Func<double> sensitivity, Func<int> zoomDirection, Func<int> middleDelayMilliseconds,
        Action pinchStarted, Action pinchEnded, Action<string> log)
    {
        Window = window;
        this.canStart = canStart;
        this.canContinue = canContinue;
        this.sensitivity = sensitivity;
        this.zoomDirection = zoomDirection;
        this.middleDelayMilliseconds = middleDelayMilliseconds;
        this.pinchStarted = pinchStarted;
        this.pinchEnded = pinchEnded;
        this.log = log;
        hookProcedure = OnGetMessage;
        subclassProcedure = OnTargetMessage;
        outputProcedure = OnOutput;
        wheelReleaseTimer = new System.Windows.Forms.Timer { Interval = WheelReleaseMilliseconds };
        wheelReleaseTimer.Tick += OnWheelRelease;

        ThreadId = Native.GetCurrentThreadId();
        uint windowThread = Native.GetWindowThreadProcessId(window, out _);
        if (windowThread != ThreadId)
            throw new InvalidOperationException("The drawing viewport is not on AutoCAD's active UI thread.");

        try
        {
            Native.Check(Native.CreateInteractionContext(out context));
            Native.Check(Native.RegisterOutputCallbackInteractionContext(context, outputProcedure, 0));
            Native.Check(Native.SetInteractionConfigurationInteractionContext(context, 1,
                [new Native.Configuration { Id = 1, Flags = 1 | 2 | 4 | 16 }]));
            Native.Check(Native.SetPropertyInteractionContext(context, 1, 1));
            Native.Check(Native.SetPropertyInteractionContext(context, 3, 0));

            hook = Native.SetWindowsHookEx(GetMessageHook, hookProcedure, 0, ThreadId);
            if (hook == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot monitor AutoCAD's input queue.");
            if (!Native.RegisterTouchpadCapableThread(true))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows refused thread-level trackpad registration.");
            threadRegistered = true;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private const uint MiddleDoubleClick = 0x0209;
    private const uint MiddleDown = 0x0207;
    private static readonly int MessageIdOffset = Marshal.OffsetOf<Native.Message>(nameof(Native.Message.Id)).ToInt32();
    [DllImport("user32.dll")]
    private static extern nint GetMessageExtraInfo();
    internal long PanDoubleClicks { get; private set; }

    // Preserve the down/up pair for dragging. Never rewrite untagged physical clicks.
    internal static bool NormalizePanPress(nint pointer, uint id, nuint marker)
    {
        if (id != MiddleDoubleClick || marker != Native.InjectedMarker) return false;
        Marshal.WriteInt32(pointer, MessageIdOffset, (int)MiddleDown);
        return true;
    }
    private nint OnGetMessage(int code, nuint remove, nint messagePointer)
    {
        if (code >= 0 && remove == RemoveMessage && !failed && !disposed)
        {
            try
            {
                var message = Marshal.PtrToStructure<Native.Message>(messagePointer);
                if (message.Id == MiddleDoubleClick &&
                    NormalizePanPress(messagePointer, message.Id, (nuint)GetMessageExtraInfo()))
                    PanDoubleClicks++;
                bool touchpadMessage = false;
                if (message.Id is PointerDown or PointerUpdate or PointerUp)
                {
                    uint pointerId = (uint)(message.WParam & 0xffff);
                    touchpadMessage = Native.GetPointerType(pointerId, out uint type) && type == Native.Touchpad;
                }
                else if (message.Id is MouseWheel or MouseHorizontalWheel)
                {
                    touchpadMessage = Native.GetCurrentInputMessageSource(out var source) &&
                        source.DeviceType == Native.TouchpadMessageDevice;
                }

                if (touchpadMessage)
                {
                    QueueMessages++;
                    EnsureTarget(message.Window);
                }
            }
            catch (Exception ex)
            {
                failed = true;
                SafeEndGesture();
                log("Input discovery stopped: " + ex.Message + ". Run SP8OFF, then SP8ON to retry.");
            }
        }
        return Native.CallNextHookEx(hook, code, remove, messagePointer);
    }

    private void EnsureTarget(nint window)
    {
        if (window == 0 || (targetSubclassed && window == targetWindow)) return;
        SafeEndGesture();
        if (targetSubclassed && Native.IsWindow(targetWindow))
            Native.RemoveWindowSubclass(targetWindow, subclassProcedure, SubclassId);
        targetWindow = window;
        targetSubclassed = false;
        if (!Native.SetWindowSubclass(targetWindow, subclassProcedure, SubclassId, 0))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot attach to the touchpad message target.");
        targetSubclassed = true;
        TargetDescription = $"0x{targetWindow:X}/{Native.ClassName(targetWindow)}";
        log("Touchpad target " + TargetDescription);
    }

    private nint OnTargetMessage(nint window, uint message, nuint wParam, nint lParam, nuint id, nuint data)
    {
        if (message == NonClientDestroy)
        {
            if (window == targetWindow)
            {
                targetSubclassed = false;
                targetWindow = 0;
                SafeEndGesture();
            }
            return Native.DefSubclassProc(window, message, wParam, lParam);
        }

        try
        {
            if (message is PointerDown or PointerUpdate or PointerUp)
            {
                uint pointerId = (uint)(wParam & 0xffff);
                if (Native.GetPointerType(pointerId, out uint type) && type == Native.Touchpad &&
                    HandlePointer(message, pointerId))
                    return 0;
            }
            else if (message is MouseWheel or MouseHorizontalWheel)
            {
                if (HandleWheel(message, wParam)) return 0;
            }
            else if (message is CancelMode or KillFocus or CaptureChanged or PointerCaptureChanged)
            {
                EndGesture();
            }
        }
        catch (Exception ex)
        {
            SafeEndGesture();
            Native.StopInteractionContext(context);
            LastFrameError = ex.Message;
            log("Input event failed: " + ex.Message);
        }
        return Native.DefSubclassProc(window, message, wParam, lParam);
    }

    private bool HandlePointer(uint message, uint pointerId)
    {
        PointerMessages++;
        bool wasActive = mouseDown || gestureMode != GestureMode.Waiting;
        if (!(mouseDown ? canContinue() : canStart()))
        {
            if (wasActive) EndGesture();
            Native.StopInteractionContext(context);
            return wasActive;
        }

        uint frameCount = 0;
        uint pointerCount = 0;
        if (!Native.GetPointerFrameTouchpadInfoHistory(pointerId, ref frameCount, ref pointerCount, null))
        {
            RecordFrameFailure("size", Marshal.GetLastWin32Error());
            return false;
        }
        int count = checked((int)(frameCount * pointerCount));
        if (count <= 0 || count > 65536)
        {
            RecordFrameFailure("count", 0);
            return false;
        }

        var contacts = new Native.TouchInfo[count];
        if (!Native.GetPointerFrameTouchpadInfoHistory(pointerId, ref frameCount, ref pointerCount, contacts))
        {
            RecordFrameFailure("history", Marshal.GetLastWin32Error());
            return false;
        }
        var packets = new Native.TypeInfo[count];
        bool contactReleased = false;
        for (int index = 0; index < count; index++)
        {
            packets[index] = new Native.TypeInfo { Type = contacts[index].Pointer.Type, Touch = contacts[index] };
            contactReleased |= (contacts[index].Pointer.Flags & Native.PointerFlagUp) != 0;
        }

        callbackFailure = null;
        processingPointer = true;
        try
        {
            Native.Check(Native.ProcessPointerFramesInteractionContext2(context, frameCount, pointerCount, packets));
        }
        finally { processingPointer = false; }
        if (callbackFailure is not null) throw callbackFailure;

        Frames += frameCount;
        LastFrameError = "none";
        Native.SkipPointerFrameMessages(pointerId);
        if (contactReleased || message == PointerUp) EndGesture();
        return true;
    }

    private void RecordFrameFailure(string stage, int error)
    {
        FrameReadFailures++;
        string detail = error == 0 ? "invalid returned count" : $"Win32 {error}: {new Win32Exception(error).Message}";
        LastFrameError = stage + " — " + detail;
        if (FrameReadFailures <= 3) log("Trackpad frame read failed at " + LastFrameError);
    }

    private bool HandleWheel(uint message, nuint wParam)
    {
        if (!Native.GetCurrentInputMessageSource(out var source) ||
            source.DeviceType != Native.TouchpadMessageDevice)
            return false;

        WheelEvents++;
        if (gestureMode == GestureMode.Pinch) return true;
        if (mouseDown && LastInputMode == "pointer-pan") return true;
        if (!(mouseDown ? canContinue() : canStart()))
        {
            ReleaseMouse();
            return false;
        }

        if (!BeginMouse("precision-wheel")) return true;
        short delta = unchecked((short)(wParam >> 16));
        double scale = sensitivity();
        if (message == MouseHorizontalWheel) MoveMouse(delta * scale, 0);
        else MoveMouse(0, -delta * scale);
        wheelReleaseTimer.Stop();
        wheelReleaseTimer.Start();
        return true;
    }

    private void OnOutput(nint client, nint outputPointer)
    {
        try
        {
            var value = Marshal.PtrToStructure<Native.Output>(outputPointer);
            if (value.Id != 1 || (value.Flags & InteractionInertia) != 0) return;
            if ((value.Flags & InteractionBegin) != 0) ResetGesture();
            if ((value.Flags & InteractionCancel) != 0)
            {
                EndGesture();
                return;
            }
            double logScale = GestureClassifier.LogScale(value.Delta.Scale);
            LastScale = value.Delta.Scale;
            if (logScale != 0)
            {
                pinchSpeed.Update(logScale, Stopwatch.GetTimestamp());
                LastPinchSpeedRating = pinchSpeed.Rating;
                PeakPinchSpeedRating = Math.Max(PeakPinchSpeedRating, pinchSpeed.Rating);
                LastPinchSpeedMultiplier = pinchSpeed.Multiplier;
                LastPinchScaleRate = pinchSpeed.SmoothedLogScalePerSecond;
            }
            if (value.Delta.X != 0 || value.Delta.Y != 0 || logScale != 0)
            {
                RouteGesture(value.Delta.X, value.Delta.Y, logScale);
                Updates++;
            }
            if ((value.Flags & InteractionEnd) != 0) EndGesture();
        }
        catch (Exception ex)
        {
            callbackFailure = ex;
            if (!processingPointer) SafeEndGesture();
        }
    }

    private void RouteGesture(double x, double y, double logScale)
    {
        if (gestureMode == GestureMode.Waiting)
        {
            bufferedX += x;
            bufferedY += y;
            bufferedLogScale += logScale;
            gestureMode = GestureClassifier.Decide(bufferedX, bufferedY, bufferedLogScale);
            if (gestureMode == GestureMode.Waiting) return;
            bool panActive = BeginMouse(
                gestureMode == GestureMode.Pinch ? "pointer-pan+pinch" : "pointer-pan");
            if (panActive)
            {
                double initialPanScale = sensitivity();
                MoveMouse(bufferedX * initialPanScale, bufferedY * initialPanScale);
            }
            if (gestureMode == GestureMode.Pinch)
            {
                BeginPinch();
                PinchStarts++;
                SendZoom(bufferedLogScale);
            }
            else
            {
                panObservedLogScale = bufferedLogScale;
                panObservedFrames = 1;
            }
            bufferedX = bufferedY = bufferedLogScale = 0;
            return;
        }

        if (gestureMode == GestureMode.Pinch)
        {
            if (BeginMouse("pointer-pan+pinch"))
            {
                double panScale = sensitivity();
                MoveMouse(x * panScale, y * panScale);
            }
            SendZoom(logScale);
        }
        else
        {
            if (panObservedFrames < GestureClassifier.PanCorrectionFrames)
            {
                panObservedFrames++;
                panObservedLogScale += logScale;
                if (Math.Abs(panObservedLogScale) >= GestureClassifier.PanCorrectionPinchLogThreshold)
                {
                    gestureMode = GestureMode.Pinch;
                    LastInputMode = "pointer-pan+pinch-corrected";
                    BeginPinch();
                    PinchStarts++;
                    PanToPinchCorrections++;
                    SendZoom(panObservedLogScale);
                }
            }
            string panMode = gestureMode == GestureMode.Pinch
                ? "pointer-pan+pinch-corrected" : "pointer-pan";
            if (BeginMouse(panMode))
            {
                double panScale = sensitivity();
                MoveMouse(x * panScale, y * panScale);
            }
        }
    }

    private void SendZoom(double logarithmicScale)
    {
        if (logarithmicScale == 0) return;
        // At ZOOMFACTOR 3, one detent is approximately one 3% scale step.
        wheelRemainder += logarithmicScale * (120.0 / Math.Log(1.03)) *
            zoomDirection() * pinchSpeed.Multiplier;
        int wheelUnits = (int)Math.Truncate(wheelRemainder);
        if (wheelUnits == 0) return;
        wheelRemainder -= wheelUnits;
        Native.SendWheel(wheelUnits);
        ZoomEvents++;
    }

    private void BeginPinch()
    {
        if (pinchActive) return;
        pinchStarted();
        pinchActive = true;
    }

    private void EndPinch()
    {
        if (!pinchActive) return;
        pinchActive = false;
        pinchEnded();
    }

    private bool BeginMouse(string mode)
    {
        if (mouseDown) return true;
        int delay = Math.Clamp(middleDelayMilliseconds(),
            MiddleDelaySettings.Minimum, MiddleDelaySettings.Maximum);
        if (!middleButtonGuard.CanPress(Stopwatch.GetTimestamp(), delay, out int remaining))
        {
            LastInputMode = "middle-delay";
            MiddleDelayRemaining = remaining;
            if (!middleDelayReported)
            {
                MiddlePressBlocks++;
                middleDelayReported = true;
            }
            return false;
        }
        Native.SendMouse(Native.MouseMiddleDown);
        mouseDown = true;
        LastInputMode = mode;
        MiddleDelayRemaining = 0;
        middleDelayReported = false;
        Starts++;
        return true;
    }

    private void MoveMouse(double x, double y)
    {
        var movement = motion.Add(x, y);
        if (movement.X == 0 && movement.Y == 0) return;
        Native.SendMouse(Native.MouseMove | Native.MouseMoveNoCoalesce, movement.X, movement.Y);
        MouseMoves++;
    }

    private void OnWheelRelease(object? sender, EventArgs args)
    {
        wheelReleaseTimer.Stop();
        if (LastInputMode == "precision-wheel") ReleaseMouse();
    }

    private void ReleaseMouse()
    {
        wheelReleaseTimer.Stop();
        if (mouseDown)
        {
            Native.SendMouse(Native.MouseMiddleUp);
            middleButtonGuard.RecordRelease(Stopwatch.GetTimestamp());
        }
        mouseDown = false;
        motion.Reset();
    }

    private void ResetGesture()
    {
        if (mouseDown) ReleaseMouse();
        EndPinch();
        gestureMode = GestureMode.Waiting;
        bufferedX = bufferedY = bufferedLogScale = 0;
        wheelRemainder = 0;
        panObservedLogScale = 0;
        panObservedFrames = 0;
        pinchSpeed.Reset();
        middleDelayReported = false;
        MiddleDelayRemaining = 0;
        LastScale = 1;
    }

    private void EndGesture()
    {
        ReleaseMouse();
        EndPinch();
        gestureMode = GestureMode.Waiting;
        bufferedX = bufferedY = bufferedLogScale = 0;
        wheelRemainder = 0;
        panObservedLogScale = 0;
        panObservedFrames = 0;
        pinchSpeed.Reset();
        middleDelayReported = false;
        MiddleDelayRemaining = 0;
    }

    private void SafeRelease()
    {
        try { ReleaseMouse(); }
        catch (Exception ex) { log("Could not release the virtual middle button: " + ex.Message); }
    }

    private void SafeEndGesture()
    {
        try { EndGesture(); }
        catch (Exception ex) { log("Could not end the virtual navigation gesture: " + ex.Message); }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        SafeEndGesture();
        wheelReleaseTimer.Tick -= OnWheelRelease;
        wheelReleaseTimer.Dispose();
        if (threadRegistered && Native.GetCurrentThreadId() == ThreadId)
            Native.RegisterTouchpadCapableThread(false);
        threadRegistered = false;
        if (hook != 0) { Native.UnhookWindowsHookEx(hook); hook = 0; }
        if (targetSubclassed && Native.IsWindow(targetWindow))
            Native.RemoveWindowSubclass(targetWindow, subclassProcedure, SubclassId);
        targetSubclassed = false;
        targetWindow = 0;
        if (context != 0) { Native.DestroyInteractionContext(context); context = 0; }
        GC.KeepAlive(hookProcedure);
        GC.KeepAlive(subclassProcedure);
        GC.KeepAlive(outputProcedure);
    }
}

