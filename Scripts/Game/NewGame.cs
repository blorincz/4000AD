using Godot;

public partial class NewGame : Control
{
    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var content = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(420, 0),
            Alignment = BoxContainer.AlignmentMode.Center
        };
        content.AddThemeConstantOverride("separation", 16);
        center.AddChild(content);

        var title = new Label
        {
            Text = "New Game",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 32);
        content.AddChild(title);

        var status = new Label
        {
            Text = "Game setup and play are not implemented yet.",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.Word
        };
        content.AddChild(status);

        var mainMenuButton = new Button
        {
            Text = "Main Menu",
            CustomMinimumSize = new Vector2(0, 44),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        mainMenuButton.Pressed += OpenMainMenu;
        content.AddChild(mainMenuButton);
    }

    private void OpenMainMenu()
    {
        var error = GetTree().ChangeSceneToFile("res://Scenes/FrontEnd/MainMenu.tscn");
        if (error != Error.Ok)
        {
            GD.PushError($"Could not open the main menu: {error}.");
        }
    }
}
