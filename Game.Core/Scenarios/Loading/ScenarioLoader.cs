using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Game.Scenarios;

public sealed class ScenarioLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public ScenarioData Load(string scenarioFilePath)
    {
        scenarioFilePath = Path.GetFullPath(scenarioFilePath);
        var scenario = ReadJson<ScenarioDefinition>(scenarioFilePath);
        var directory = Path.GetDirectoryName(scenarioFilePath)
            ?? throw new ArgumentException("The scenario file path must include a directory.", nameof(scenarioFilePath));
        var galaxyFile = Path.Combine(directory, scenario.GalaxyFile);
        var galaxy = ReadJson<GalaxyDefinition>(galaxyFile);
        var theme = ReadJson<ThemeDefinition>(Path.Combine(directory, scenario.ThemeFile));
        if (string.IsNullOrWhiteSpace(theme.BoardImage))
        {
            theme.BoardImage = ReadJson<LegacyGalaxyImageReference>(galaxyFile).BackgroundImageFile;
        }

        var data = new ScenarioData
        {
            Scenario = scenario,
            Galaxy = galaxy,
            Players = ReadJson<PlayersDefinition>(Path.Combine(directory, scenario.PlayersFile)),
            Rules = ReadJson<RulesDefinition>(Path.Combine(directory, scenario.RulesFile)),
            Theme = theme,
            Variants = string.IsNullOrWhiteSpace(scenario.VariantsFile)
                ? new VariantCatalogDefinition()
                : ReadJson<VariantCatalogDefinition>(Path.Combine(directory, scenario.VariantsFile))
        };

        var errors = ScenarioValidator.Validate(data);
        if (errors.Count > 0)
        {
            throw new InvalidDataException(
                $"Scenario '{scenario.Id}' is invalid:{System.Environment.NewLine}- {string.Join($"{System.Environment.NewLine}- ", errors)}");
        }

        return data;
    }

    private sealed class LegacyGalaxyImageReference
    {
        public string BackgroundImageFile { get; set; } = string.Empty;
    }

    private static T ReadJson<T>(string filePath) where T : class
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException($"Scenario data file was not found: {filePath}", filePath);
        }

        var json = File.ReadAllText(filePath);
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions)
                ?? throw new InvalidDataException($"Scenario data file is empty: {filePath}");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Scenario data file contains invalid JSON: {filePath}", exception);
        }
    }
}
