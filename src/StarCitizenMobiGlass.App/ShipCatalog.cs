using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StarCitizenMobiGlass.App;

public sealed record ShipDefinition(string Name, string? Image, string? ShieldLayout = null, string? ShieldType = null, string? Kind = null)
{
    /// <summary>The folder Image is read from: the app's own art unless the user's folder supplied it.</summary>
    [JsonIgnore] public string? ImageDirectory { get; init; }
    [JsonIgnore] public string? ImagePath => Image is null ? null : Path.Combine(ImageDirectory ?? ShipCatalog.DirectoryPath, Image);

    public string ResolvedShieldLayout => (ShieldType ?? ShieldLayout)?.ToLowerInvariant() switch
    {
        "bubble" => "bubble",
        "quadrant" => "quadrant",
        _ => "unknown"
    };
}

public static class ShipCatalog
{
    public static string DirectoryPath { get; } = Path.Combine(AppContext.BaseDirectory, "Assets", "Ships");
    private static readonly Lazy<IReadOnlyDictionary<string, ShipDefinition>> Catalog = new(Load);
    public static IReadOnlyDictionary<string, ShipDefinition> Ships => Catalog.Value;

    /// <summary>Extra ships and art kept with the user's settings, so an update never removes them.</summary>
    public static string UserDirectoryPath { get; } = Path.Combine(Path.GetDirectoryName(AppSettingsStore.SettingsPath)!, "Ships");

    private static readonly ConcurrentDictionary<string, ShipDefinition?> Variants = new(StringComparer.OrdinalIgnoreCase);

    public static ShipDefinition? Find(string? classId)
    {
        if (classId == null) return null;
        return Ships.TryGetValue(classId, out var ship) ? ship : Variants.GetOrAdd(classId, FindBaseHull);
    }

    // A variant the catalogue has not met is drawn as its base hull: DRAK_Cutlass_Black_PU_AI is a
    // Cutlass Black. The base must name a maker and a hull, so a bare maker code never matches.
    private static ShipDefinition? FindBaseHull(string classId)
    {
        int maker = classId.IndexOf('_');
        for (int cut = classId.LastIndexOf('_'); cut > maker && maker > 0; cut = classId.LastIndexOf('_', cut - 1))
            if (Ships.TryGetValue(classId[..cut], out var ship)) return ship;
        return null;
    }

    private static IReadOnlyDictionary<string, ShipDefinition> Load() => Load(DirectoryPath, UserDirectoryPath);

    /// <summary>The app's catalogue with the user's laid over it: what a user entry states wins, the rest is kept.</summary>
    internal static IReadOnlyDictionary<string, ShipDefinition> Load(string stockDirectory, string userDirectory)
    {
        var ships = LoadFolder(stockDirectory);
        foreach (var (classId, extra) in LoadFolder(userDirectory))
        {
            ships[classId] = ships.TryGetValue(classId, out var stock)
                ? stock with
                {
                    Name = extra.Name,
                    Image = extra.Image ?? stock.Image,
                    ImageDirectory = extra.Image != null ? extra.ImageDirectory : stock.ImageDirectory,
                    ShieldLayout = extra.ShieldLayout ?? stock.ShieldLayout,
                    ShieldType = extra.ShieldType ?? stock.ShieldType,
                    Kind = extra.Kind ?? stock.Kind,
                }
                : extra;
        }
        return ships;
    }

    private static Dictionary<string, ShipDefinition> LoadFolder(string directory)
    {
        var ships = new Dictionary<string, ShipDefinition>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(directory)) return ships;
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        void Add(string classId, JsonElement element)
        {
            try
            {
                var ship = element.Deserialize<ShipDefinition>(options);
                if (ship == null || string.IsNullOrWhiteSpace(ship.Name) || string.IsNullOrWhiteSpace(classId))
                    throw new JsonException("A class ID and display name are required.");
                if (ship.Image is string image && (Path.GetFileName(image) != image ||
                    image.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    !Path.GetExtension(image).Equals(".png", StringComparison.OrdinalIgnoreCase)))
                    throw new JsonException("Use a PNG filename from the same folder.");
                ships[classId] = ship with { ImageDirectory = directory };
            }
            catch (JsonException ex)
            {
                Trace.TraceWarning("Skipping ship {0}: {1}", classId, ex.Message);
            }
        }

        // Load the central catalog last so an upgrade wins over old stock files.
        foreach (var path in Directory.EnumerateFiles(directory, "*.json")
            .OrderBy(path => string.Equals(Path.GetFileName(path), "ships.json", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                using var json = JsonDocument.Parse(File.ReadAllText(path));
                if (string.Equals(Path.GetFileName(path), "ships.json", StringComparison.OrdinalIgnoreCase))
                {
                    if (json.RootElement.ValueKind != JsonValueKind.Object)
                        throw new JsonException("Expected an object keyed by telemetry class.");
                    foreach (var entry in json.RootElement.EnumerateObject())
                        Add(entry.Name, entry.Value);
                }
                else
                {
                    Add(Path.GetFileNameWithoutExtension(path), json.RootElement);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                Trace.TraceWarning("Skipping ship file {0}: {1}", path, ex.Message);
            }
        }
        return ships;
    }
}
