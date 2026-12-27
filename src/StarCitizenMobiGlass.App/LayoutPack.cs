using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace StarCitizenMobiGlass.App;

public sealed record LayoutPack(string Id, string Name, IReadOnlyList<PanelTemplate> Templates)
{
    public PanelTemplate Resolve(string? id) => Templates.FirstOrDefault(t => t.Id == id) ?? Templates[0];
}

public sealed class LayoutCatalog
{
    public static string UserDirectory => Path.Combine(Path.GetDirectoryName(AppSettingsStore.SettingsPath)!, "Templates");
    public List<LayoutPack> Packs { get; } = [];
    public List<string> Warnings { get; } = [];

    public LayoutPack Resolve(string? id) => Packs.FirstOrDefault(p => p.Id == id) ?? Packs[0];

    public static LayoutCatalog Discover() => Discover(Path.Combine(AppContext.BaseDirectory, "Templates"), UserDirectory);

    internal static void ExportDefaultPack()
    {
        var target = Path.Combine(UserDirectory, "default-copy");
        if (Directory.Exists(target)) return;
        var source = Path.Combine(AppContext.BaseDirectory, "Templates", "default");
        var staging = Directory.CreateDirectory(Path.Combine(UserDirectory, ".default-copy-" + Guid.NewGuid().ToString("N")));
        try
        {
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var copy = Path.Combine(staging.FullName, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }
            var manifest = Path.Combine(staging.FullName, "pack.xml");
            var pack = XDocument.Load(manifest);
            pack.Root!.SetAttributeValue("id", "default-copy");
            pack.Root.SetAttributeValue("name", "Default (editable copy)");
            pack.Save(manifest);
            try { Directory.Move(staging.FullName, target); }
            catch (IOException) when (Directory.Exists(target)) { }
        }
        finally
        {
            if (Directory.Exists(staging.FullName)) staging.Delete(recursive: true);
        }
    }

    public static LayoutCatalog Discover(string bundled, string user)
    {
        var catalog = new LayoutCatalog();
        var palette = Path.Combine(bundled, "palettes.xml");
        catalog.Packs.Add(ReadPack(Path.Combine(bundled, "default"), palette));
        catalog.Packs.Add(ReadPack(Path.Combine(bundled, "calibration"), palette));
        try
        {
            if (Directory.Exists(user))
                foreach (var folder in Directory.GetDirectories(user).Order(StringComparer.OrdinalIgnoreCase))
                {
                    if (!File.Exists(Path.Combine(folder, "pack.xml"))) continue;
                    try
                    {
                        var pack = ReadPack(folder, palette);
                        if (catalog.Packs.Any(p => p.Id == pack.Id))
                            throw new InvalidDataException($"Duplicate pack ID '{pack.Id}'.");
                        catalog.Packs.Add(pack);
                    }
                    catch (Exception ex) when (IsPackError(ex))
                    {
                        catalog.Warnings.Add($"{Path.GetFileName(folder)}: {ex.Message}");
                    }
                }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            catalog.Warnings.Add(ex.Message);
        }
        return catalog;
    }

    private static bool IsPackError(Exception ex) => ex is IOException or InvalidDataException or XmlException
        or ArgumentException or UnauthorizedAccessException;

    private static LayoutPack ReadPack(string folder, string palette)
    {
        var root = XElement.Load(Path.Combine(folder, "pack.xml"));
        if (root.Name != "pack" || (string?)root.Attribute("id") is not { Length: > 0 } id ||
            (string?)root.Attribute("name") is not { Length: > 0 } name)
            throw new InvalidDataException("pack.xml requires a pack ID and name.");
        var templates = new List<PanelTemplate>();
        foreach (var entry in root.Elements("template"))
        {
            var file = (string?)entry.Attribute("src") ?? "";
            if (file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                !file.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Template src must name an XML file inside the pack folder.");
            var template = PanelTemplate.Load(Path.Combine(folder, file), palette);
            if (template.DesignWidth <= 0 || template.DesignHeight <= 0 || templates.Any(t => t.Id == template.Id))
                throw new InvalidDataException($"Invalid dimensions or duplicate template ID in {file}.");
            templates.Add(template);
        }
        if (templates.Count == 0) throw new InvalidDataException("A pack needs at least one base template.");
        return new LayoutPack(id, name, templates);
    }
}
