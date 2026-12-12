using System.Diagnostics;
using System.Globalization;
using System.IO;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

[assembly: ExtensionApplication(typeof(SmoothPan.Plugin))]
[assembly: CommandClass(typeof(SmoothPan.Plugin))]

namespace SmoothPan;

public sealed class Plugin : IExtensionApplication
{
    private static TouchpadInput? input;
    private static Document? attachedDocument;
    private static bool enabled;
    private static double sensitivity = 1;
    private static long nextRefresh;
    private static string lastError = "None";
    private static double totalUpdateMs, maxUpdateMs;
    private static long viewUpdates;
    private static string lastGate = "not checked";
    private static object? previousMiddleButtonPan;
    private static bool navigationSettingsSaved;
    private static bool pinchZoomFactorActive;
    private static int zoomWheelDirection = 1;
    private static int normalZoomFactor = ZoomFactorSettings.Default;
    private static int middleDelay = MiddleDelaySettings.Default;
    private static readonly string LogPath = Path.Combine(
        Path.GetDirectoryName(typeof(Plugin).Assembly.Location)!, "SmoothPan.PanZoomAdaptive08.log");

    public void Initialize()
    {
        AcApp.Idle += OnIdle;
        AcApp.DocumentManager.DocumentToBeDeactivated += OnDocumentLeaving;
        normalZoomFactor = ZoomFactorSettings.Load();
        middleDelay = MiddleDelaySettings.Load();
        enabled = true;
        Log("Loaded SmoothPan adaptive Pan+Zoom 0.8.1 for AutoCAD 2027; automatic enable requested. " + Environment.OSVersion);
        Write($"SmoothPan 0.8.1 loaded and will enable automatically. Middle-click guard={middleDelay} ms. SP8OFF turns it off; SP8ON turns it back on; SP8STATUS shows diagnostics.");
    }

    public void Terminate()
    {
        AcApp.Idle -= OnIdle;
        AcApp.DocumentManager.DocumentToBeDeactivated -= OnDocumentLeaving;
        Stop();
    }

    [CommandMethod("SP8ON")]
    public void Enable()
    {
        enabled = true;
        try
        {
            EnsureNavigationSettings();
            Attach();
            Write(input is null ? "Open a drawing and run SP8ON again." :
                 $"Two-finger navigation enabled. Normal ZOOMFACTOR={normalZoomFactor}; middle-click guard={middleDelay} ms. SP8OFF turns it off.");
        }
        catch (System.Exception ex) { Stop(); Report(ex.Message); Write(ex.Message); }
    }

    [CommandMethod("SP8OFF", CommandFlags.Transparent)]
    public void Disable() { Stop(); Write("SmoothPan off. Native AutoCAD navigation restored."); }

    [CommandMethod("SP8STATUS", CommandFlags.Transparent)]
    public void Status()
    {
        string state = $"SmoothPan 0.8.1 | enabled={enabled} | attached={input is not null}" +
            $" | active={input?.Active ?? false} | mode={input?.LastInputMode ?? "none"}" +
            $" | queue messages={input?.QueueMessages ?? 0} | target={input?.TargetDescription ?? "none"}" +
            $" | pointer messages={input?.PointerMessages ?? 0} | frames={input?.Frames ?? 0}" +
            $" | frame failures={input?.FrameReadFailures ?? 0} | frame error={input?.LastFrameError ?? "none"}" +
            $" | gesture updates={input?.Updates ?? 0} | wheel events={input?.WheelEvents ?? 0}" +
            $" | pan starts={input?.Starts ?? 0} | mouse moves={input?.MouseMoves ?? 0}" +
            $" | middle guard={middleDelay} ms | prevented double-clicks={input?.PanDoubleClicks ?? 0} | blocked presses={input?.MiddlePressBlocks ?? 0}" +
            $" | guard remaining={input?.MiddleDelayRemaining ?? 0} ms" +
            $" | pinch starts={input?.PinchStarts ?? 0} | zoom events={input?.ZoomEvents ?? 0}" +
            $" | pan-to-pinch corrections={input?.PanToPinchCorrections ?? 0}" +
            $" | pinch active={input?.PinchActive ?? false} | zoomfactor limited={pinchZoomFactorActive}" +
            $" | last pinch speed={input?.LastPinchSpeedRating ?? 1}/9" +
            $" | peak pinch speed={input?.PeakPinchSpeedRating ?? 1}/9" +
            $" | last zoom rate={(input?.LastPinchSpeedMultiplier ?? .25):F2}x" +
            $" | last scale rate={(input?.LastPinchScaleRate ?? 0):F3}/s | normal zoomfactor={normalZoomFactor}" +
            $" | last scale={(input?.LastScale ?? 1):F4} | gate={lastGate}" +
            $" | view updates={viewUpdates} | average update={(viewUpdates == 0 ? 0 : totalUpdateMs / viewUpdates):F2} ms" +
            $" | max={maxUpdateMs:F2} ms | sensitivity={sensitivity:F2} | last error={lastError}";
        Write(state + "\nLog: " + LogPath);
        Log(state);
    }

