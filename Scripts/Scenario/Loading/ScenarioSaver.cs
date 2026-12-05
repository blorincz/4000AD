using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace Game.Scenarios;

public sealed class ScenarioSaver
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public void Save(string scenarioFilePath, ScenarioData data)
    {
        Save(scenarioFilePath, data, null);
    }

    public void Save(string scenarioFilePath, ScenarioData data, string backgroundImageSourcePath)
    {
        var errors = ScenarioValidator.Validate(data);
        if (errors.Count > 0)
        {
            throw new InvalidDataException(
                $"Scenario '{data.Scenario.Id}' is invalid:{System.Environment.NewLine}- {string.Join($"{System.Environment.NewLine}- ", errors)}");
        }

        var absoluteScenarioPath = ToAbsolutePath(scenarioFilePath);
        var directory = Path.GetDirectoryName(absoluteScenarioPath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new ArgumentException("The scenario file path must include a directory.", nameof(scenarioFilePath));
        }

        Directory.CreateDirectory(directory);

        var fileStem = Path.GetFileNameWithoutExtension(absoluteScenarioPath);
        var definition = new ScenarioDefinition
        {
            SchemaVersion = data.Scenario.SchemaVersion,
            Id = data.Scenario.Id,
            Name = data.Scenario.Name,
            GalaxyFile = $"{fileStem}.galaxy.json",
            PlayersFile = $"{fileStem}.players.json",
            RulesFile = $"{fileStem}.rules.json",
            ThemeFile = $"{fileStem}.theme.json",
            VariantsFile = $"{fileStem}.variants.json"
        };

        var themeToSave = data.Theme;
        var boardImageFile = data.Theme.BoardImage;
        if (backgroundImageSourcePath != null)
        {
            if (!string.IsNullOrWhiteSpace(backgroundImageSourcePath))
            {
                var absoluteImageSourcePath = Path.GetFullPath(backgroundImageSourcePath);
                var imageExtension = Path.GetExtension(absoluteImageSourcePath);
                if (string.IsNullOrWhiteSpace(imageExtension))
                {
                    throw new ArgumentException("The background image file must have an extension.", nameof(backgroundImageSourcePath));
                }

                var imageFileName = $"{fileStem}.board{imageExtension}";
                var absoluteImageTargetPath = Path.Combine(directory, imageFileName);
                if (!string.Equals(absoluteImageSourcePath, absoluteImageTargetPath, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(absoluteImageSourcePath, absoluteImageTargetPath, overwrite: true);
                }

                boardImageFile = imageFileName;
            }
            else
            {
                boardImageFile = string.Empty;
            }

            themeToSave = CopyThemeWithBoardImage(data.Theme, boardImageFile);
        }

        WriteJson(Path.Combine(directory, definition.GalaxyFile), data.Galaxy);
        WriteJson(Path.Combine(directory, definition.PlayersFile), data.Players);
        WriteJson(Path.Combine(directory, definition.RulesFile), data.Rules);
        WriteJson(Path.Combine(directory, definition.ThemeFile), themeToSave);
        WriteJson(Path.Combine(directory, definition.VariantsFile), data.Variants);
        WriteJson(absoluteScenarioPath, definition);
        if (backgroundImageSourcePath != null)
        {
            data.Theme.BoardImage = boardImageFile;
        }
    }

    public ScenarioDefinition SaveVariants(string scenarioFilePath, ScenarioData data)
    {
        var errors = ScenarioValidator.Validate(data);
        if (errors.Count > 0)
        {
            throw new InvalidDataException(
                $"Scenario '{data.Scenario.Id}' is invalid:{System.Environment.NewLine}- {string.Join($"{System.Environment.NewLine}- ", errors)}");
        }

        var absoluteScenarioPath = ToAbsolutePath(scenarioFilePath);
        var directory = Path.GetDirectoryName(absoluteScenarioPath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new ArgumentException("The scenario file path must include a directory.", nameof(scenarioFilePath));
        }

        Directory.CreateDirectory(directory);
        var variantsFile = $"{Path.GetFileNameWithoutExtension(absoluteScenarioPath)}.variants.json";
        var scenario = new ScenarioDefinition
        {
            SchemaVersion = data.Scenario.SchemaVersion,
            Id = data.Scenario.Id,
            Name = data.Scenario.Name,
            GalaxyFile = data.Scenario.GalaxyFile,
            PlayersFile = data.Scenario.PlayersFile,
            RulesFile = data.Scenario.RulesFile,
            ThemeFile = data.Scenario.ThemeFile,
            VariantsFile = variantsFile
        };

        WriteJson(Path.Combine(directory, variantsFile), data.Variants);
        WriteJson(absoluteScenarioPath, scenario);
        return scenario;
    }

    private static string ToAbsolutePath(string path)
    {
        if (path.StartsWith("res://", StringComparison.Ordinal)
            || path.StartsWith("user://", StringComparison.Ordinal))
        {
            return ProjectSettings.GlobalizePath(path);
        }

        return Path.GetFullPath(path);
    }

    private static void WriteJson<T>(string path, T data)
    {
        File.WriteAllText(path, JsonSerializer.Serialize(data, JsonOptions));
    }

    private static ThemeDefinition CopyThemeWithBoardImage(
        ThemeDefinition theme,
        string boardImageFile)
    {
        return new ThemeDefinition
        {
            BoardImage = boardImageFile,
            FleetImage = theme.FleetImage,
            Colors = theme.Colors,
            Audio = theme.Audio
        };
    }
}
