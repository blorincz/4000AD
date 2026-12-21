using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Game.Engine;
using Game.Scenarios;
using Godot;

public partial class MainMenu : Control
{
    private const string ScenarioResourcePath = "res://Data/Scenarios/Classic4000AD/scenario.json";
    private Label _statusLabel;
    private OptionButton _variantSelector;
    private OptionButton _playerCountSelector;
    private CheckBox _undeclaredWarpDestinationsToggle;
    private CheckBox _diceBattleResolutionToggle;
    private CheckBox _rerollTiedBattleDiceToggle;
    private CheckBox _battleDiceModifiersToggle;
    private VBoxContainer _playerRows;
    private OptionButton _replaySelector;
    private Button _newGameButton;
    private Button _watchReplayButton;
    private ScenarioData _scenarioData;
    private readonly List<GameVariantDefinition> _variants = [];
    private readonly List<int> _playerCounts = [];
    private readonly List<(OptionButton Control, OptionButton Strategy)> _seatRows = [];
    private readonly List<string> _replayPaths = [];

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var background = new ColorRect
        {
            Color = new Color("#101827"),
            MouseFilter = MouseFilterEnum.Ignore
        };
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(background);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var menu = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(560, 0),
            Alignment = BoxContainer.AlignmentMode.Center
        };
        menu.AddThemeConstantOverride("separation", 10);
        center.AddChild(menu);

        var title = new Label
        {
            Text = "4000 A.D.",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 40);
        menu.AddChild(title);

        var subtitle = new Label
        {
            Text = "An Interstellar Conflict Game",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        subtitle.AddThemeFontSizeOverride("font_size", 18);
        menu.AddChild(subtitle);
        menu.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        _variantSelector = AddSelectorRow(menu, "Game variant");
        _variantSelector.ItemSelected += index => PopulatePlayerCounts((int)index);
        _playerCountSelector = AddSelectorRow(menu, "Number of players");
        _playerCountSelector.ItemSelected += _ => RebuildSeatRows();
        _playerRows = new VBoxContainer();
        _playerRows.AddThemeConstantOverride("separation", 4);
        menu.AddChild(_playerRows);

        _undeclaredWarpDestinationsToggle = new CheckBox
        {
            Text = "Undeclared warp destinations",
            ButtonPressed = true,
            TooltipText = "Choose a destination when a journey emerges, or continue through hyperspace. " +
                          "A journey must emerge when it reaches hyperspace level 7."
        };
        menu.AddChild(_undeclaredWarpDestinationsToggle);

        _diceBattleResolutionToggle = new CheckBox
        {
            Text = "Dice battle rounds",
            TooltipText = "Resolve combat one ship at a time with d6 rolls and attacker decisions between rounds."
        };
        menu.AddChild(_diceBattleResolutionToggle);

        _battleDiceModifiersToggle = new CheckBox
        {
            Text = "Battle dice force-ratio modifiers",
            Disabled = true,
            TooltipText = "At 2x ship count, attackers get +1; at 3x, +2; up to +5 at 6x or greater."
        };
        menu.AddChild(_battleDiceModifiersToggle);

        _rerollTiedBattleDiceToggle = new CheckBox
        {
            Text = "Reroll tied battle dice",
            Disabled = true,
            TooltipText = "Immediately reroll tied d6 pairs until they are no longer tied. Requires Dice battle rounds."
        };
        menu.AddChild(_rerollTiedBattleDiceToggle);
        _diceBattleResolutionToggle.Toggled += enabled =>
        {
            _rerollTiedBattleDiceToggle.Disabled = !enabled;
            _battleDiceModifiersToggle.Disabled = !enabled;
        };

        _newGameButton = CreateMenuButton("New Game");
        _newGameButton.Pressed += StartNewGame;
        menu.AddChild(_newGameButton);

        var replayRow = new HBoxContainer();
        replayRow.AddThemeConstantOverride("separation", 8);
        menu.AddChild(replayRow);
        replayRow.AddChild(new Label
        {
            Text = "Saved replay",
            VerticalAlignment = VerticalAlignment.Center
        });
        _replaySelector = new OptionButton
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 40)
        };
        replayRow.AddChild(_replaySelector);
        _watchReplayButton = new Button
        {
            Text = "Watch",
            CustomMinimumSize = new Vector2(90, 40),
            Disabled = true
        };
        _watchReplayButton.Pressed += WatchSelectedReplay;
        replayRow.AddChild(_watchReplayButton);

        var editorButton = CreateMenuButton("Scenario Editor");
        editorButton.Pressed += OpenScenarioEditor;
        menu.AddChild(editorButton);

        var quitButton = CreateMenuButton("Quit");
        quitButton.Pressed += () => GetTree().Quit();
        menu.AddChild(quitButton);

        _statusLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.Word
        };
        _statusLabel.CustomMinimumSize = new Vector2(560, 40);
        menu.AddChild(_statusLabel);

        LoadScenarioOptions();
        RefreshReplayList();
    }

    private static OptionButton AddSelectorRow(VBoxContainer parent, string label)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        parent.AddChild(row);
        row.AddChild(new Label
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
            CustomMinimumSize = new Vector2(170, 36)
        });
        var selector = new OptionButton
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 40)
        };
        row.AddChild(selector);
        return selector;
    }

    private static Button CreateMenuButton(string text)
    {
        return new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 42),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
    }

    private void LoadScenarioOptions()
    {
        try
        {
            _scenarioData = new ScenarioLoader().Load(
                ProjectSettings.GlobalizePath(ScenarioResourcePath));
            _variants.AddRange(_scenarioData.Variants.Variants);
            foreach (var variant in _variants)
            {
                _variantSelector.AddItem(variant.Name);
            }

            if (_variants.Count == 0)
            {
                throw new InvalidDataException("The selected scenario has no game variants.");
            }

            var defaultVariantIndex = _variants.FindIndex(variant => variant.Id == NewGame.LaunchVariantId);
            _variantSelector.Selected = defaultVariantIndex >= 0 ? defaultVariantIndex : 0;
            PopulatePlayerCounts(_variantSelector.Selected);
        }
        catch (IOException exception)
        {
            DisableNewGame($"Could not load game setup: {exception.Message}");
        }
        catch (ArgumentException exception)
        {
            DisableNewGame($"Could not load game setup: {exception.Message}");
        }
    }

    private void PopulatePlayerCounts(int variantIndex)
    {
        if (variantIndex < 0 || variantIndex >= _variants.Count)
        {
            return;
        }

        _playerCountSelector.Clear();
        _playerCounts.Clear();
        _playerCounts.AddRange(_variants[variantIndex].AllowedPlayerCounts
            .Distinct()
            .OrderBy(playerCount => playerCount));
        foreach (var playerCount in _playerCounts)
        {
            _playerCountSelector.AddItem(playerCount.ToString());
        }

        if (_playerCounts.Count == 0)
        {
            _newGameButton.Disabled = true;
            DisableNewGame($"Variant '{_variants[variantIndex].Name}' has no player counts configured.");
            return;
        }

        _newGameButton.Disabled = false;
        _statusLabel.Text = string.Empty;
        var defaultPlayerCountIndex = _playerCounts.IndexOf(NewGame.LaunchPlayerCount);
        _playerCountSelector.Selected = defaultPlayerCountIndex >= 0 ? defaultPlayerCountIndex : 0;
        RebuildSeatRows();
    }

    private void RebuildSeatRows()
    {
        foreach (var child in _playerRows.GetChildren())
        {
            _playerRows.RemoveChild(child);
            child.QueueFree();
        }

        _seatRows.Clear();
        var selectedCountIndex = (int)_playerCountSelector.Selected;
        if (selectedCountIndex < 0 || selectedCountIndex >= _playerCounts.Count)
        {
            return;
        }

        for (var seatNumber = 1; seatNumber <= _playerCounts[selectedCountIndex]; seatNumber++)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            _playerRows.AddChild(row);
            row.AddChild(new Label
            {
                Text = $"Player {seatNumber}",
                VerticalAlignment = VerticalAlignment.Center,
                CustomMinimumSize = new Vector2(170, 36)
            });

            var controlSelector = new OptionButton
            {
                CustomMinimumSize = new Vector2(120, 40)
            };
            controlSelector.AddItem("Human");
            controlSelector.AddItem("AI");
            row.AddChild(controlSelector);

            var strategySelector = new OptionButton
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 40),
                Disabled = true
            };
            foreach (var strategyId in AiStrategyIds.All)
            {
                strategySelector.AddItem(ToDisplayName(strategyId));
            }

            strategySelector.Selected = AiStrategyIds.All.ToList().IndexOf(AiStrategyIds.Random);
            controlSelector.ItemSelected += selected => strategySelector.Disabled = selected != 1;
            row.AddChild(strategySelector);
            _seatRows.Add((controlSelector, strategySelector));
        }
    }

    private static string ToDisplayName(string strategyId) =>
        char.ToUpperInvariant(strategyId[0]) + strategyId[1..];

    private void StartNewGame()
    {
        var variantIndex = (int)_variantSelector.Selected;
        var playerCountIndex = (int)_playerCountSelector.Selected;
        if (variantIndex < 0 || variantIndex >= _variants.Count
            || playerCountIndex < 0 || playerCountIndex >= _playerCounts.Count
            || _seatRows.Count != _playerCounts[playerCountIndex])
        {
            _statusLabel.Text = "Choose a valid variant and player count.";
            return;
        }

        NewGame.LaunchVariantId = _variants[variantIndex].Id;
        NewGame.LaunchPlayerCount = _playerCounts[playerCountIndex];
        NewGame.LaunchUndeclaredWarpDestinations = _undeclaredWarpDestinationsToggle.ButtonPressed;
        NewGame.LaunchDiceBattleResolution = _diceBattleResolutionToggle.ButtonPressed;
        NewGame.LaunchRerollTiedBattleDice =
            _diceBattleResolutionToggle.ButtonPressed && _rerollTiedBattleDiceToggle.ButtonPressed;
        NewGame.LaunchBattleDiceModifiers =
            _diceBattleResolutionToggle.ButtonPressed && _battleDiceModifiersToggle.ButtonPressed;
        NewGame.LaunchSeatConfigurations = _seatRows
            .Select(row =>
            {
                var isAi = row.Control.Selected == 1;
                var strategyId = isAi
                    ? AiStrategyIds.All[row.Strategy.Selected]
                    : AiStrategyIds.Random;
                return new GameSeatLaunchConfiguration(isAi, strategyId);
            })
            .ToList();

        var error = GetTree().ChangeSceneToFile("res://Scenes/Game/NewGame.tscn");
        if (error != Error.Ok)
        {
            _statusLabel.Text = $"Could not open new game: {error}.";
        }
    }

    private void RefreshReplayList()
    {
        _replaySelector.Clear();
        _replayPaths.Clear();
        var directories = new[]
        {
            ProjectSettings.GlobalizePath("user://Replays"),
            ProjectSettings.GlobalizePath("res://Replays")
        };
        var replayFiles = new List<string>();
        try
        {
            foreach (var directory in directories.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(directory))
                {
                    continue;
                }

                replayFiles.AddRange(Directory.GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly));
            }
        }
        catch (IOException exception)
        {
            _statusLabel.Text = $"Could not list saved replays: {exception.Message}";
        }
        catch (UnauthorizedAccessException exception)
        {
            _statusLabel.Text = $"Could not list saved replays: {exception.Message}";
        }

        foreach (var path in replayFiles
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(file => File.GetLastWriteTimeUtc(file)))
        {
            _replayPaths.Add(path);
            _replaySelector.AddItem(Path.GetFileName(path));
        }

        if (_replayPaths.Count == 0)
        {
            _replaySelector.AddItem("No saved replays");
            _watchReplayButton.Disabled = true;
        }
        else
        {
            _replaySelector.Selected = 0;
            _watchReplayButton.Disabled = false;
        }
    }

    private void WatchSelectedReplay()
    {
        var replayIndex = (int)_replaySelector.Selected;
        if (replayIndex < 0 || replayIndex >= _replayPaths.Count)
        {
            _statusLabel.Text = "Select a saved replay first.";
            return;
        }

        ReplayViewer.ReplayPath = _replayPaths[replayIndex];
        var error = GetTree().ChangeSceneToFile("res://Scenes/Replay/ReplayViewer.tscn");
        if (error != Error.Ok)
        {
            _statusLabel.Text = $"Could not open replay: {error}.";
        }
    }

    private void DisableNewGame(string message)
    {
        _newGameButton.Disabled = true;
        _statusLabel.Text = message;
        GD.PushError(message);
    }

    private void OpenScenarioEditor()
    {
        var error = GetTree().ChangeSceneToFile("res://Scenes/Editor/ScenarioEditor.tscn");
        if (error != Error.Ok)
        {
            _statusLabel.Text = $"Could not open the scenario editor: {error}.";
        }
    }
}
