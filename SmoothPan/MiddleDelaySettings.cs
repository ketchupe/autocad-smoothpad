using System.Globalization;
using System.IO;

namespace SmoothPan;

internal static class MiddleDelaySettings
{
    internal const int Default = 150;
    internal const int Minimum = 0;
    internal const int Maximum = 1000;
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SmoothPan", "middle-click-delay-ms.txt");

    internal static int Load()
    {
        try { return ParseOrDefault(File.ReadAllText(SettingsPath)); }
        catch (FileNotFoundException) { return Default; }
        catch (DirectoryNotFoundException) { return Default; }
        catch (IOException) { return Default; }
        catch (UnauthorizedAccessException) { return Default; }
    }

    internal static void Save(int value)
    {
        Validate(value);
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, value.ToString(CultureInfo.InvariantCulture));
    }

    internal static int ParseOrDefault(string? text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) &&
        value is >= Minimum and <= Maximum ? value : Default;

    internal static void Validate(int value)
    {
        if (value is < Minimum or > Maximum)
            throw new ArgumentOutOfRangeException(nameof(value));
    }
}