    [CommandMethod("SP8PANSPEED")]
    public void Speed()
    {
        var editor = AcApp.DocumentManager.MdiActiveDocument.Editor;
        var options = new PromptDoubleOptions("\nPan sensitivity (0.1 to 5): ")
            { DefaultValue = sensitivity, UseDefaultValue = true, AllowNegative = false, AllowZero = false };
        var result = editor.GetDouble(options);
        if (result.Status == PromptStatus.OK && result.Value >= 0.1 && result.Value <= 5)
        { sensitivity = result.Value; Write($"Pan sensitivity: {sensitivity:F2}"); }
    }

    [CommandMethod("SP8ZOOMFACTOR")]
    public void ZoomFactor()
    {
        var editor = AcApp.DocumentManager.MdiActiveDocument.Editor;
        var options = new PromptIntegerOptions("\nNormal mouse ZOOMFACTOR (3 to 100): ")
        {
            DefaultValue = normalZoomFactor,
            UseDefaultValue = true,
            LowerLimit = ZoomFactorSettings.Minimum,
            UpperLimit = ZoomFactorSettings.Maximum
        };
        var result = editor.GetInteger(options);
        if (result.Status != PromptStatus.OK) return;

        normalZoomFactor = result.Value;
        if (!pinchZoomFactorActive)
            AcApp.SetSystemVariable("ZOOMFACTOR", normalZoomFactor);
        try { ZoomFactorSettings.Save(normalZoomFactor); }
        catch (System.Exception ex) { Log("Could not save normal ZOOMFACTOR: " + ex.Message); }
        Write($"Normal mouse ZOOMFACTOR={normalZoomFactor}. Confirmed pinches temporarily use 3.");
    }

    [CommandMethod("SP8MIDDLEDELAY")]
    public void MiddleDelay()
    {
        var editor = AcApp.DocumentManager.MdiActiveDocument.Editor;
        var options = new PromptIntegerOptions(
            "\nMinimum gap between virtual middle-button presses in milliseconds (0 to 1000): ")
        {
            DefaultValue = middleDelay,
            UseDefaultValue = true,
            LowerLimit = MiddleDelaySettings.Minimum,
            UpperLimit = MiddleDelaySettings.Maximum
        };
        var result = editor.GetInteger(options);
        if (result.Status != PromptStatus.OK) return;

        middleDelay = result.Value;
        try { MiddleDelaySettings.Save(middleDelay); }
        catch (System.Exception ex) { Log("Could not save middle-button delay: " + ex.Message); }
        Write(middleDelay == 0
            ? "Virtual middle-button press guard disabled."
            : $"Minimum virtual middle-button press gap={middleDelay} ms.");
    }

