using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Game.Scenarios;
using Game.ScenarioEditor;
using Godot;

public partial class Main : Control
{
    private GalaxyDefinition _galaxy;
    private PlayersDefinition _players;
    private ScenarioDefinition _scenarioDefinition;
    private RulesDefinition _rules;
    private ThemeDefinition _theme;
    private VariantCatalogDefinition _variants;
    private string _scenarioFilePath = string.Empty;
    private string _variantScenarioFilePath = string.Empty;
    private string _backgroundImageSourcePath = string.Empty;
    private bool _isDirty;
    private bool _syncingControls;
    private bool _loadingStarForm;
    private bool _loadingSectorForm;
    private bool _variantDirty;
    private bool _syncingVariantControls;

    private SpinBox _rowsInput;
    private SpinBox _columnsInput;
    private SpinBox _playerCountInput;
    private SpinBox _smallStarFontSizeInput;
    private SpinBox _mediumStarFontSizeInput;
    private SpinBox _largeStarFontSizeInput;
    private ColorPickerButton _backgroundColorPicker;
    private ColorPickerButton _sectorLineColorPicker;
    private Button _travelDistanceModeButton;
    private Button _editorModeButton;
    private GalaxyCanvas _galaxyCanvas;
    private VBoxContainer _scenarioEditorControls;
    private VBoxContainer _variantEditorControls;
    private OptionButton _variantSelector;
    private LineEdit _variantNameInput;
    private HBoxContainer _variantPlayerCountChecks;
    private VBoxContainer _variantForceSetups;
    private VBoxContainer _variantSeatAssignments;
    private Button _saveVariantButton;
    private VBoxContainer _forcesList;
    private VBoxContainer _starTypesList;
    private Button _addStarButton;
    private Button _placeStarButton;
    private VBoxContainer _starForm;
    private LineEdit _starNameInput;
    private SpinBox _starXInput;
    private SpinBox _starYInput;
    private OptionButton _starTypeSelector;
    private CheckBox _starPopulationInput;
    private CheckBox _starResourcesInput;
    private CheckBox _starHomeInput;
    private VBoxContainer _sectorForm;
    private LineEdit _sectorNameInput;
    private Label _scenarioTitleLabel;
    private Label _selectionLabel;
    private Label _statusLabel;
    private int _selectedRow = -1;
    private int _selectedColumn = -1;
    private string _editingStarId = string.Empty;

    public override void _Ready()
    {
        InitializeScenario();
        BuildInterface();
    }

    private void InitializeScenario()
    {
        var scenario = new ScenarioLoader().Load(
            ProjectSettings.GlobalizePath("res://Data/Scenarios/Classic4000AD/scenario.json"));
        _scenarioDefinition = scenario.Scenario;
        _galaxy = scenario.Galaxy;
        _players = scenario.Players;
        _rules = scenario.Rules;
        _theme = scenario.Theme;
        _variants = scenario.Variants;
        _variantDirty = false;
    }

    private void BuildInterface()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var margin = new MarginContainer();
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        AddChild(margin);

        var page = new VBoxContainer();
        margin.AddChild(page);
        var header = new HBoxContainer();
        page.AddChild(header);
        _scenarioTitleLabel = new Label
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _scenarioTitleLabel.AddThemeFontSizeOverride("font_size", 24);
        header.AddChild(_scenarioTitleLabel);

        _editorModeButton = new Button { Text = "Variant Editor" };
        _editorModeButton.Pressed += ToggleEditorMode;
        header.AddChild(_editorModeButton);

        var saveButton = new Button { Text = "Save" };
        saveButton.Pressed += SaveScenario;
        header.AddChild(saveButton);

        var loadButton = new Button { Text = "Load" };
        loadButton.Pressed += RequestLoadScenario;
        header.AddChild(loadButton);

        var mainMenuButton = new Button { Text = "Main Menu" };
        mainMenuButton.Pressed += ReturnToMainMenu;
        header.AddChild(mainMenuButton);

        UpdateScenarioTitle();

        var content = new HBoxContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        page.AddChild(content);

