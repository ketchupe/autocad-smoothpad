using System.Runtime.InteropServices;
using SmoothPan;

int passed = 0;
void Check(bool result, string name)
{
    if (!result) throw new Exception("FAIL: " + name);
    Console.WriteLine("PASS: " + name); passed++;
}
Check(Marshal.SizeOf<Native.PointerInfo>() == 96, "x64 POINTER_INFO ABI");
Check(Marshal.SizeOf<Native.TouchInfo>() == 144, "x64 POINTER_TOUCH_INFO ABI");
Check(Marshal.SizeOf<Native.TypeInfo>() == 152, "x64 POINTER_TYPE_INFO ABI");
Check(Marshal.SizeOf<Native.Output>() == 80, "interaction output ABI");
Check(Marshal.SizeOf<Native.Message>() == 48, "x64 MSG ABI");
Check(Marshal.SizeOf<Native.MouseInput>() == 32, "x64 MOUSEINPUT ABI");
Check(Marshal.SizeOf<Native.Input>() == 40, "x64 INPUT ABI");
uint probeFrames = 0, probePointers = 0;
_ = Native.GetPointerFrameTouchpadInfoHistory(0, ref probeFrames, ref probePointers, null);
Check(true, "touchpad frame-history entry point resolves");
_ = Native.GetCurrentInputMessageSource(out _);
Check(true, "input-message source entry point resolves");
var a = PanMath.MoveCenter(0, 0, 0.25, -0.5, 200, 100, 2000, 1000, 1);
Check(Math.Abs(a.X + .025) < 1e-12 && Math.Abs(a.Y + .05) < 1e-12, "subpixel diagonal movement retained");
var b = PanMath.MoveCenter(a.X, a.Y, -.25, .5, 200, 100, 2000, 1000, 1);
Check(Math.Abs(b.X) < 1e-12 && Math.Abs(b.Y) < 1e-12, "reverse gesture returns to origin");
var c = PanMath.MoveCenter(0, 0, .5, -1, 200, 100, 4000, 2000, 1);
Check(c == a, "display scaling preserves physical movement");
bool rejected = false;
try { PanMath.MoveCenter(0, 0, double.NaN, 0, 100, 100, 1000, 1000, 1); }
catch (ArgumentOutOfRangeException) { rejected = true; }
Check(rejected, "invalid input rejected");
var accumulator = new SubpixelMotion();
Check(accumulator.Add(.25, -.25) == (0, 0), "subpixel mouse movement waits without loss");
Check(accumulator.Add(.75, -.75) == (1, -1), "subpixel mouse movement accumulates diagonally");
accumulator.Reset();
Check(accumulator.Add(-1.2, 1.2) == (-1, 1), "signed mouse movement truncates symmetrically");
Check(GestureClassifier.Decide(.1, .1, .001) == GestureMode.Waiting,
    "tiny two-finger jitter remains undecided");
Check(GestureClassifier.Decide(1, .2, .002) == GestureMode.Pan,
    "ordinary centroid movement defaults to pan");
Check(GestureClassifier.Decide(.1, .1, Math.Log(1.01)) == GestureMode.Pinch,
    "clear outward scale change detects pinch");
Check(GestureClassifier.Decide(.1, .1, Math.Log(.99)) == GestureMode.Pinch,
    "clear inward scale change detects pinch");
Check(GestureClassifier.Decide(2, 2, Math.Log(1.01)) == GestureMode.Pinch,
    "clear pinch evidence wins while pan remains active");
Check(Math.Abs(GestureClassifier.LogScale(1.03f) - Math.Log(1.03)) < 1e-6,
    "pinch scale converts to additive logarithmic motion");
Check(GestureClassifier.LogScale(0) == 0 && GestureClassifier.LogScale(float.NaN) == 0,
    "invalid interaction scale is ignored");
bool classifierRejected = false;
try { GestureClassifier.Decide(double.NaN, 0, 0); }
catch (ArgumentOutOfRangeException) { classifierRejected = true; }
Check(classifierRejected, "invalid classifier input rejected");
double[] speedRates = [.05, .18, .30, .42, .54, .66, .78, .90, 1.20];
for (int rating = 1; rating <= 9; rating++)
    Check(PinchSpeedMeter.RatingFromRate(speedRates[rating - 1]) == rating,
        $"pinch speed rate maps to rating {rating}/9");
double[] expectedMultipliers = [.25, .5, .5, .75, .75, .75, 1, 1, 1.5];
for (int rating = 1; rating <= 9; rating++)
    Check(PinchSpeedMeter.MultiplierForRating(rating) == expectedMultipliers[rating - 1],
        $"pinch rating {rating}/9 uses {expectedMultipliers[rating - 1]:F2}x zoom rate");
