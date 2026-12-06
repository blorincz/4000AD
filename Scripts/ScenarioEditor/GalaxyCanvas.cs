using System;
using System.Globalization;
using Game.Scenarios;
using Godot;

namespace Game.ScenarioEditor;

public partial class GalaxyCanvas : Control
{
    private const int SectorNameFontSize = 12;
    private const int StarSectorNameFontSize = 9;
    private const float StarAttributeSymbolSize = 4;
    private const float StarAttributeStrokeWidth = 1.5f;
    private const float PopulationIndicatorStrokeWidth = 1.0f;
    private const float MinimumZoom = 0.5f;
    private const float MaximumZoom = 4.0f;
    private const float ZoomStep = 1.2f;
    private const float ZoomSmoothing = 16.0f;

    private float _zoom = 1.0f;
    private float _targetZoom = 1.0f;
    private Vector2 _panOffset = Vector2.Zero;
    private Vector2 _targetPanOffset = Vector2.Zero;
    private bool _isPanning;

    public GalaxyDefinition Galaxy { get; set; } = new();
    public Texture2D BackgroundTexture { get; set; }
    public int SelectedRow { get; set; } = -1;
    public int SelectedColumn { get; set; } = -1;
    public bool TravelDistanceTestMode { get; set; }
    public string TravelDistanceOriginStarId { get; set; } = string.Empty;

