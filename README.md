# SmoothPan Adaptive for AutoCAD 2027

Two-finger pan and adaptive pinch zoom for Windows x64 precision touchpads. Version 0.8.1 targets AutoCAD 2027 (R26.0) only. The SP8 commands remain compatible with v0.8.

## Install

Close AutoCAD and run SmoothPan-2027-0.8.1-Setup.exe. Confirm the per-user installation. No administrator privileges are required. This build is unsigned. Verify the SHA-256 against the release checksums before running. Setup can also be tested with --self-test in a temporary directory.

Alternatively, extract the manual ZIP and copy SmoothPan2027.bundle to %APPDATA%\Autodesk\ApplicationPlugins. Keep only one 2027 copy. Leave the 2025 bundle in place.

Launch AutoCAD 2027, open a drawing and run SP8STATUS. The version should read 0.8.1. Use SP8OFF to disable gestures for the session and SP8ON to resume. SP8PANSPEED adjusts pan sensitivity, SP8ZOOMFACTOR sets normal zoom, and SP8MIDDLEDELAY sets the minimum time between release and re-press (0–1000 ms). Existing settings are preserved.

## Verify rapid pans

1. Zoom into a small off-center feature. Perform repeated short pans from nearly the same position, lifting both fingers between strokes.
2. Run SP8STATUS. The prevented double-clicks count tracks tagged WM_MBUTTONDBLCLK messages converted to WM_MBUTTONDOWN on the AutoCAD UI thread. The original release is preserved.
3. Verify intentional physical middle-button double-clicks still zoom to extents. Check slow and fast pinch, ordinary wheel zoom and switching drawings.
4. If the view jumps, report the counter before and after, delay setting, AutoCAD build and gesture. A zero count can mean another input path caused the jump. Avoid sharing confidential drawing data.

The filter relies on the SmoothPan SendInput marker surviving Windows message delivery. It cannot intercept zoom commands generated independently by a driver or AutoCAD. Live hardware verification is pending.

## Uninstall or roll back

Close AutoCAD. Move SmoothPan2027.bundle out of ApplicationPlugins. To restore a previous setup, rename the backup directory shown by the installer to SmoothPan2027.bundle. Settings in %APPDATA%\SmoothPan are shared with earlier versions.

## Build

On Windows x64 with the .NET 10 SDK, .NET Framework 4.8 and AutoCAD 2027 installed, run .\build.ps1 in PowerShell. For a custom installation use .\build.ps1 -AutoCADPath 'D:\Autodesk\AutoCAD 2027'. Outputs appear in dist. The installer embeds only the plugin and manifest. Autodesk assemblies are referenced locally and excluded from distribution.

The Windows CI job exercises the input code without AutoCAD. Run a full local build and hardware checks before publishing a stable release.
