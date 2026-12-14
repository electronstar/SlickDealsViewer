using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SlickdealsViewer.Models;

public sealed class CategoryDefinition
{
    public string Name { get; set; } = "";
    public List<string> Keywords { get; set; } = new();
    public bool Enabled { get; set; } = true;
}

/// <summary>filters.json, kept next to the exe.</summary>
public sealed class FilterConfig
{
    public List<CategoryDefinition> Categories { get; set; } = new();

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "filters.json");
    private static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "filters.default.json");

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // keep "&" readable
    };

    /// <summary>Reads filters.json, creating it from the default first. Throws if it is invalid.</summary>
    public static FilterConfig Load()
    {
        if (!File.Exists(FilePath)) File.Copy(DefaultPath, FilePath);
        return Parse(File.ReadAllText(FilePath));
    }

    public static FilterConfig LoadDefault() => Parse(File.ReadAllText(DefaultPath));

    private static FilterConfig Parse(string json)
    {
        var config = JsonSerializer.Deserialize<FilterConfig>(json, ReadOptions)
            ?? throw new InvalidDataException("File is empty.");

        if (config.Categories is null ||
            config.Categories.Any(c => c is null || string.IsNullOrWhiteSpace(c.Name) || c.Keywords is null))
        {
            throw new InvalidDataException("Each category needs a \"name\" and a \"keywords\" list.");
        }

        return config;
    }

    /// <summary>
    /// Changes one category's "enabled" flag in the file on disk. The file is re-read first, so
    /// edits that have not been reloaded yet survive, and an unparseable file is left untouched.
    /// </summary>
    public static void SaveEnabled(string category, bool enabled)
    {
        var root = JsonNode.Parse(File.ReadAllText(FilePath),
            new JsonNodeOptions { PropertyNameCaseInsensitive = true },
            new JsonDocumentOptions { AllowTrailingCommas = true })
            ?? throw new InvalidDataException("File is empty.");

        foreach (var node in root["categories"]?.AsArray() ?? new JsonArray())
        {
            if (node is JsonObject entry &&
                string.Equals((string?)entry["name"], category, StringComparison.OrdinalIgnoreCase))
            {
                entry["enabled"] = enabled;
            }
        }

        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, root.ToJsonString(WriteOptions));
        File.Move(temp, FilePath, overwrite: true);
    }
}