    public event Action<int, int> SectorSelected;
    public event Action<string> StarSelected;
    public event Action<string> TravelDistanceOriginSelected;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        SetProcess(false);
    }

    public override void _Process(double delta)
    {
        var blend = 1.0f - Mathf.Exp(-ZoomSmoothing * (float)delta);
        _zoom = Mathf.Lerp(_zoom, _targetZoom, blend);
        _panOffset = _panOffset.Lerp(_targetPanOffset, blend);

        if (Mathf.Abs(_zoom - _targetZoom) < 0.001f
            && _panOffset.DistanceTo(_targetPanOffset) < 0.05f)
        {
            _zoom = _targetZoom;
            _panOffset = _targetPanOffset;
            SetProcess(false);
        }

        QueueRedraw();
    }

    public override void _Input(InputEvent @event)
    {
        if (!_isPanning)
        {
            return;
        }

        if (@event is InputEventMouseMotion mouseMotion)
        {
            _panOffset += mouseMotion.Relative;
            _targetPanOffset += mouseMotion.Relative;
            QueueRedraw();
        }
        else if (@event is InputEventMouseButton
                 { ButtonIndex: MouseButton.Right, Pressed: false })
        {
            _isPanning = false;
        }
    }

    public void ResetView()
    {
        _zoom = 1.0f;
        _targetZoom = 1.0f;
        _panOffset = Vector2.Zero;
        _targetPanOffset = Vector2.Zero;
        SetProcess(false);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var rows = Math.Max(1, Galaxy.Rows);
        var columns = Math.Max(1, Galaxy.Columns);
        var gridRect = GetGridRect();
        var cellSize = gridRect.Size.X / columns;

        DrawRect(new Rect2(Vector2.Zero, Size), Colors.MidnightBlue);
        DrawSetTransform(GetViewOrigin(), 0, Vector2.One * _zoom);
        DrawRect(gridRect, ParseColor(Galaxy.BackgroundColor, Colors.MidnightBlue));
        if (BackgroundTexture != null)
        {
            DrawTextureRect(BackgroundTexture, gridRect, false);
        }

        var lineColor = ParseColor(Galaxy.SectorLineColor, Colors.Black);
        var lineWidth = Math.Max(1, Galaxy.SectorLineWidth);
        for (var column = 1; column < columns; column++)
        {
            var x = gridRect.Position.X + cellSize * column;
            DrawLine(new Vector2(x, gridRect.Position.Y), new Vector2(x, gridRect.End.Y), lineColor, lineWidth);
        }

        for (var row = 1; row < rows; row++)
        {
            var y = gridRect.Position.Y + cellSize * row;
            DrawLine(new Vector2(gridRect.Position.X, y), new Vector2(gridRect.End.X, y), lineColor, lineWidth);
        }

        DrawRect(gridRect, lineColor, false, lineWidth);

        if (SelectedRow >= 0 && SelectedRow < rows && SelectedColumn >= 0 && SelectedColumn < columns)
        {
            var selectedRect = new Rect2(
                gridRect.Position.X + SelectedColumn * cellSize + 3,
                gridRect.Position.Y + SelectedRow * cellSize + 3,
                cellSize - 6,
                cellSize - 6);
            DrawRect(selectedRect, Colors.White, false, 2);
        }

        DrawStars(gridRect.Position, cellSize);
        DrawSectorNames(gridRect.Position, cellSize);
        DrawTravelDistanceOverlays(gridRect.Position, cellSize);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton mouseEvent)
        {
            return;
        }

        if (mouseEvent.ButtonIndex == MouseButton.Right)
        {
            _isPanning = mouseEvent.Pressed;
            AcceptEvent();
            return;
        }

        if (!mouseEvent.Pressed)
        {
            return;
        }

        if (mouseEvent.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            ZoomAt(
                mouseEvent.Position,
                mouseEvent.ButtonIndex == MouseButton.WheelUp ? ZoomStep : 1.0f / ZoomStep);
            AcceptEvent();
            return;
        }

        if (mouseEvent.ButtonIndex != MouseButton.Left
            || Size.X <= 0
            || Size.Y <= 0
            || Galaxy.Columns <= 0
            || Galaxy.Rows <= 0)
        {
            return;
        }

        var gridRect = GetGridRect();
        var mapPosition = ScreenToMapPosition(mouseEvent.Position);
        if (!gridRect.HasPoint(mapPosition))
        {
            return;
        }

        var cellSize = gridRect.Size.X / Galaxy.Columns;
        if (TravelDistanceTestMode)
        {
            var selectedStar = FindStarAt(mapPosition, gridRect.Position, cellSize);
            if (selectedStar != null)
            {
                TravelDistanceOriginSelected?.Invoke(selectedStar.Id);
            }

            AcceptEvent();
            return;
        }

        var column = Math.Clamp((int)((mapPosition.X - gridRect.Position.X) / cellSize), 0, Galaxy.Columns - 1);
        var row = Math.Clamp((int)((mapPosition.Y - gridRect.Position.Y) / cellSize), 0, Galaxy.Rows - 1);
        SectorSelected?.Invoke(row, column);

        var clickedStar = FindStarAt(mapPosition, gridRect.Position, cellSize);
        if (clickedStar != null)
        {
            StarSelected?.Invoke(clickedStar.Id);
        }

        AcceptEvent();
    }

    private void ZoomAt(Vector2 position, float factor)
    {
        var center = Size / 2;
        var mapPosition = (position - center - _panOffset) / _zoom;
        var targetZoom = Math.Clamp(_targetZoom * factor, MinimumZoom, MaximumZoom);
        if (Mathf.IsEqualApprox(targetZoom, _targetZoom))
        {
            return;
        }

        _targetZoom = targetZoom;
        _targetPanOffset = position - center - mapPosition * _targetZoom;
        SetProcess(true);
    }

    private Vector2 GetViewOrigin() =>
        Size / 2 + _panOffset - Size / 2 * _zoom;

    private Vector2 ScreenToMapPosition(Vector2 screenPosition) =>
        (screenPosition - GetViewOrigin()) / _zoom;

    private Rect2 GetGridRect()
    {
        var rows = Math.Max(1, Galaxy.Rows);
        var columns = Math.Max(1, Galaxy.Columns);
        var cellSize = Math.Min(Size.X / columns, Size.Y / rows);
        var gridSize = new Vector2(cellSize * columns, cellSize * rows);
        return new Rect2((Size - gridSize) / 2, gridSize);
    }

    private void DrawStars(Vector2 gridOrigin, float cellSize)
    {
        foreach (var star in Galaxy.Stars)
        {
            var sector = Galaxy.Sectors.Find(candidate => candidate.Id == star.SectorId);
            var starType = Galaxy.StarTypes.Find(candidate => candidate.Id == star.StarTypeId);
            if (sector == null || starType == null)
            {
                continue;
            }

            var position = GetStarPosition(star, sector, starType, gridOrigin, cellSize);
            var diameter = GetStarDiameter(starType.Size, cellSize);
            var radius = diameter / 2;
            if (star.IsHomeStar)
            {
                var haloOffset = Math.Max(2, cellSize * 0.012f);
                var haloWidth = Math.Max(1, cellSize * 0.008f);
                DrawCircle(
                    position,
                    radius + haloOffset,
                    new Color(0.5f, 0.5f, 0.5f, 0.5f),
                    false,
                    haloWidth,
                    true);
            }

            DrawCircle(position, radius, ParseColor(starType.DisplayColor, Colors.White), true, -1, true);

            var fontSizePercent = starType.Size switch
            {
                StarSize.Small => Galaxy.SmallStarFontSizePercent,
                StarSize.Medium => Galaxy.MediumStarFontSizePercent,
                StarSize.Large => Galaxy.LargeStarFontSizePercent,
                _ => Galaxy.MediumStarFontSizePercent
            };
            var fontSize = Math.Max(1, Mathf.RoundToInt(diameter * fontSizePercent / 100.0f));
            DrawCenteredStarName(star.Name.ToUpperInvariant(), position + new Vector2(0, 1), fontSize);
            DrawSectorNameInStar(sector.Name, position, diameter);
            DrawStarAttributes(star, position, diameter);
        }
    }

    private void DrawSectorNames(Vector2 gridOrigin, float cellSize)
    {
        var font = ThemeDB.FallbackFont;
        var lineColor = ParseColor(Galaxy.SectorLineColor, Colors.Black);
        foreach (var sector in Galaxy.Sectors)
        {
            if (string.IsNullOrWhiteSpace(sector.Name))
            {
                continue;
            }

            var name = sector.Name.ToUpperInvariant();
            var textWidth = font.GetStringSize(name, HorizontalAlignment.Left, -1, SectorNameFontSize).X;
            var centerX = gridOrigin.X + (sector.Column + 0.5f) * cellSize;
            var baselineY = gridOrigin.Y + sector.Row * cellSize + cellSize * 0.025f
                + font.GetAscent(SectorNameFontSize);
            var position = new Vector2(centerX - textWidth / 2, baselineY);
            DrawMapString(font, position, name, SectorNameFontSize, lineColor);
        }
    }

    private void DrawTravelDistanceOverlays(Vector2 gridOrigin, float cellSize)
    {
        if (!TravelDistanceTestMode || string.IsNullOrEmpty(TravelDistanceOriginStarId))
        {
            return;
        }

        var origin = Galaxy.Stars.Find(star => star.Id == TravelDistanceOriginStarId);
        if (origin == null)
        {
            return;
        }

        var font = ThemeDB.FallbackFont;
        var fontSize = Math.Clamp(Mathf.RoundToInt(cellSize * 0.08f), 10, 18);
        foreach (var destination in Galaxy.Stars)
        {
            if (destination.Id == origin.Id)
            {
                continue;
            }

            var sector = Galaxy.Sectors.Find(candidate => candidate.Id == destination.SectorId);
            var starType = Galaxy.StarTypes.Find(candidate => candidate.Id == destination.StarTypeId);
            if (sector == null || starType == null)
            {
                continue;
            }

            var distance = TravelDistanceCalculator.Calculate(Galaxy, origin, destination).ToString();
            var textWidth = font.GetStringSize(distance, HorizontalAlignment.Left, -1, fontSize).X;
            var textHeight = font.GetAscent(fontSize) + font.GetDescent(fontSize);
            var center = GetStarPosition(destination, sector, starType, gridOrigin, cellSize);
            var labelSize = new Vector2(textWidth + 8, textHeight + 4);
            var labelRect = new Rect2(center - labelSize / 2, labelSize);
            DrawRect(labelRect, new Color(0, 0, 0, 0.78f));

            var baseline = center.Y + (font.GetAscent(fontSize) - font.GetDescent(fontSize)) / 2;
            DrawMapString(
                font,
                new Vector2(center.X - textWidth / 2, baseline),
                distance,
                fontSize,
                Colors.White);
        }
    }

    private void DrawSectorNameInStar(string sectorName, Vector2 center, float diameter)
    {
        if (string.IsNullOrWhiteSpace(sectorName))
        {
            return;
        }

        var name = sectorName.ToUpperInvariant();
        var font = ThemeDB.FallbackFont;
        var textWidth = font.GetStringSize(name, HorizontalAlignment.Left, -1, StarSectorNameFontSize).X;
        var lineColor = ParseColor(Galaxy.SectorLineColor, Colors.Black);
        var baselineY = center.Y - diameter / 2 + diameter * 0.02f + font.GetAscent(StarSectorNameFontSize);
        DrawMapString(
            font,
            new Vector2(center.X - textWidth / 2, baselineY),
            name,
            StarSectorNameFontSize,
            lineColor);
    }

    private void DrawStarAttributes(StarDefinition star, Vector2 center, float diameter)
    {
        if (!star.HasPopulation && !star.HasResources)
        {
            return;
        }

        var symbolSize = StarAttributeSymbolSize;
        const float gap = 2;
        var strokeWidth = StarAttributeStrokeWidth;
        var markerY = center.Y + diameter * 0.32f;
        var markerCount = (star.HasPopulation ? 1 : 0) + (star.HasResources ? 1 : 0);
        var totalWidth = markerCount * symbolSize + (markerCount - 1) * gap;
        var markerCenterX = center.X - totalWidth / 2 + symbolSize / 2;

        if (star.HasPopulation)
        {
            DrawCircle(
                new Vector2(markerCenterX, markerY),
                (symbolSize - PopulationIndicatorStrokeWidth) / 2,
                Colors.Black,
                false,
                PopulationIndicatorStrokeWidth,
                true);
            markerCenterX += symbolSize + gap;
        }

        if (star.HasResources)
        {
            DrawLine(
                new Vector2(markerCenterX - symbolSize / 2, markerY),
                new Vector2(markerCenterX + symbolSize / 2, markerY),
                Colors.Black,
                strokeWidth);
            DrawLine(
                new Vector2(markerCenterX, markerY - symbolSize / 2),
                new Vector2(markerCenterX, markerY + symbolSize / 2),
                Colors.Black,
                strokeWidth);
        }
    }

    private void DrawCenteredStarName(string name, Vector2 center, int fontSize)
    {
        var font = ThemeDB.FallbackFont;
        var firstSpace = name.IndexOf(' ');
        var secondLine = firstSpace < 0 ? string.Empty : name[(firstSpace + 1)..].Trim();
        var lines = string.IsNullOrEmpty(secondLine)
            ? new[] { name }
            : new[] { name[..firstSpace], secondLine };
        var lineAdvance = Math.Max(1, fontSize * 0.9f);
        var baselineY = center.Y + (font.GetAscent(fontSize) - font.GetDescent(fontSize)) / 2;
        baselineY -= lineAdvance * (lines.Length - 1) / 2;
        for (var index = 0; index < lines.Length; index++)
        {
            var textWidth = font.GetStringSize(lines[index], HorizontalAlignment.Left, -1, fontSize).X;
            var position = new Vector2(center.X - textWidth / 2, baselineY + lineAdvance * index);
            DrawMapString(font, position, lines[index], fontSize, Colors.Black);
        }
    }

    private void DrawMapString(Font font, Vector2 position, string text, int fontSize, Color color)
    {
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        DrawString(
            font,
            MapToScreenPosition(position),
            text,
            HorizontalAlignment.Left,
            -1,
            Math.Max(1, Mathf.RoundToInt(fontSize * _zoom)),
            color);
        DrawSetTransform(GetViewOrigin(), 0, Vector2.One * _zoom);
    }

    private Vector2 MapToScreenPosition(Vector2 mapPosition) =>
        GetViewOrigin() + mapPosition * _zoom;

    private StarDefinition FindStarAt(Vector2 position, Vector2 gridOrigin, float cellSize)
    {
        StarDefinition nearestStar = null;
        var nearestDistanceSquared = float.MaxValue;

        foreach (var star in Galaxy.Stars)
        {
            var sector = Galaxy.Sectors.Find(candidate => candidate.Id == star.SectorId);
            var starType = Galaxy.StarTypes.Find(candidate => candidate.Id == star.StarTypeId);
            if (sector == null || starType == null)
            {
                continue;
            }

            var starPosition = GetStarPosition(star, sector, starType, gridOrigin, cellSize);
            var distanceSquared = position.DistanceSquaredTo(starPosition);
            var hitRadius = GetStarDiameter(starType.Size, cellSize) / 2 + cellSize * 0.015f;
            if (distanceSquared <= hitRadius * hitRadius && distanceSquared < nearestDistanceSquared)
            {
                nearestStar = star;
                nearestDistanceSquared = distanceSquared;
            }
        }

        return nearestStar;
    }

    private static Vector2 GetStarPosition(
        StarDefinition star,
        SectorDefinition sector,
        StarTypeDefinition starType,
        Vector2 gridOrigin,
        float cellSize)
    {
        var diameter = GetStarDiameter(starType.Size, cellSize);
        var inset = diameter / 2 + cellSize * 0.02f;
        var availableSize = Math.Max(0, cellSize - inset * 2);
        return new Vector2(
            gridOrigin.X + sector.Column * cellSize + inset + availableSize * star.Position.X,
            gridOrigin.Y + sector.Row * cellSize + inset + availableSize * star.Position.Y);
    }

    private static float GetStarDiameter(StarSize size, float sectorSize)
    {
        var fraction = size switch
        {
            StarSize.Small => 0.12f,
            StarSize.Medium => 0.16f,
            StarSize.Large => 0.20f,
            _ => 0.16f
        };
        return sectorSize * fraction;
    }

    private static Color ParseColor(string value, Color fallback)
    {
        if (value.Length == 7
            && value[0] == '#'
            && uint.TryParse(value.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            return new Color(
                ((rgb >> 16) & 0xFF) / 255.0f,
                ((rgb >> 8) & 0xFF) / 255.0f,
                (rgb & 0xFF) / 255.0f);
        }

        return fallback;
    }
}