var speedMeter = new PinchSpeedMeter(1000);
speedMeter.Update(.0065, 1000);
Check(speedMeter.Rating == 7 && speedMeter.Multiplier == 1,
    "clear reference pinch starts in the current-speed band");
for (long tick = 1008; tick <= 1080; tick += 8) speedMeter.Update(.012, tick);
Check(speedMeter.Rating == 9 && speedMeter.Multiplier == 1.5,
    "sustained fast pinch promotes to super-high rate");
speedMeter.Reset();
Check(speedMeter.Rating == 1 && speedMeter.Multiplier == .25,
    "new gesture resets adaptive speed state");
Check(ZoomFactorSettings.ParseOrDefault(null) == 30 &&
      ZoomFactorSettings.ParseOrDefault("invalid") == 30,
    "normal zoom factor defaults to 30");
Check(ZoomFactorSettings.ParseOrDefault("3") == 3 &&
      ZoomFactorSettings.ParseOrDefault("100") == 100,
    "normal zoom factor accepts AutoCAD limits");
Check(ZoomFactorSettings.ParseOrDefault("2") == 30 &&
      ZoomFactorSettings.ParseOrDefault("101") == 30,
    "out-of-range normal zoom factors return to default");
Check(MiddleDelaySettings.ParseOrDefault(null) == 150 &&
      MiddleDelaySettings.ParseOrDefault("invalid") == 150,
    "middle-button guard defaults to 150 milliseconds");
Check(MiddleDelaySettings.ParseOrDefault("0") == 0 &&
      MiddleDelaySettings.ParseOrDefault("1000") == 1000,
    "middle-button guard accepts configurable limits");
Check(MiddleDelaySettings.ParseOrDefault("-1") == 150 &&
      MiddleDelaySettings.ParseOrDefault("1001") == 150,
    "out-of-range middle-button delays return to default");
var middleGuard = new MiddleButtonGuard(1000);
Check(middleGuard.CanPress(1000, 150, out int remaining) && remaining == 0,
    "first virtual middle-button press is immediate");
middleGuard.RecordRelease(1000);
Check(!middleGuard.CanPress(1100, 150, out remaining) && remaining == 50,
    "rapid virtual middle-button repress is blocked");
Check(!middleGuard.CanPress(1149, 150, out remaining) && remaining == 1,
    "middle-button guard reports remaining milliseconds");
Check(middleGuard.CanPress(1150, 150, out remaining) && remaining == 0,
    "virtual middle-button repress resumes at configured delay");
middleGuard.RecordRelease(2000);
Check(middleGuard.CanPress(2000, 0, out remaining),
    "zero milliseconds disables the middle-button guard");
var ptr = Marshal.AllocHGlobal(Marshal.SizeOf<Native.Message>());
try
{
    foreach (var (id, marker, expected) in new (uint, nuint, uint)[] {
        (0x209, Native.InjectedMarker, 0x207), (0x209, 0, 0x209),
        (0x209, 123, 0x209), (0x207, Native.InjectedMarker, 0x207),
        (0x208, Native.InjectedMarker, 0x208), (0x203, Native.InjectedMarker, 0x203),
        (0x20A, Native.InjectedMarker, 0x20A) })
    {
        var msg = new Native.Message { Window = 42, Id = id, WParam = 16, LParam = 123456 };
        Marshal.StructureToPtr(msg, ptr, false);
        bool changed = TouchpadInput.NormalizePanPress(ptr, id, marker);
        msg.Id = expected;
        Check(changed == (id != expected) && msg.Equals(Marshal.PtrToStructure<Native.Message>(ptr)),
            $"pan filter {id:X} marker {marker:X} -> {expected:X}");
    }
}
finally { Marshal.FreeHGlobal(ptr); }
using var form = new System.Windows.Forms.Form();
_ = form.Handle;
for (int i = 0; i < 3; i++)
{
    using var input = new TouchpadInput(form.Handle, () => true, () => true,
        () => 1, () => 1, () => 150, () => { }, () => { }, Console.WriteLine);
}
Check(true, "thread gesture registration, hook, and cleanup (three cycles)");
Native.Check(Native.CreateInteractionContext(out nint context));
try
{
    int result = Native.ProcessPointerFramesInteractionContext2(context, 0, 0, []);
    Check(result < 0, "documented frame-processing ordinal resolves and rejects invalid frames");
}
finally { Native.DestroyInteractionContext(context); }
Console.WriteLine($"{passed} checks passed. Physical trackpad and AutoCAD rendering require live testing.");