    private static void OnDocumentLeaving(object sender, DocumentCollectionEventArgs args) => Detach();
    private static void OnIdle(object? sender, EventArgs args)
    {
        if (!enabled || Environment.TickCount64 < nextRefresh) return;
        nextRefresh = Environment.TickCount64 + 250;
        try
        {
            EnsureNavigationSettings();
            Attach();
        }
        catch (System.Exception ex)
        {
            Detach();
            Report("Automatic attach will retry: " + ex.Message);
            nextRefresh = Environment.TickCount64 + 1000;
        }
    }

    private static void Attach()
    {
        var document = AcApp.DocumentManager.MdiActiveDocument;
        if (document is null) { Detach(); return; }
        if (attachedDocument == document && input is not null && Native.IsWindow(input.Window)) return;
        Detach();
        nint root = document.Window.Handle;
        nint canvas = FindCanvas(root);
        if (canvas == 0) throw new InvalidOperationException("Drawing canvas not found. See SmoothPan.PanZoomAdaptive08.log for window diagnostics.");
        attachedDocument = document;
        input = new TouchpadInput(canvas, CanStartPan, CanContinuePan, () => sensitivity,
            () => zoomWheelDirection, () => middleDelay, BeginPinchZoom, EndPinchZoom, Log);
        Log($"Attached input thread {input.ThreadId} for canvas 0x{canvas:X}, class={Native.ClassName(canvas)}");
    }

    private static nint FindCanvas(nint root)
    {
        nint selected = 0;
        long largest = 0;
        void Inspect(nint window)
        {
            string name = Native.ClassName(window);
            Native.GetClientRect(window, out var rect);
            long area = (long)(rect.Right - rect.Left) * (rect.Bottom - rect.Top);
            Log($"Window 0x{window:X} {name} {rect.Right}x{rect.Bottom}");
            // MFC drawing view, excluding the document frame and its toolbars.
            if ((name == "ACADDM_CHILD_DXGI_FLIP_MODE_VIEW_CLASS" ||
                 name.StartsWith("AfxFrameOrView", StringComparison.Ordinal)) &&
                Native.IsWindowVisible(window) && area > largest)
            { largest = area; selected = window; }
        }
        Inspect(root);
        Native.EnumChildWindows(root, (window, _) => { Inspect(window); return true; }, 0);
        return selected;
    }

    private static bool CanStartPan()
    {
        var document = AcApp.DocumentManager.MdiActiveDocument;
        if (!enabled || input is null || document != attachedDocument || document is null)
        { lastGate = "no active attached drawing"; return false; }
        nint foreground = Native.GetForegroundWindow();
        Native.GetWindowThreadProcessId(foreground, out uint foregroundProcess);
        if (foregroundProcess != (uint)Environment.ProcessId)
        { lastGate = "AutoCAD is not foreground"; return false; }
        if (!Native.GetCursorPos(out var point) || !Native.GetWindowRect(input.Window, out var bounds) ||
            point.X < bounds.Left || point.X >= bounds.Right || point.Y < bounds.Top || point.Y >= bounds.Bottom)
        { lastGate = "cursor is outside drawing viewport"; return false; }
        if (Convert.ToInt32(AcApp.GetSystemVariable("TILEMODE")) != 1)
        { lastGate = "paper space is not supported yet"; return false; }
        using var view = document.Editor.GetCurrentView();
        if (view.PerspectiveEnabled)
        { lastGate = "perspective view is not supported yet"; return false; }
        lastGate = "ready";
        return true;
    }