        var sidebarScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(440, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        content.AddChild(sidebarScroll);

        var sidebar = new VBoxContainer();
        sidebarScroll.AddChild(sidebar);

        _scenarioEditorControls = new VBoxContainer();
        sidebar.AddChild(_scenarioEditorControls);
        BuildGalaxyControls(_scenarioEditorControls);
        _scenarioEditorControls.AddChild(new HSeparator());
        BuildPlayerControls(_scenarioEditorControls);
        _scenarioEditorControls.AddChild(new HSeparator());
        BuildStarControls(_scenarioEditorControls);

        _variantEditorControls = new VBoxContainer { Visible = false };
        sidebar.AddChild(_variantEditorControls);
        BuildVariantControls(_variantEditorControls);

        var galaxyView = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        content.AddChild(galaxyView);

        var galaxyViewToolbar = new HBoxContainer();
        galaxyView.AddChild(galaxyViewToolbar);
        galaxyViewToolbar.AddChild(new Label
        {
            Text = "Scroll to zoom · right-drag to pan",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        });
        var hyperspaceTracksToggle = new CheckBox { Text = "View hyperspace tracks" };
        hyperspaceTracksToggle.Toggled += visible =>
        {
            _galaxyCanvas.ShowHyperspaceTracks = visible;
            _galaxyCanvas.ResetView();
        };
        galaxyViewToolbar.AddChild(hyperspaceTracksToggle);

        var fitGalaxyButton = new Button { Text = "Fit galaxy" };
        fitGalaxyButton.Pressed += () => _galaxyCanvas.ResetView();
        galaxyViewToolbar.AddChild(fitGalaxyButton);

        _galaxyCanvas = new GalaxyCanvas
        {
            Galaxy = _galaxy,
            CustomMinimumSize = new Vector2(480, 360),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _galaxyCanvas.SectorSelected += OnSectorSelected;
        _galaxyCanvas.StarSelected += OnStarSelected;
        _galaxyCanvas.TravelDistanceOriginSelected += OnTravelDistanceOriginSelected;
        galaxyView.AddChild(_galaxyCanvas);
        LoadBackgroundImageForScenario("res://Data/Scenarios/Classic4000AD/scenario.json");
    }

    private void BuildGalaxyControls(VBoxContainer sidebar)
    {
        sidebar.AddChild(new Label { Text = "Galaxy grid" });

        _backgroundColorPicker = new ColorPickerButton
        {
            Color = ParseColor(_galaxy.BackgroundColor),
            CustomMinimumSize = new Vector2(48, 32)
        };
        var colorPicker = _backgroundColorPicker.GetPicker();
        colorPicker.HexVisible = true;
        colorPicker.EditAlpha = false;
        _backgroundColorPicker.ColorChanged += UpdateGalaxyBackgroundColor;
        AddLabeledControl(sidebar, "Background color", _backgroundColorPicker);

        _sectorLineColorPicker = new ColorPickerButton
        {
            Color = ParseColor(_galaxy.SectorLineColor),
            CustomMinimumSize = new Vector2(48, 32)
        };
        var sectorLineColorPicker = _sectorLineColorPicker.GetPicker();
        sectorLineColorPicker.HexVisible = true;
        sectorLineColorPicker.EditAlpha = false;
        _sectorLineColorPicker.ColorChanged += UpdateSectorLineColor;
        AddLabeledControl(sidebar, "Sector line color", _sectorLineColorPicker);

        var backgroundImageControls = new HBoxContainer();
        var chooseBackgroundImageButton = new Button
        {
            Text = "Choose image",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        chooseBackgroundImageButton.Pressed += OpenBackgroundImageDialog;
        backgroundImageControls.AddChild(chooseBackgroundImageButton);

        var clearBackgroundImageButton = new Button { Text = "Clear" };
        clearBackgroundImageButton.Pressed += ClearBackgroundImage;
        backgroundImageControls.AddChild(clearBackgroundImageButton);
        AddLabeledControl(sidebar, "Background image", backgroundImageControls);

        _rowsInput = CreateIntegerInput(1, Math.Max(100, _galaxy.Rows), _galaxy.Rows);
        _rowsInput.ValueChanged += value =>
        {
            if (!_syncingControls)
            {
                RequestGridSize((int)value, _galaxy.Columns);
            }
        };
        AddLabeledControl(sidebar, "Rows", _rowsInput);

        _columnsInput = CreateIntegerInput(1, Math.Max(100, _galaxy.Columns), _galaxy.Columns);
        _columnsInput.ValueChanged += value =>
        {
            if (!_syncingControls)
            {
                RequestGridSize(_galaxy.Rows, (int)value);
            }
        };
        AddLabeledControl(sidebar, "Columns", _columnsInput);

        _travelDistanceModeButton = new Button { Text = "Travel Distance Test: Off" };
        _travelDistanceModeButton.Pressed += ToggleTravelDistanceTestMode;
        sidebar.AddChild(_travelDistanceModeButton);

        sidebar.AddChild(new Label { Text = "Star name font size (% of star diameter)" });
        _smallStarFontSizeInput = CreateStarFontSizeInput(
            _galaxy.SmallStarFontSizePercent,
            value => UpdateStarFontSize(StarSize.Small, value));
        AddLabeledControl(sidebar, "Small", _smallStarFontSizeInput);

        _mediumStarFontSizeInput = CreateStarFontSizeInput(
            _galaxy.MediumStarFontSizePercent,
            value => UpdateStarFontSize(StarSize.Medium, value));
        AddLabeledControl(sidebar, "Medium", _mediumStarFontSizeInput);

        _largeStarFontSizeInput = CreateStarFontSizeInput(
            _galaxy.LargeStarFontSizePercent,
            value => UpdateStarFontSize(StarSize.Large, value));
        AddLabeledControl(sidebar, "Large", _largeStarFontSizeInput);
    }

    private static SpinBox CreateStarFontSizeInput(int value, Action<int> onValueChanged)
    {
        var input = CreateIntegerInput(5, 50, value);
        input.ValueChanged += newValue => onValueChanged((int)newValue);
        return input;
    }

    private void UpdateStarFontSize(StarSize size, int value)
    {
        if (_syncingControls)
        {
            return;
        }

        switch (size)
        {
            case StarSize.Small:
                _galaxy.SmallStarFontSizePercent = value;
                break;
            case StarSize.Medium:
                _galaxy.MediumStarFontSizePercent = value;
                break;
            case StarSize.Large:
                _galaxy.LargeStarFontSizePercent = value;
                break;
        }

        _galaxyCanvas.QueueRedraw();
        MarkDirty();
    }

    private void UpdateSectorLineColor(Color color)
    {
        if (_syncingControls)
        {
            return;
        }

        _galaxy.SectorLineColor = ToHtmlColor(color);
        _galaxyCanvas.QueueRedraw();
        MarkDirty();
    }

    private void UpdateGalaxyBackgroundColor(Color color)
    {
        if (_syncingControls)
        {
            return;
        }

        _galaxy.BackgroundColor = ToHtmlColor(color);
        _galaxyCanvas.QueueRedraw();
        MarkDirty();
    }

    private void OpenBackgroundImageDialog()
    {
        var dialog = new FileDialog
        {
            Title = "Choose Galaxy Background Image",
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem
        };
        dialog.AddFilter("*.png, *.jpg, *.jpeg, *.webp, *.bmp, *.tga ; Images");
        dialog.FileSelected += path =>
        {
            SetBackgroundImage(path);
            dialog.QueueFree();
        };
        dialog.Canceled += dialog.QueueFree;
        AddChild(dialog);
        dialog.PopupCenteredRatio(0.8f);
    }

    private void SetBackgroundImage(string path)
    {
        var absolutePath = Path.GetFullPath(path);
        var image = Image.LoadFromFile(absolutePath);
        if (image.IsEmpty())
        {
            SetStatus($"Could not load background image: {path}");
            return;
        }

        _backgroundImageSourcePath = absolutePath;
        _galaxyCanvas.BackgroundTexture = ImageTexture.CreateFromImage(image);
        _galaxyCanvas.QueueRedraw();
        MarkDirty();
    }

    private void ClearBackgroundImage()
    {
        _backgroundImageSourcePath = string.Empty;
        _theme.BoardImage = string.Empty;
        _galaxyCanvas.BackgroundTexture = null;
        _galaxyCanvas.QueueRedraw();
        MarkDirty();
    }

    private bool LoadBackgroundImageForScenario(string scenarioPath)
    {
        _backgroundImageSourcePath = string.Empty;
        _galaxyCanvas.BackgroundTexture = null;
        if (string.IsNullOrWhiteSpace(_theme.BoardImage))
        {
            return true;
        }

        var absoluteScenarioPath = scenarioPath.StartsWith("res://", StringComparison.Ordinal)
            || scenarioPath.StartsWith("user://", StringComparison.Ordinal)
            ? ProjectSettings.GlobalizePath(scenarioPath)
            : Path.GetFullPath(scenarioPath);
        var scenarioDirectory = Path.GetDirectoryName(absoluteScenarioPath);
        if (string.IsNullOrWhiteSpace(scenarioDirectory))
        {
            SetStatus("Could not resolve the scenario folder for its background image.");
            return false;
        }

        var imagePath = Path.GetFullPath(Path.Combine(scenarioDirectory, _theme.BoardImage));
        _backgroundImageSourcePath = imagePath;
        var image = Image.LoadFromFile(imagePath);
        if (image.IsEmpty())
        {
            SetStatus($"Could not load galaxy background image: {imagePath}");
            return false;
        }

        _galaxyCanvas.BackgroundTexture = ImageTexture.CreateFromImage(image);
        return true;
    }

    private void BuildPlayerControls(VBoxContainer sidebar)
    {
        sidebar.AddChild(new Label { Text = "Players" });

        _playerCountInput = CreateIntegerInput(2, 4, _players.Players.Count);
        _playerCountInput.ValueChanged += value =>
        {
            if (!_syncingControls)
            {
                RequestPlayerCount((int)value);
            }
        };
        AddLabeledControl(sidebar, "Number of players", _playerCountInput);

        sidebar.AddChild(new Label { Text = "Forces" });
        _forcesList = new VBoxContainer();
        sidebar.AddChild(_forcesList);
        RebuildForceEditors();

        var addForceButton = new Button { Text = "Add Force" };
        addForceButton.Pressed += AddForce;
        sidebar.AddChild(addForceButton);

        sidebar.AddChild(new Label { Text = "Star types" });
        _starTypesList = new VBoxContainer();
        sidebar.AddChild(_starTypesList);
        RebuildStarTypeEditors();

        var addStarTypeButton = new Button { Text = "Add Star Type" };
        addStarTypeButton.Pressed += AddStarType;
        sidebar.AddChild(addStarTypeButton);
    }

    private void BuildVariantControls(VBoxContainer sidebar)
    {
        sidebar.AddChild(new Label { Text = "Scenario Variant" });

        var selectRow = new HBoxContainer();
        _variantSelector = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _variantSelector.ItemSelected += index =>
        {
            var variantId = _variantSelector.GetItemMetadata((int)index).AsString();
            SelectVariant(variantId);
        };
        selectRow.AddChild(_variantSelector);

        var newVariantButton = new Button { Text = "New" };
        newVariantButton.Pressed += CreateVariant;
        selectRow.AddChild(newVariantButton);
        sidebar.AddChild(selectRow);

        _variantNameInput = new LineEdit { PlaceholderText = "Variant name" };
        _variantNameInput.TextChanged += name =>
        {
            if (_syncingVariantControls || _selectedVariant == null)
            {
                return;
            }

            _selectedVariant.Name = name;
            var selectedIndex = _variantSelector.Selected;
            _syncingVariantControls = true;
            _variantSelector.SetItemText(selectedIndex, string.IsNullOrWhiteSpace(name) ? "(unnamed variant)" : name);
            _syncingVariantControls = false;
            MarkVariantDirty();
        };
        AddLabeledControl(sidebar, "Name", _variantNameInput);

        sidebar.AddChild(new Label { Text = "Allowed player counts" });
        _variantPlayerCountChecks = new HBoxContainer();
        foreach (var playerCount in new[] { 2, 3, 4 })
        {
            var count = playerCount;
            var checkBox = new CheckBox { Text = count.ToString() };
            checkBox.Toggled += enabled => SetVariantPlayerCount(count, enabled);
            _variantPlayerCountChecks.AddChild(checkBox);
        }
        sidebar.AddChild(_variantPlayerCountChecks);

        sidebar.AddChild(new Label { Text = "Force setup" });
        var forceSetupHeader = new HBoxContainer();
        forceSetupHeader.AddChild(new Label
        {
            Text = "Active force",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        });
        forceSetupHeader.AddChild(new Label
        {
            Text = "Ships",
            CustomMinimumSize = new Vector2(80, 0)
        });
        sidebar.AddChild(forceSetupHeader);
        _variantForceSetups = new VBoxContainer();
        sidebar.AddChild(_variantForceSetups);

        sidebar.AddChild(new Label { Text = "Seat-to-force / team assignments" });
        var assignmentHeader = new HBoxContainer();
        assignmentHeader.AddChild(new Label { Text = "Players", CustomMinimumSize = new Vector2(56, 0) });
        assignmentHeader.AddChild(new Label { Text = "Seat", CustomMinimumSize = new Vector2(58, 0) });
        assignmentHeader.AddChild(new Label { Text = "Force", SizeFlagsHorizontal = SizeFlags.ExpandFill });
        assignmentHeader.AddChild(new Label { Text = "Team", CustomMinimumSize = new Vector2(70, 0) });
        assignmentHeader.AddChild(new Label { Text = string.Empty, CustomMinimumSize = new Vector2(32, 0) });
        sidebar.AddChild(assignmentHeader);
        _variantSeatAssignments = new VBoxContainer();
        sidebar.AddChild(_variantSeatAssignments);

        var addAssignmentButton = new Button { Text = "Add Seat Assignment" };
        addAssignmentButton.Pressed += AddSeatForceAssignment;
        sidebar.AddChild(addAssignmentButton);

        _saveVariantButton = new Button { Text = "Save Variant" };
        _saveVariantButton.Pressed += SaveVariantCatalog;
        sidebar.AddChild(_saveVariantButton);

        RebuildVariantSelector();
        SelectVariant(_variants.Variants.FirstOrDefault()?.Id ?? string.Empty);
    }

    private GameVariantDefinition _selectedVariant;

    private void ToggleEditorMode()
    {
        var showVariantEditor = !_variantEditorControls.Visible;
        _scenarioEditorControls.Visible = !showVariantEditor;
        _variantEditorControls.Visible = showVariantEditor;
        _editorModeButton.Text = showVariantEditor ? "Scenario Editor" : "Variant Editor";
        if (showVariantEditor)
        {
            _galaxyCanvas.TravelDistanceTestMode = false;
            _galaxyCanvas.TravelDistanceOriginStarId = string.Empty;
            _travelDistanceModeButton.Text = "Travel Distance Test: Off";
            _galaxyCanvas.QueueRedraw();
        }
    }

    private void RebuildVariantSelector()
    {
        if (_variantSelector == null)
        {
            return;
        }

        var selectedId = _selectedVariant?.Id;
        _syncingVariantControls = true;
        _variantSelector.Clear();
        for (var index = 0; index < _variants.Variants.Count; index++)
        {
            var variant = _variants.Variants[index];
            _variantSelector.AddItem(string.IsNullOrWhiteSpace(variant.Name) ? "(unnamed variant)" : variant.Name);
            _variantSelector.SetItemMetadata(index, variant.Id);
            if (variant.Id == selectedId)
            {
                _variantSelector.Select(index);
            }
        }

        _variantSelector.Disabled = _variants.Variants.Count == 0;
        _syncingVariantControls = false;
    }

    private void SelectVariant(string variantId)
    {
        _selectedVariant = _variants.Variants.Find(variant => variant.Id == variantId);
        _syncingVariantControls = true;
        _variantNameInput.Text = _selectedVariant?.Name ?? string.Empty;
        _variantNameInput.Editable = _selectedVariant != null;
        _saveVariantButton.Disabled = _selectedVariant == null;

        foreach (var child in _variantPlayerCountChecks.GetChildren())
        {
            if (child is CheckBox checkBox && int.TryParse(checkBox.Text, out var playerCount))
            {
                checkBox.ButtonPressed = _selectedVariant?.AllowedPlayerCounts.Contains(playerCount) ?? false;
                checkBox.Disabled = _selectedVariant == null;
            }
        }

        EnsureVariantForceSetups(_selectedVariant);
        RebuildVariantForceSetups();
        RebuildVariantSeatAssignments();
        _syncingVariantControls = false;
    }

    private void CreateVariant()
    {
        var index = 1;
        while (_variants.Variants.Any(variant => variant.Id == $"variant-{index}"))
        {
            index++;
        }

        var variant = new GameVariantDefinition
        {
            Id = $"variant-{index}",
            Name = $"Variant {index}",
            AllowedPlayerCounts = [2, 3, 4]
        };
        foreach (var force in _players.Forces)
        {
            variant.ForceSetups.Add(new VariantForceSetupDefinition { ForceId = force.Id });
        }

        _variants.Variants.Add(variant);
        _selectedVariant = variant;
        RebuildVariantSelector();
        SelectVariant(variant.Id);
        MarkVariantDirty();
    }

    private static void EnsureVariantForceSetups(GameVariantDefinition variant)
    {
        if (variant == null)
        {
            return;
        }

        foreach (var force in variant.ForceSetups)
        {
            if (force.StartingShips < 0)
            {
                force.StartingShips = 0;
            }
        }
    }

    private void SetVariantPlayerCount(int playerCount, bool isAllowed)
    {
        if (_syncingVariantControls || _selectedVariant == null)
        {
            return;
        }

        if (isAllowed)
        {
            if (!_selectedVariant.AllowedPlayerCounts.Contains(playerCount))
            {
                _selectedVariant.AllowedPlayerCounts.Add(playerCount);
                _selectedVariant.AllowedPlayerCounts.Sort();
            }
        }
        else
        {
            _selectedVariant.AllowedPlayerCounts.Remove(playerCount);
            _selectedVariant.SeatForceAssignments.RemoveAll(assignment => assignment.PlayerCount == playerCount);
        }

        RebuildVariantSeatAssignments();
        MarkVariantDirty();
    }

    private void RebuildVariantForceSetups()
    {
        foreach (var child in _variantForceSetups.GetChildren())
        {
            child.QueueFree();
        }

        if (_selectedVariant == null)
        {
            return;
        }

        for (var index = 0; index < _players.Forces.Count; index++)
        {
            var forceIndex = index;
            var force = _players.Forces[index];
            var setup = _selectedVariant.ForceSetups.Find(candidate => candidate.ForceId == force.Id);
            if (setup == null)
            {
                setup = new VariantForceSetupDefinition { ForceId = force.Id };
                _selectedVariant.ForceSetups.Add(setup);
            }

            var row = new VBoxContainer();
            var forceHeader = new HBoxContainer();
            var activeCheck = new CheckBox
            {
                Text = force.Name,
                ButtonPressed = setup.IsActive,
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            activeCheck.Toggled += active => SetForceActive(force.Id, active);
            forceHeader.AddChild(activeCheck);

            var shipsInput = CreateIntegerInput(0, 100000, setup.StartingShips);
            shipsInput.CustomMinimumSize = new Vector2(80, 0);
            shipsInput.TooltipText = "Starting ship count for this force.";
            shipsInput.ValueChanged += ships => UpdateForceStartingShips(force.Id, (int)ships);
            forceHeader.AddChild(shipsInput);
            row.AddChild(forceHeader);

            var homeStarSelector = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            homeStarSelector.AddItem("(no Home Star)");
            homeStarSelector.SetItemMetadata(0, string.Empty);
            var candidateStars = _galaxy.Stars.Where(star => star.IsHomeStar).ToList();
            foreach (var star in candidateStars)
            {
                homeStarSelector.AddItem(star.Name);
                homeStarSelector.SetItemMetadata(homeStarSelector.ItemCount - 1, star.Id);
            }

            var homeIndex = 0;
            for (var optionIndex = 1; optionIndex < homeStarSelector.ItemCount; optionIndex++)
            {
                if (homeStarSelector.GetItemMetadata(optionIndex).AsString() == setup.HomeStarId)
                {
                    homeIndex = optionIndex;
                    break;
                }
            }
            homeStarSelector.Select(homeIndex);
            homeStarSelector.Disabled = !setup.IsActive;
            homeStarSelector.ItemSelected += selected =>
                UpdateForceHomeStar(force.Id, homeStarSelector.GetItemMetadata((int)selected).AsString());
            row.AddChild(new Label { Text = "Home Star" });
            row.AddChild(homeStarSelector);
            _variantForceSetups.AddChild(row);
        }
    }

    private void SetForceActive(string forceId, bool isActive)
    {
        if (_syncingVariantControls || _selectedVariant == null)
        {
            return;
        }

        var setup = _selectedVariant.ForceSetups.Find(candidate => candidate.ForceId == forceId);
        if (setup == null)
        {
            return;
        }

        setup.IsActive = isActive;
        if (!isActive)
        {
            setup.HomeStarId = string.Empty;
            _selectedVariant.SeatForceAssignments.RemoveAll(assignment => assignment.ForceId == forceId);
        }

        RebuildVariantForceSetups();
        RebuildVariantSeatAssignments();
        MarkVariantDirty();
    }

    private void UpdateForceHomeStar(string forceId, string starId)
    {
        if (_syncingVariantControls || _selectedVariant == null)
        {
            return;
        }

        var setup = _selectedVariant.ForceSetups.Find(candidate => candidate.ForceId == forceId);
        if (setup != null)
        {
            setup.HomeStarId = starId;
            MarkVariantDirty();
        }
    }

    private void UpdateForceStartingShips(string forceId, int ships)
    {
        if (_syncingVariantControls || _selectedVariant == null)
        {
            return;
        }

        var setup = _selectedVariant.ForceSetups.Find(candidate => candidate.ForceId == forceId);
        if (setup != null)
        {
            setup.StartingShips = ships;
            MarkVariantDirty();
        }
    }

    private void AddSeatForceAssignment()
    {
        if (_selectedVariant == null)
        {
            return;
        }

        var allowedCount = _selectedVariant.AllowedPlayerCounts.FirstOrDefault();
        var activeForce = _selectedVariant.ForceSetups.FirstOrDefault(setup => setup.IsActive);
        if (allowedCount == 0 || activeForce == null)
        {
            SetStatus("Select an allowed player count and activate a force before adding assignments.");
            return;
        }

        _selectedVariant.SeatForceAssignments.Add(new SeatForceAssignmentDefinition
        {
            PlayerCount = allowedCount,
            SeatNumber = 1,
            ForceId = activeForce.ForceId
        });
        RebuildVariantSeatAssignments();
        MarkVariantDirty();
    }

    private void RebuildVariantSeatAssignments()
    {
        foreach (var child in _variantSeatAssignments.GetChildren())
        {
            child.QueueFree();
        }

        if (_selectedVariant == null)
        {
            return;
        }

        for (var index = 0; index < _selectedVariant.SeatForceAssignments.Count; index++)
        {
            var assignmentIndex = index;
            var assignment = _selectedVariant.SeatForceAssignments[index];
            var row = new HBoxContainer();

            var playerCountSelector = new OptionButton { CustomMinimumSize = new Vector2(56, 0) };
            foreach (var playerCount in _selectedVariant.AllowedPlayerCounts)
            {
                playerCountSelector.AddItem(playerCount.ToString(), playerCount);
                if (playerCount == assignment.PlayerCount)
                {
                    playerCountSelector.Select(playerCountSelector.ItemCount - 1);
                }
            }
            playerCountSelector.ItemSelected += selected =>
            {
                UpdateSeatAssignment(assignmentIndex, playerCount: playerCountSelector.GetItemId((int)selected));
                RebuildVariantSeatAssignments();
            };
            row.AddChild(playerCountSelector);

            var seatInput = CreateIntegerInput(1, Math.Max(1, assignment.PlayerCount), assignment.SeatNumber);
            seatInput.CustomMinimumSize = new Vector2(58, 0);
            seatInput.ValueChanged += seat => UpdateSeatAssignment(assignmentIndex, seatNumber: (int)seat);
            row.AddChild(seatInput);

            var forceSelector = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var activeForces = _selectedVariant.ForceSetups.Where(setup => setup.IsActive).ToList();
            foreach (var setup in activeForces)
            {
                var force = _players.Forces.Find(candidate => candidate.Id == setup.ForceId);
                if (force == null)
                {
                    continue;
                }

                forceSelector.AddItem(force.Name);
                forceSelector.SetItemMetadata(forceSelector.ItemCount - 1, force.Id);
                if (force.Id == assignment.ForceId)
                {
                    forceSelector.Select(forceSelector.ItemCount - 1);
                }
            }
            forceSelector.ItemSelected += selected =>
                UpdateSeatAssignment(
                    assignmentIndex,
                    forceId: forceSelector.GetItemMetadata((int)selected).AsString());
            row.AddChild(forceSelector);

            var teamInput = new LineEdit
            {
                Text = assignment.TeamId,
                PlaceholderText = "Team",
                CustomMinimumSize = new Vector2(70, 0)
            };
            teamInput.TextChanged += teamId => UpdateSeatAssignment(assignmentIndex, teamId: teamId);
            row.AddChild(teamInput);

            var removeButton = new Button { Text = "X", CustomMinimumSize = new Vector2(32, 32) };
            removeButton.Pressed += () =>
            {
                _selectedVariant.SeatForceAssignments.RemoveAt(assignmentIndex);
                RebuildVariantSeatAssignments();
                MarkVariantDirty();
            };
            row.AddChild(removeButton);
            _variantSeatAssignments.AddChild(row);
        }
    }

    private void UpdateSeatAssignment(
        int index,
        int? playerCount = null,
        int? seatNumber = null,
        string forceId = null,
        string teamId = null)
    {
        if (_syncingVariantControls || _selectedVariant == null || index >= _selectedVariant.SeatForceAssignments.Count)
        {
            return;
        }

        var current = _selectedVariant.SeatForceAssignments[index];
        var updatedPlayerCount = playerCount ?? current.PlayerCount;
        _selectedVariant.SeatForceAssignments[index] = new SeatForceAssignmentDefinition
        {
            PlayerCount = updatedPlayerCount,
            SeatNumber = Math.Min(seatNumber ?? current.SeatNumber, updatedPlayerCount),
            ForceId = forceId ?? current.ForceId,
            TeamId = teamId ?? current.TeamId
        };
        MarkVariantDirty();
    }

    private void MarkVariantDirty()
    {
        _variantDirty = true;
        UpdateScenarioTitle();
        SetStatus("Variant has unsaved changes.");
    }

    private void SaveVariantCatalog()
    {
        if (_selectedVariant == null)
        {
            SetStatus("Create or select a variant before saving.");
            return;
        }

        if (string.IsNullOrWhiteSpace(_variantScenarioFilePath))
        {
            SetStatus("Choose where to save the scenario and its variant.");
            OpenScenarioFileDialog(save: true, savingVariants: true);
            return;
        }

        if (_isDirty)
        {
            SetStatus("Save the scenario changes first so the variant uses the current galaxy and forces.");
            return;
        }

        var data = new ScenarioData
        {
            Scenario = _scenarioDefinition,
            Galaxy = _galaxy,
            Players = _players,
            Rules = _rules,
            Theme = _theme,
            Variants = _variants
        };

        try
        {
            _scenarioDefinition = new ScenarioSaver().SaveVariants(_variantScenarioFilePath, data);
            _variantDirty = false;
            UpdateScenarioTitle();
            SetStatus($"Saved variants for scenario '{_scenarioDefinition.Name}'.");
        }
        catch (IOException exception)
        {
            SetStatus($"Could not save variant: {exception.Message}");
        }
        catch (UnauthorizedAccessException exception)
        {
            SetStatus($"Could not save variant: {exception.Message}");
        }
        catch (ArgumentException exception)
        {
            SetStatus($"Could not save variant: {exception.Message}");
        }
        catch (InvalidDataException exception)
        {
            SetStatus($"Could not save variant: {exception.Message}");
        }
    }

    private void RebuildForceEditors()
    {
        if (_forcesList == null)
        {
            return;
        }

        foreach (var child in _forcesList.GetChildren())
        {
            child.QueueFree();
        }

        for (var index = 0; index < _players.Forces.Count; index++)
        {
            var forceIndex = index;
            var force = _players.Forces[index];
            var row = new HBoxContainer();
            row.AddChild(new Label
            {
                Text = $"Force {index + 1}",
                CustomMinimumSize = new Vector2(55, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            var nameInput = new LineEdit
            {
                Text = force.Name,
                PlaceholderText = "Force name",
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            nameInput.TextChanged += name => UpdateForceName(forceIndex, name);
            row.AddChild(nameInput);

            var colorButton = new ColorPickerButton
            {
                Color = ParseColor(force.Color),
                CustomMinimumSize = new Vector2(40, 32)
            };
            var colorPicker = colorButton.GetPicker();
            colorPicker.HexVisible = true;
            colorPicker.EditAlpha = false;
            colorButton.ColorChanged += color => UpdateForceColor(forceIndex, color);
            row.AddChild(colorButton);

            var removeButton = new Button
            {
                Text = "X",
                CustomMinimumSize = new Vector2(32, 32),
                Disabled = _players.Forces.Count <= 2
            };
            removeButton.Pressed += () => RemoveForce(force.Id);
            row.AddChild(removeButton);
            _forcesList.AddChild(row);
        }
    }

    private void AddForce()
    {
        var index = 1;
        while (_players.Forces.Any(force => force.Id == $"force-{index}"))
        {
            index++;
        }

        _players.Forces.Add(new ForceDefinition
        {
            Id = $"force-{index}",
            Name = $"Force {index}",
            Color = GetDefaultForceColor(index - 1)
        });
        foreach (var variant in _variants.Variants)
        {
            variant.ForceSetups.Add(new VariantForceSetupDefinition { ForceId = $"force-{index}" });
        }
        RebuildForceEditors();
        RebuildVariantForceSetups();
        MarkDirty();
        MarkVariantDirty();
    }

    private void RemoveForce(string forceId)
    {
        if (_players.Forces.Count <= 2)
        {
            SetStatus("A scenario must have at least two forces.");
            return;
        }

        _players.Forces.RemoveAll(force => force.Id == forceId);
        foreach (var variant in _variants.Variants)
        {
            variant.ForceSetups.RemoveAll(setup => setup.ForceId == forceId);
            variant.SeatForceAssignments.RemoveAll(assignment => assignment.ForceId == forceId);
        }
        RebuildForceEditors();
        RebuildVariantForceSetups();
        RebuildVariantSeatAssignments();
        MarkDirty();
        MarkVariantDirty();
    }

    private void UpdateForceName(int index, string name)
    {
        var current = _players.Forces[index];
        _players.Forces[index] = new ForceDefinition
        {
            Id = current.Id,
            Name = name,
            Color = current.Color
        };
        MarkDirty();
    }

    private void UpdateForceColor(int index, Color color)
    {
        var current = _players.Forces[index];
        _players.Forces[index] = new ForceDefinition
        {
            Id = current.Id,
            Name = current.Name,
            Color = ToHtmlColor(color)
        };
        MarkDirty();
    }

    private void BuildStarControls(VBoxContainer sidebar)
    {
        _selectionLabel = new Label { Text = "Select a sector to add a star." };
        sidebar.AddChild(_selectionLabel);

        _sectorForm = new VBoxContainer { Visible = false };
        sidebar.AddChild(_sectorForm);
        _sectorNameInput = new LineEdit
        {
            PlaceholderText = "A or A1",
            MaxLength = 2
        };
        _sectorNameInput.TextChanged += OnSectorNameChanged;
        AddLabeledControl(_sectorForm, "Designation", _sectorNameInput);

        _addStarButton = new Button
        {
            Text = "Add Star",
            Disabled = true
        };
        _addStarButton.Pressed += BeginAddStar;
        sidebar.AddChild(_addStarButton);

        _starForm = new VBoxContainer { Visible = false };
        sidebar.AddChild(_starForm);
        _starForm.AddChild(new HSeparator());
        _starForm.AddChild(new Label { Text = "New star" });

        _starNameInput = new LineEdit
        {
            PlaceholderText = "Star name"
        };
        _starNameInput.TextChanged += OnStarNameChanged;
        AddLabeledControl(_starForm, "Name", _starNameInput);

        _starXInput = CreateRelativePositionInput();
        _starXInput.ValueChanged += _ => ApplyEditingStarForm();
        AddLabeledControl(_starForm, "X (0-1)", _starXInput);

        _starYInput = CreateRelativePositionInput();
        _starYInput.ValueChanged += _ => ApplyEditingStarForm();
        AddLabeledControl(_starForm, "Y (0-1)", _starYInput);

        _starTypeSelector = new OptionButton();
        _starTypeSelector.ItemSelected += _ => ApplyEditingStarForm();
        AddLabeledControl(_starForm, "Star type", _starTypeSelector);

        _starPopulationInput = new CheckBox { Text = "Population" };
        _starPopulationInput.Toggled += _ => ApplyEditingStarForm();
        _starForm.AddChild(_starPopulationInput);

        _starResourcesInput = new CheckBox { Text = "Resources" };
        _starResourcesInput.Toggled += _ => ApplyEditingStarForm();
        _starForm.AddChild(_starResourcesInput);

        _starHomeInput = new CheckBox { Text = "Home star" };
        _starHomeInput.Toggled += _ => ApplyEditingStarForm();
        _starForm.AddChild(_starHomeInput);

        _placeStarButton = new Button { Text = "Place Star", Disabled = true };
        _placeStarButton.Pressed += SaveStar;
        _starForm.AddChild(_placeStarButton);

        _statusLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        sidebar.AddChild(_statusLabel);
        RefreshStarTypeSelector();
    }

    private static SpinBox CreateIntegerInput(double minimum, double maximum, double value)
    {
        return new SpinBox
        {
            MinValue = minimum,
            MaxValue = maximum,
            Step = 1,
            Value = value,
            AllowGreater = false,
            AllowLesser = false
        };
    }

    private static SpinBox CreateRelativePositionInput()
    {
        return new SpinBox
        {
            MinValue = 0,
            MaxValue = 1,
            Step = 0.01,
            Value = 0.5,
            AllowGreater = false,
            AllowLesser = false
        };
    }

    private static void AddLabeledControl(VBoxContainer parent, string labelText, Control control)
    {
        var row = new HBoxContainer();
        var label = new Label
        {
            Text = labelText,
            CustomMinimumSize = new Vector2(110, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        control.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(label);
        row.AddChild(control);
        parent.AddChild(row);
    }

    private void RequestPlayerCount(int count)
    {
        var removedPlayerIds = _players.Players
            .Skip(count)
            .Select(player => player.Id)
            .ToHashSet(StringComparer.Ordinal);
        var affectedAssets = _players.StartingAssets.Count(asset => removedPlayerIds.Contains(asset.PlayerId));
        if (affectedAssets == 0)
        {
            ApplyPlayerCount(count);
            return;
        }

        var dialog = new ConfirmationDialog
        {
            Title = "Reduce player count?",
            DialogText = $"This removes {affectedAssets} starting asset(s) owned by removed players. Continue?"
        };
        dialog.Confirmed += () =>
        {
            ApplyPlayerCount(count);
            dialog.QueueFree();
        };
        dialog.Canceled += () =>
        {
            _syncingControls = true;
            _playerCountInput.Value = _players.Players.Count;
            _smallStarFontSizeInput.Value = _galaxy.SmallStarFontSizePercent;
            _mediumStarFontSizeInput.Value = _galaxy.MediumStarFontSizePercent;
            _largeStarFontSizeInput.Value = _galaxy.LargeStarFontSizePercent;
            _syncingControls = false;
            dialog.QueueFree();
        };
        AddChild(dialog);
        dialog.PopupCentered();
    }

    private void ApplyPlayerCount(int count)
    {
        var removedPlayerIds = _players.Players
            .Skip(count)
            .Select(player => player.Id)
            .ToHashSet(StringComparer.Ordinal);
        _players.StartingAssets.RemoveAll(asset => removedPlayerIds.Contains(asset.PlayerId));

        while (_players.Players.Count < count)
        {
            var index = _players.Players.Count;
            _players.Players.Add(new PlayerDefinition
            {
                Id = $"player-{index + 1}",
                Name = $"Player {index + 1}",
                Color = GetDefaultColor(index)
            });
        }

        if (_players.Players.Count > count)
        {
            _players.Players.RemoveRange(count, _players.Players.Count - count);
        }

        MarkDirty();
    }

    private void RebuildStarTypeEditors()
    {
        if (_starTypesList == null)
        {
            return;
        }

        foreach (var child in _starTypesList.GetChildren())
        {
            child.QueueFree();
        }

        for (var index = 0; index < _galaxy.StarTypes.Count; index++)
        {
            var typeIndex = index;
            var starType = _galaxy.StarTypes[index];
            var row = new HBoxContainer();
            row.AddChild(new Label
            {
                Text = $"Type {index + 1}",
                CustomMinimumSize = new Vector2(55, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            var nameInput = new LineEdit
            {
                Text = starType.Name,
                PlaceholderText = "Type name",
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            nameInput.TextChanged += name => UpdateStarTypeName(typeIndex, name);
            row.AddChild(nameInput);

            var colorButton = new ColorPickerButton
            {
                Color = ParseColor(starType.DisplayColor),
                CustomMinimumSize = new Vector2(40, 32)
            };
            colorButton.ColorChanged += color => UpdateStarTypeColor(typeIndex, color);
            row.AddChild(colorButton);

            var sizeSelector = new OptionButton
            {
                CustomMinimumSize = new Vector2(76, 32)
            };
            sizeSelector.AddItem("Small", (int)StarSize.Small);
            sizeSelector.AddItem("Medium", (int)StarSize.Medium);
            sizeSelector.AddItem("Large", (int)StarSize.Large);
            sizeSelector.Select((int)starType.Size);
            sizeSelector.ItemSelected += selected => UpdateStarTypeSize(typeIndex, (StarSize)selected);
            row.AddChild(sizeSelector);

            row.AddChild(new Label
            {
                Text = "Z",
                TooltipText = "Vertical coordinate (zero or negative).",
                VerticalAlignment = VerticalAlignment.Center
            });
            var zInput = CreateIntegerInput(int.MinValue, 0, starType.ZCoordinate);
            zInput.CustomMinimumSize = new Vector2(72, 0);
            zInput.TooltipText = "Vertical coordinate (zero or negative).";
            zInput.ValueChanged += value => UpdateStarTypeZCoordinate(typeIndex, (int)value);
            row.AddChild(zInput);

            var removeButton = new Button
            {
                Text = "X",
                CustomMinimumSize = new Vector2(32, 32)
            };
            removeButton.Pressed += () => RequestRemoveStarType(starType.Id);
            row.AddChild(removeButton);
            _starTypesList.AddChild(row);
        }
    }

    private void AddStarType()
    {
        var index = 1;
        while (_galaxy.StarTypes.Any(starType => starType.Id == $"star-type-{index}"))
        {
            index++;
        }

        _galaxy.StarTypes.Add(new StarTypeDefinition
        {
            Id = $"star-type-{index}",
            Name = $"Star Type {index}",
            DisplayColor = GetDefaultColor(index - 1)
        });
        RebuildStarTypeEditors();
        RefreshStarTypeSelector();
        UpdateAddStarButton();
        MarkDirty();
    }

    private void UpdateStarTypeZCoordinate(int index, int zCoordinate)
    {
        var current = _galaxy.StarTypes[index];
        if (current.ZCoordinate == zCoordinate)
        {
            return;
        }

        _galaxy.StarTypes[index] = new StarTypeDefinition
        {
            Id = current.Id,
            Name = current.Name,
            DisplayColor = current.DisplayColor,
            ProductionValue = current.ProductionValue,
            Size = current.Size,
            ZCoordinate = zCoordinate
        };
        _galaxyCanvas.QueueRedraw();
        MarkDirty();
    }

    private void ToggleTravelDistanceTestMode()
    {
        _galaxyCanvas.TravelDistanceTestMode = !_galaxyCanvas.TravelDistanceTestMode;
        _galaxyCanvas.TravelDistanceOriginStarId = string.Empty;
        _travelDistanceModeButton.Text = _galaxyCanvas.TravelDistanceTestMode
            ? "Exit Travel Distance Test"
            : "Travel Distance Test: Off";
        _galaxyCanvas.QueueRedraw();
        SetStatus(_galaxyCanvas.TravelDistanceTestMode
            ? "Travel distance test mode: click a star to display distances to the other stars."
            : "Travel distance test mode disabled.");
    }

    private void OnTravelDistanceOriginSelected(string starId)
    {
        _galaxyCanvas.TravelDistanceOriginStarId = starId;
        _galaxyCanvas.QueueRedraw();
        var star = _galaxy.Stars.Find(candidate => candidate.Id == starId);
        SetStatus(star == null
            ? "Select a star to display travel distances."
            : $"Showing travel distances from '{star.Name}'. Click another star to change the origin.");
    }

    private void RequestRemoveStarType(string starTypeId)
    {
        var affectedStars = _galaxy.Stars.Count(star => star.StarTypeId == starTypeId);
        if (affectedStars == 0)
        {
            RemoveStarType(starTypeId);
            return;
        }

        var dialog = new ConfirmationDialog
        {
            Title = "Remove star type?",
            DialogText = $"This removes {affectedStars} star(s) using this type. Continue?"
        };
        dialog.Confirmed += () =>
        {
            RemoveStarType(starTypeId);
            dialog.QueueFree();
        };
        dialog.Canceled += dialog.QueueFree;
        AddChild(dialog);
        dialog.PopupCentered();
    }

    private void RemoveStarType(string starTypeId)
    {
        var editingStarIsRemoved = _galaxy.Stars.Any(star =>
            star.Id == _editingStarId && star.StarTypeId == starTypeId);
        var removedStars = _galaxy.Stars.RemoveAll(star => star.StarTypeId == starTypeId);
        _galaxy.StarTypes.RemoveAll(starType => starType.Id == starTypeId);
        if (editingStarIsRemoved)
        {
            _editingStarId = string.Empty;
            _starForm.Visible = false;
        }
        RebuildStarTypeEditors();
        RefreshStarTypeSelector();
        UpdateAddStarButton();
        if (_galaxy.StarTypes.Count == 0)
        {
            _starForm.Visible = false;
        }
        _galaxyCanvas.QueueRedraw();
        MarkDirty();
        SetStatus(removedStars == 0
            ? "Star type removed."
            : $"Star type and {removedStars} star(s) removed.");
    }

    private void UpdateStarTypeName(int index, string name)
    {
        var current = _galaxy.StarTypes[index];
        _galaxy.StarTypes[index] = new StarTypeDefinition
        {
            Id = current.Id,
            Name = name,
            DisplayColor = current.DisplayColor,
            ProductionValue = current.ProductionValue,
            Size = current.Size,
            ZCoordinate = current.ZCoordinate
        };
        RefreshStarTypeSelector();
        MarkDirty();
    }

    private void UpdateStarTypeColor(int index, Color color)
    {
        var current = _galaxy.StarTypes[index];
        _galaxy.StarTypes[index] = new StarTypeDefinition
        {
            Id = current.Id,
            Name = current.Name,
            DisplayColor = ToHtmlColor(color),
            ProductionValue = current.ProductionValue,
            Size = current.Size,
            ZCoordinate = current.ZCoordinate
        };
        _galaxyCanvas?.QueueRedraw();
        MarkDirty();
    }

    private void UpdateStarTypeSize(int index, StarSize size)
    {
        var current = _galaxy.StarTypes[index];
        _galaxy.StarTypes[index] = new StarTypeDefinition
        {
            Id = current.Id,
            Name = current.Name,
            DisplayColor = current.DisplayColor,
            ProductionValue = current.ProductionValue,
            Size = size,
            ZCoordinate = current.ZCoordinate
        };
        _galaxyCanvas.QueueRedraw();
        MarkDirty();
    }

    private void RefreshStarTypeSelector()
    {
        if (_starTypeSelector == null)
        {
            return;
        }

        var selectedIndex = _starTypeSelector.Selected;
        _starTypeSelector.Clear();
        foreach (var starType in _galaxy.StarTypes)
        {
            _starTypeSelector.AddItem(string.IsNullOrWhiteSpace(starType.Name) ? "(unnamed)" : starType.Name);
        }

        _starTypeSelector.Disabled = _galaxy.StarTypes.Count == 0;
        if (_galaxy.StarTypes.Count > 0)
        {
            _starTypeSelector.Select(Math.Clamp(selectedIndex, 0, _galaxy.StarTypes.Count - 1));
        }
    }

    private void RequestGridSize(int rows, int columns)
    {
        var affectedStars = CountStarsOutsideGrid(rows, columns);
        if (affectedStars == 0)
        {
            ApplyGridSize(rows, columns);
            return;
        }

        var dialog = new ConfirmationDialog
        {
            Title = "Resize galaxy?",
            DialogText = $"This resize removes {affectedStars} star(s) from sectors outside the new grid. Continue?"
        };
        dialog.Confirmed += () =>
        {
            ApplyGridSize(rows, columns);
            dialog.QueueFree();
        };
        dialog.Canceled += () =>
        {
            SyncGridInputs();
            dialog.QueueFree();
        };
        AddChild(dialog);
        dialog.PopupCentered();
    }

    private int CountStarsOutsideGrid(int rows, int columns)
    {
        return _galaxy.Stars.Count(star =>
        {
            var sector = _galaxy.Sectors.FirstOrDefault(candidate => candidate.Id == star.SectorId);
            return sector == null || sector.Row >= rows || sector.Column >= columns;
        });
    }

    private void ApplyGridSize(int rows, int columns)
    {
        var removedStars = _galaxy.Stars.RemoveAll(star =>
        {
            var sector = _galaxy.Sectors.FirstOrDefault(candidate => candidate.Id == star.SectorId);
            return sector == null || sector.Row >= rows || sector.Column >= columns;
        });

        _galaxy.Rows = rows;
        _galaxy.Columns = columns;
        RebuildSectors();

        if (_selectedRow >= rows || _selectedColumn >= columns)
        {
            _selectedRow = -1;
            _selectedColumn = -1;
            _addStarButton.Disabled = true;
            _starForm.Visible = false;
            UpdateSelectedSectorEditor();
        }
        else if (_selectedRow >= 0 && _selectedColumn >= 0)
        {
            UpdateSelectedSectorEditor();
        }

        if (!string.IsNullOrEmpty(_editingStarId)
            && !_galaxy.Stars.Exists(star => star.Id == _editingStarId))
        {
            _editingStarId = string.Empty;
            _starForm.Visible = false;
        }

        SyncGridInputs();
        _galaxyCanvas.QueueRedraw();
        MarkDirty();
        SetStatus(removedStars == 0
            ? $"Galaxy grid resized to {rows} x {columns}."
            : $"Galaxy grid resized; removed {removedStars} star(s) in deleted sectors.");
    }

    private void RebuildSectors()
    {
        var existingNames = _galaxy.Sectors.ToDictionary(sector => sector.Id, sector => sector.Name, StringComparer.Ordinal);
        _galaxy.Sectors.Clear();
        for (var row = 0; row < _galaxy.Rows; row++)
        {
            for (var column = 0; column < _galaxy.Columns; column++)
            {
                var id = GetSectorId(row, column);
                var name = existingNames.TryGetValue(id, out var existingName)
                    ? existingName
                    : string.Empty;
                _galaxy.Sectors.Add(new SectorDefinition
                {
                    Id = id,
                    Name = name,
                    Row = row,
                    Column = column
                });
            }
        }
    }

    private void SyncGridInputs()
    {
        _syncingControls = true;
        _rowsInput.MaxValue = Math.Max(100, _galaxy.Rows);
        _columnsInput.MaxValue = Math.Max(100, _galaxy.Columns);
        _rowsInput.Value = _galaxy.Rows;
        _columnsInput.Value = _galaxy.Columns;
        _playerCountInput.Value = _players.Players.Count;
        _smallStarFontSizeInput.Value = _galaxy.SmallStarFontSizePercent;
        _mediumStarFontSizeInput.Value = _galaxy.MediumStarFontSizePercent;
        _largeStarFontSizeInput.Value = _galaxy.LargeStarFontSizePercent;
        _syncingControls = false;
    }

    private void OnSectorSelected(int row, int column)
    {
        _selectedRow = row;
        _selectedColumn = column;
        UpdateSelectedSectorEditor();
        UpdateAddStarButton();
        _galaxyCanvas.SelectedRow = row;
        _galaxyCanvas.SelectedColumn = column;
        _galaxyCanvas.QueueRedraw();
        if (_galaxy.StarTypes.Count == 0)
        {
            SetStatus("Add a star type before placing stars.");
        }
    }

    private void UpdateSelectedSectorEditor()
    {
        var sector = _galaxy.Sectors.Find(candidate =>
            candidate.Row == _selectedRow && candidate.Column == _selectedColumn);
        if (sector == null)
        {
            _sectorForm.Visible = false;
            _selectionLabel.Text = "Select a sector to add a star.";
            return;
        }

        _loadingSectorForm = true;
        _sectorNameInput.Text = sector.Name;
        _loadingSectorForm = false;
        _sectorForm.Visible = true;
        _selectionLabel.Text = string.IsNullOrWhiteSpace(sector.Name)
            ? $"Selected Sector {sector.Row + 1}, {sector.Column + 1}"
            : $"Selected Sector {sector.Name}";
    }

    private void OnSectorNameChanged(string text)
    {
        if (_loadingSectorForm)
        {
            return;
        }

        var uppercaseText = text.ToUpperInvariant();
        if (uppercaseText != text)
        {
            var caretColumn = _sectorNameInput.CaretColumn;
            _loadingSectorForm = true;
            _sectorNameInput.Text = uppercaseText;
            _sectorNameInput.CaretColumn = Math.Min(caretColumn, uppercaseText.Length);
            _loadingSectorForm = false;
            text = uppercaseText;
        }

        if (string.IsNullOrEmpty(text))
        {
            SetStatus("A sector designation must start with a letter.");
            return;
        }

        if (!char.IsLetter(text[0])
            || (text.Length == 2 && !char.IsLetterOrDigit(text[1])))
        {
            SetStatus("Use one or two characters: a letter, optionally followed by a letter or number.");
            return;
        }

        var current = _galaxy.Sectors.FindIndex(sector =>
            sector.Row == _selectedRow && sector.Column == _selectedColumn);
        if (current < 0)
        {
            return;
        }

        if (_galaxy.Sectors.Where((sector, index) => index != current)
            .Any(sector => string.Equals(sector.Name, text, StringComparison.OrdinalIgnoreCase)))
        {
            SetStatus($"Sector designation '{text}' is already in use.");
            return;
        }

        var existing = _galaxy.Sectors[current];
        _galaxy.Sectors[current] = new SectorDefinition
        {
            Id = existing.Id,
            Name = text,
            Color = existing.Color,
            Row = existing.Row,
            Column = existing.Column
        };
        _selectionLabel.Text = $"Selected Sector {text}";
        _galaxyCanvas.QueueRedraw();
        MarkDirty();
    }

    private void OnStarSelected(string starId)
    {
        var star = _galaxy.Stars.Find(candidate => candidate.Id == starId);
        if (star == null)
        {
            return;
        }

        var starTypeIndex = _galaxy.StarTypes.FindIndex(starType => starType.Id == star.StarTypeId);
        if (starTypeIndex < 0)
        {
            return;
        }

        var sector = _galaxy.Sectors.Find(candidate => candidate.Id == star.SectorId);
        if (sector == null)
        {
            return;
        }

        _selectedRow = sector.Row;
        _selectedColumn = sector.Column;
        UpdateSelectedSectorEditor();
        _galaxyCanvas.SelectedRow = sector.Row;
        _galaxyCanvas.SelectedColumn = sector.Column;
        _galaxyCanvas.QueueRedraw();
        UpdateAddStarButton();

        _editingStarId = star.Id;
        _starForm.Visible = true;
        _loadingStarForm = true;
        _starNameInput.Text = star.Name.ToUpperInvariant();
        _starXInput.Value = star.Position.X;
        _starYInput.Value = star.Position.Y;
        _starTypeSelector.Select(starTypeIndex);
        _starPopulationInput.ButtonPressed = star.HasPopulation;
        _starResourcesInput.ButtonPressed = star.HasResources;
        _starHomeInput.ButtonPressed = star.IsHomeStar;
        _loadingStarForm = false;
        _placeStarButton.Text = "Done";
        SetStarFormValidity(star.Name);
        SetStatus($"Editing '{star.Name}'.");
    }

    private void BeginAddStar()
    {
        _editingStarId = string.Empty;
        _starForm.Visible = true;
        _loadingStarForm = true;
        _starNameInput.Clear();
        _starXInput.Value = 0.5;
        _starYInput.Value = 0.5;
        _starPopulationInput.ButtonPressed = false;
        _starResourcesInput.ButtonPressed = false;
        _starHomeInput.ButtonPressed = false;
        RefreshStarTypeSelector();
        if (_galaxy.StarTypes.Count > 0)
        {
            _starTypeSelector.Select(0);
        }

        _loadingStarForm = false;
        _placeStarButton.Text = "Place Star";
        SetStarFormValidity(_starNameInput.Text);
        _starNameInput.GrabFocus();
    }

    private void SaveStar()
    {
        if (!string.IsNullOrEmpty(_editingStarId))
        {
            _editingStarId = string.Empty;
            _starForm.Visible = false;
            _placeStarButton.Text = "Place Star";
            SetStatus("Star changes applied.");
            return;
        }

        var name = _starNameInput.Text.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(name) || _selectedRow < 0 || _selectedColumn < 0)
        {
            return;
        }

        var starTypeIndex = (int)_starTypeSelector.Selected;
        if (starTypeIndex < 0 || starTypeIndex >= _galaxy.StarTypes.Count)
        {
            SetStatus("Select a star type before placing the star.");
            return;
        }

        if (string.IsNullOrWhiteSpace(_galaxy.StarTypes[starTypeIndex].Name))
        {
            SetStatus("Enter a name for the selected star type before placing the star.");
            return;
        }

        var star = new StarDefinition
        {
            Id = GetNextStarId(),
            Name = name,
            SectorId = GetSectorId(_selectedRow, _selectedColumn),
            StarTypeId = _galaxy.StarTypes[starTypeIndex].Id,
            HasPopulation = _starPopulationInput.ButtonPressed,
            HasResources = _starResourcesInput.ButtonPressed,
            IsHomeStar = _starHomeInput.ButtonPressed,
            Position = new PositionDefinition
            {
                X = (float)_starXInput.Value,
                Y = (float)_starYInput.Value
            }
        };
        _galaxy.Stars.Add(star);

        _galaxyCanvas.QueueRedraw();
        MarkDirty();
        var sector = _galaxy.Sectors.Find(candidate =>
            candidate.Row == _selectedRow && candidate.Column == _selectedColumn);
        var sectorName = sector?.Name ?? $"{_selectedRow + 1}, {_selectedColumn + 1}";
        SetStatus($"Added '{name}' to Sector {sectorName}.");
        _loadingStarForm = true;
        _starNameInput.Clear();
        _loadingStarForm = false;
        SetStarFormValidity(_starNameInput.Text);
        _starNameInput.GrabFocus();
    }

    private void SaveScenario()
    {
        if (!string.IsNullOrWhiteSpace(_scenarioFilePath))
        {
            SaveScenarioTo(_scenarioFilePath);
            return;
        }

        OpenScenarioFileDialog(save: true);
    }

    private void RequestLoadScenario()
    {
        if (!_isDirty && !_variantDirty)
        {
            OpenScenarioFileDialog(save: false);
            return;
        }

        var dialog = new ConfirmationDialog
        {
            Title = "Discard unsaved changes?",
            DialogText = "Loading another scenario will replace the current edits. Continue?"
        };
        dialog.Confirmed += () =>
        {
            dialog.QueueFree();
            OpenScenarioFileDialog(save: false);
        };
        dialog.Canceled += dialog.QueueFree;
        AddChild(dialog);
        dialog.PopupCentered();
    }

    private void OpenScenarioFileDialog(bool save, bool savingVariants = false)
    {
        var initialDirectory = Path.Combine(ProjectSettings.GlobalizePath("user://"), "Scenarios", "4000AD");
        try
        {
            Directory.CreateDirectory(initialDirectory);
        }
        catch (IOException exception)
        {
            SetStatus($"Could not open scenario folder: {exception.Message}");
            return;
        }
        catch (UnauthorizedAccessException exception)
        {
            SetStatus($"Could not open scenario folder: {exception.Message}");
            return;
        }

        var dialog = new FileDialog
        {
            Title = save ? "Save Scenario" : "Load Scenario",
            FileMode = save ? FileDialog.FileModeEnum.SaveFile : FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem,
            CurrentDir = initialDirectory,
            CurrentFile = "scenario.json"
        };
        dialog.AddFilter("*.json ; Scenario files");
        dialog.FileSelected += path =>
        {
            if (save)
            {
                SaveScenarioTo(path);
                if (savingVariants && !string.IsNullOrWhiteSpace(_variantScenarioFilePath))
                {
                    _variantDirty = false;
                    UpdateScenarioTitle();
                }
            }
            else
            {
                LoadScenarioFrom(path);
            }

            dialog.QueueFree();
        };
        dialog.Canceled += dialog.QueueFree;
        AddChild(dialog);
        dialog.PopupCenteredRatio(0.8f);
    }

    private void SaveScenarioTo(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
        {
            path = Path.ChangeExtension(path, ".json");
        }

        var data = new ScenarioData
        {
            Scenario = _scenarioDefinition,
            Galaxy = _galaxy,
            Players = _players,
            Rules = _rules,
            Theme = _theme,
            Variants = _variants
        };

        try
        {
            new ScenarioSaver().Save(path, data, _backgroundImageSourcePath);
            _scenarioFilePath = path;
            _variantScenarioFilePath = path;
            _scenarioDefinition = new ScenarioDefinition
            {
                SchemaVersion = _scenarioDefinition.SchemaVersion,
                Id = _scenarioDefinition.Id,
                Name = _scenarioDefinition.Name,
                GalaxyFile = $"{Path.GetFileNameWithoutExtension(path)}.galaxy.json",
                PlayersFile = $"{Path.GetFileNameWithoutExtension(path)}.players.json",
                RulesFile = $"{Path.GetFileNameWithoutExtension(path)}.rules.json",
                ThemeFile = $"{Path.GetFileNameWithoutExtension(path)}.theme.json",
                VariantsFile = $"{Path.GetFileNameWithoutExtension(path)}.variants.json"
            };
            _variantDirty = false;
            if (!string.IsNullOrWhiteSpace(_theme.BoardImage))
            {
                _backgroundImageSourcePath = Path.Combine(
                    Path.GetDirectoryName(Path.GetFullPath(path))!,
                    _theme.BoardImage);
            }
            _isDirty = false;
            UpdateScenarioTitle();
            SetStatus($"Saved scenario to {path}.");
        }
        catch (IOException exception)
        {
            SetStatus($"Could not save scenario: {exception.Message}");
        }
        catch (UnauthorizedAccessException exception)
        {
            SetStatus($"Could not save scenario: {exception.Message}");
        }
        catch (ArgumentException exception)
        {
            SetStatus($"Could not save scenario: {exception.Message}");
        }
    }

    private void ReturnToMainMenu()
    {
        if (!_isDirty && !_variantDirty)
        {
            OpenMainMenu();
            return;
        }

        var confirmation = new ConfirmationDialog
        {
            Title = "Unsaved Changes",
            DialogText = "Discard unsaved scenario or variant changes and return to the main menu?"
        };
        confirmation.Confirmed += OpenMainMenu;
        confirmation.Canceled += confirmation.QueueFree;
        AddChild(confirmation);
        confirmation.PopupCentered();
    }

    private void OpenMainMenu()
    {
        var error = GetTree().ChangeSceneToFile("res://Scenes/FrontEnd/MainMenu.tscn");
        if (error != Error.Ok)
        {
            SetStatus($"Could not open the main menu: {error}.");
        }
    }

    private void LoadScenarioFrom(string path)
    {
        ScenarioData scenario;
        try
        {
            scenario = new ScenarioLoader().Load(path);
        }
        catch (IOException exception)
        {
            SetStatus($"Could not load scenario: {exception.Message}");
            return;
        }
        catch (UnauthorizedAccessException exception)
        {
            SetStatus($"Could not load scenario: {exception.Message}");
            return;
        }
        catch (ArgumentException exception)
        {
            SetStatus($"Could not load scenario: {exception.Message}");
            return;
        }

        _scenarioDefinition = scenario.Scenario;
        _galaxy = scenario.Galaxy;
        _players = scenario.Players;
        _rules = scenario.Rules;
        _theme = scenario.Theme;
        _variants = scenario.Variants;
        _variantScenarioFilePath = path;
        _variantDirty = false;
        _syncingControls = true;
        _backgroundColorPicker.Color = ParseColor(_galaxy.BackgroundColor);
        _sectorLineColorPicker.Color = ParseColor(_galaxy.SectorLineColor);
        _syncingControls = false;
        _scenarioFilePath = path;
        _isDirty = false;
        _selectedRow = -1;
        _selectedColumn = -1;

        _galaxyCanvas.Galaxy = _galaxy;
        _galaxyCanvas.ResetView();
        _galaxyCanvas.TravelDistanceTestMode = false;
        _galaxyCanvas.TravelDistanceOriginStarId = string.Empty;
        _galaxyCanvas.SelectedRow = -1;
        _galaxyCanvas.SelectedColumn = -1;
        _travelDistanceModeButton.Text = "Travel Distance Test: Off";
        var backgroundImageLoaded = LoadBackgroundImageForScenario(path);
        _galaxyCanvas.QueueRedraw();
        _selectionLabel.Text = "Select a sector to add a star.";
        _starForm.Visible = false;
        _sectorForm.Visible = false;
        _starNameInput.Clear();
        _starPopulationInput.ButtonPressed = false;
        _starResourcesInput.ButtonPressed = false;
        _starHomeInput.ButtonPressed = false;
        _placeStarButton.Disabled = true;
        RebuildForceEditors();
        RebuildVariantSelector();
        SelectVariant(_variants.Variants.FirstOrDefault()?.Id ?? string.Empty);
        RebuildStarTypeEditors();
        RefreshStarTypeSelector();
        UpdateAddStarButton();
        SyncGridInputs();
        UpdateScenarioTitle();
        if (backgroundImageLoaded)
        {
            SetStatus($"Loaded scenario '{_scenarioDefinition.Name}'.");
        }
    }

    private void UpdateAddStarButton()
    {
        _addStarButton.Disabled = _selectedRow < 0 || _galaxy.StarTypes.Count == 0;
    }

    private void MarkDirty()
    {
        _isDirty = true;
        UpdateScenarioTitle();
        SetStatus("Unsaved changes.");
    }

    private void UpdateScenarioTitle()
    {
        if (_scenarioTitleLabel != null && _scenarioDefinition != null)
        {
            _scenarioTitleLabel.Text =
                $"4000 A.D. Scenario Editor - {_scenarioDefinition.Name}{(_isDirty || _variantDirty ? " *" : string.Empty)}";
        }
    }

    private void SetStarFormValidity(string text)
    {
        _placeStarButton.Disabled = string.IsNullOrWhiteSpace(text);
    }

    private void OnStarNameChanged(string text)
    {
        var uppercaseText = text.ToUpperInvariant();
        if (uppercaseText != text)
        {
            var caretColumn = _starNameInput.CaretColumn;
            _loadingStarForm = true;
            _starNameInput.Text = uppercaseText;
            _starNameInput.CaretColumn = Math.Min(caretColumn, uppercaseText.Length);
            _loadingStarForm = false;
            text = uppercaseText;
        }

        SetStarFormValidity(text);
        ApplyEditingStarForm();
    }

    private void ApplyEditingStarForm()
    {
        if (_loadingStarForm || string.IsNullOrEmpty(_editingStarId))
        {
            return;
        }

        var starIndex = _galaxy.Stars.FindIndex(star => star.Id == _editingStarId);
        var starTypeIndex = (int)_starTypeSelector.Selected;
        if (starIndex < 0 || starTypeIndex < 0 || starTypeIndex >= _galaxy.StarTypes.Count)
        {
            return;
        }

        var current = _galaxy.Stars[starIndex];
        _galaxy.Stars[starIndex] = new StarDefinition
        {
            Id = current.Id,
            Name = _starNameInput.Text.Trim(),
            SectorId = current.SectorId,
            StarTypeId = _galaxy.StarTypes[starTypeIndex].Id,
            HasPopulation = _starPopulationInput.ButtonPressed,
            HasResources = _starResourcesInput.ButtonPressed,
            IsHomeStar = _starHomeInput.ButtonPressed,
            Position = new PositionDefinition
            {
                X = (float)_starXInput.Value,
                Y = (float)_starYInput.Value
            }
        };
        _galaxyCanvas.QueueRedraw();
        MarkDirty();
    }

    private string GetNextStarId()
    {
        var index = 1;
        while (_galaxy.Stars.Any(star => star.Id == $"star-{index}"))
        {
            index++;
        }

        return $"star-{index}";
    }

    private static string GetSectorId(int row, int column) => $"sector-r{row + 1}-c{column + 1}";

    private static string GetDefaultColor(int index)
    {
        string[] colors = ["#E74C3C", "#3498DB", "#2ECC71", "#9B59B6"];
        return colors[index % colors.Length];
    }

    private static string GetDefaultForceColor(int index)
    {
        string[] colors = ["#E57373", "#C62828", "#81C784", "#2E7D32"];
        return colors[index % colors.Length];
    }

    private static Color ParseColor(string value)
    {
        if (value.Length == 7
            && value[0] == '#'
            && uint.TryParse(value.AsSpan(1), System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out var rgb))
        {
            return new Color(
                ((rgb >> 16) & 0xFF) / 255.0f,
                ((rgb >> 8) & 0xFF) / 255.0f,
                (rgb & 0xFF) / 255.0f);
        }

        return Colors.White;
    }

    private static string ToHtmlColor(Color color)
    {
        return $"#{Mathf.RoundToInt(color.R * 255):X2}{Mathf.RoundToInt(color.G * 255):X2}{Mathf.RoundToInt(color.B * 255):X2}";
    }

    private void SetStatus(string text)
    {
        if (_statusLabel != null)
        {
            _statusLabel.Text = text;
        }
    }
}
