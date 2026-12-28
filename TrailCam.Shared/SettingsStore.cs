using System.Text.Json;
namespace TrailCam.Shared;

public sealed record AppSettings
{
    public int SchemaVersion { get; init; } = 1;
    public bool DarkMode { get; init; } = true;
    public WindowPlacement? Window { get; init; }
    public WindowPlacement? OrganizerSettingsWindow { get; init; }
    public Ocr.OrganizerPreferences? Organizer { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Editor.EditorPreferences? Editor { get; init; }
}
// WPF units (device-independent pixels). Nullable in older settings files.
public sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool Maximized)
{
    public bool IsValid =>
        double.IsFinite(Left) && Math.Abs(Left) <= 100000 &&
        double.IsFinite(Top) && Math.Abs(Top) <= 100000 &&
        double.IsFinite(Width) && Width is >= 100 and <= 32000 &&
        double.IsFinite(Height) && Height is >= 100 and <= 32000;
}

public sealed record SettingsLoad(AppSettings Settings, string? Warning);

public sealed class SettingsStore(string path)
{
    public string PathName => path;
    public static SettingsStore For(AppKind kind)
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(folder)) throw new IOException("Local application data is unavailable.");
        return new SettingsStore(Path.Combine(folder, "TrailCamSuite",
            kind == AppKind.Organizer ? "TCO" : "TCE", "settings.json"));
    }

    public SettingsLoad Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path));
            if (settings is null || settings.SchemaVersion != 1)
                return new(new(), "Unsupported settings format. Original file retained.");
            return new(settings, null);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        { return new(new(), null); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { return new(new(), "Settings could not be loaded. Original file retained: " + ex.Message); }
    }

    public void Save(AppSettings settings)
    {
        if (settings.SchemaVersion != 1) throw new ArgumentException("Unsupported settings schema.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
            // Keep the preceding file (even if it was invalid) rather than discarding it.
            if (File.Exists(path))
                File.Replace(temporary, path, path + "." + Guid.NewGuid().ToString("N") + ".bak");
            else
                File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