    private static bool CanContinuePan()
    {
        var document = AcApp.DocumentManager.MdiActiveDocument;
        if (!enabled || input is null || document != attachedDocument || document is null || !Native.IsWindow(input.Window))
            return false;
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint foregroundProcess);
        return foregroundProcess == (uint)Environment.ProcessId;
    }

    private static void ApplyPan(double dx, double dy)
    {
        var editor = attachedDocument!.Editor;
        using var view = editor.GetCurrentView();
        var pixels = (Point2d)AcApp.GetSystemVariable("SCREENSIZE");
        var center = PanMath.MoveCenter(view.CenterPoint.X, view.CenterPoint.Y,
            dx, dy, view.Width, view.Height, pixels.X, pixels.Y, sensitivity);
        view.CenterPoint = new Point2d(center.X, center.Y);
        var stopwatch = Stopwatch.StartNew();
        editor.SetCurrentView(view);
        stopwatch.Stop();
        viewUpdates++;
        totalUpdateMs += stopwatch.Elapsed.TotalMilliseconds;
        maxUpdateMs = Math.Max(maxUpdateMs, stopwatch.Elapsed.TotalMilliseconds);
    }

    private static void Detach()
    {
        input?.Dispose();
        input = null;
        attachedDocument = null;
    }
    private static void Stop()
    {
        enabled = false;
        Detach();
        RestoreNavigationSettings();
    }

    private static void EnsureNavigationSettings()
    {
        if (navigationSettingsSaved) return;
        previousMiddleButtonPan = AcApp.GetSystemVariable("MBUTTONPAN");
        zoomWheelDirection = Convert.ToInt32(AcApp.GetSystemVariable("ZOOMWHEEL")) == 0 ? 1 : -1;
        navigationSettingsSaved = true;
        if (Convert.ToInt32(previousMiddleButtonPan) != 1)
            AcApp.SetSystemVariable("MBUTTONPAN", 1);
        if (Convert.ToInt32(AcApp.GetSystemVariable("ZOOMFACTOR")) != normalZoomFactor)
            AcApp.SetSystemVariable("ZOOMFACTOR", normalZoomFactor);
    }

    private static void BeginPinchZoom()
    {
        if (pinchZoomFactorActive) return;
        zoomWheelDirection = Convert.ToInt32(AcApp.GetSystemVariable("ZOOMWHEEL")) == 0 ? 1 : -1;
        if (Convert.ToInt32(AcApp.GetSystemVariable("ZOOMFACTOR")) != 3)
            AcApp.SetSystemVariable("ZOOMFACTOR", 3);
        pinchZoomFactorActive = true;
    }

    private static void EndPinchZoom()
    {
        if (!pinchZoomFactorActive) return;
        try
        {
            AcApp.SetSystemVariable("ZOOMFACTOR", normalZoomFactor);
        }
        catch (System.Exception ex) { Log("Could not restore ZOOMFACTOR after pinch: " + ex.Message); }
        finally
        {
            pinchZoomFactorActive = false;
        }
    }

    private static void RestoreNavigationSettings()
    {
        EndPinchZoom();
        if (!navigationSettingsSaved) return;
        try
        {
            if (previousMiddleButtonPan is not null)
                AcApp.SetSystemVariable("MBUTTONPAN", previousMiddleButtonPan);
        }
        catch (System.Exception ex) { Log("Could not restore navigation settings: " + ex.Message); }
        finally
        {
            previousMiddleButtonPan = null;
            navigationSettingsSaved = false;
        }
    }
    private static void Write(string message) => AcApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage("\n" + message + "\n");
    private static void Report(string error) { lastError = error; Log(error); }
    private static void Log(string message)
    {
        try { File.AppendAllText(LogPath, DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture) + " " + message + Environment.NewLine); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [CommandMethod("SP8TEST")]
    public void Smoke()
    {
        Stop();
        var document = AcApp.DocumentManager.MdiActiveDocument;
        var editor = document.Editor;
        using var original = editor.GetCurrentView();
        try
        {
            attachedDocument = document;
            ApplyPan(20.25, -12.5);
            using var moved = editor.GetCurrentView();
            if ((moved.CenterPoint - original.CenterPoint).Length < 1e-10)
                throw new InvalidOperationException("View did not move.");
            if (Math.Abs(moved.Width - original.Width) > 1e-8 || Math.Abs(moved.Height - original.Height) > 1e-8)
                throw new InvalidOperationException("Pan unexpectedly changed zoom.");
            Log("SMOKE PASS: direct view translation changed center and preserved zoom.");
            Write("Direct view translation test passed.");
        }
        catch (System.Exception ex) { Report("SMOKE FAIL: " + ex); }
        finally { editor.SetCurrentView(original); attachedDocument = null; }
        Enable();
        Status();
    }
}

