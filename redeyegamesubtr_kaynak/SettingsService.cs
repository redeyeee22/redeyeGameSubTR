using System.IO;
using System.Text.Json;
using GameSubTR.Models;

namespace GameSubTR.Services;

public sealed class SettingsService
{
    private readonly string _path = Path.Combine(AppContext.BaseDirectory, "settings.json");

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_path))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path)) ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return new();
    }

    public void Save(AppSettings settings) =>
        File.WriteAllText(_path, JsonSerializer.Serialize(settings));
}
