using System;
using System.Collections.Generic;
using System.Globalization;
using Game;
using Game.Engine;
using Game.Scenarios;
using Godot;

namespace Game.ScenarioEditor;

public partial class GalaxyCanvas : Control
{
    private const int SectorNameFontSize = 12;
    private const int StarSectorNameFontSize = 7;
    private const float StarAttributeSymbolSize = 4;
    private const float StarAttributeStrokeWidth = 1.5f;
    private const float PopulationIndicatorStrokeWidth = 1.0f;
    private const float MinimumZoom = 0.5f;
    private const float MaximumZoom = 4.0f;
    private const float ZoomStep = 1.2f;
    private const float ZoomSmoothing = 16.0f;
    private const float TrackOuterPadding = 8.0f;
    private const float TrackBoardGap = 12.0f;
    private const float TrackAccessoryHeightMultiplier = 2.3804352f;
    private const float TrackLengthMultiplier = 1.05f;
    private const float TrackVerticalAdjustment = 0.04f;
    private const float ShipMarkerSizeMultiplier = 0.035f;
    private static readonly Color HyperspaceTrackBackgroundColor = new(0.7f, 0.7f, 0.7f);
    private static readonly Color DarkGray = new(0.25f, 0.25f, 0.25f);
    private static readonly Color WestHyperspaceAccessoryBackgroundColor = new(0.6f, 0.6f, 0.6f);
    private static readonly Color EastHyperspaceAccessoryBackgroundColor = new(0.35f, 0.35f, 0.35f);
    private static readonly Color EntrySpaceTextColor = new(0.65f, 0.65f, 0.65f);

    private float _zoom = 1.0f;
    private float _targetZoom = 1.0f;
    private Vector2 _panOffset = Vector2.Zero;
    private Vector2 _targetPanOffset = Vector2.Zero;
    private bool _isPanning;

    public GalaxyDefinition Galaxy { get; set; } = new();
    public GameState DisplayState { get; set; }
    public Texture2D BackgroundTexture { get; set; }
    public HashSet<string> AvailableGameOriginStarIds { get; set; } = new(StringComparer.Ordinal);
    public HashSet<string> AvailableGameDestinationStarIds { get; set; } = new(StringComparer.Ordinal);
    public string SelectedGameOriginStarId { get; set; } = string.Empty;
    public string SelectedGameDestinationStarId { get; set; } = string.Empty;
    public int SelectedRow { get; set; } = -1;
    public int SelectedColumn { get; set; } = -1;
    public bool TravelDistanceTestMode { get; set; }
    public string TravelDistanceOriginStarId { get; set; } = string.Empty;
    public bool ShowHyperspaceTracks { get; set; }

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
        if (ShowHyperspaceTracks)
        {
            DrawHyperspaceTrackBackground(gridRect, GetHyperspaceTrackMetrics(cellSize));
        }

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

        DrawRect(
            gridRect,
            ShowHyperspaceTracks ? DarkGray : lineColor,
            false,
            ShowHyperspaceTracks ? 3.0f : lineWidth);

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
        if (ShowHyperspaceTracks)
        {
            DrawHyperspaceTracks(gridRect, GetHyperspaceTrackMetrics(cellSize));
        }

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
        if (!ShowHyperspaceTracks)
        {
            var cellSize = Math.Min(Size.X / columns, Size.Y / rows);
            var gridSize = new Vector2(cellSize * columns, cellSize * rows);
            return new Rect2((Size - gridSize) / 2, gridSize);
        }

        var cellSizeWithTracks = Math.Min(Size.X / columns, Size.Y / rows);
        for (var iteration = 0; iteration < 12; iteration++)
        {
            var metrics = GetHyperspaceTrackMetrics(cellSizeWithTracks);
            var totalWidth = columns * cellSizeWithTracks + 2 * metrics.OuterMargin;
            var totalHeight = rows * cellSizeWithTracks + 2 * metrics.OuterMargin;
            var scale = Math.Min(Size.X / totalWidth, Size.Y / totalHeight);
            if (scale >= 0.9999f)
            {
                break;
            }

            cellSizeWithTracks *= scale;
        }

        var trackMetrics = GetHyperspaceTrackMetrics(cellSizeWithTracks);
        var contentSize = new Vector2(
            columns * cellSizeWithTracks + 2 * trackMetrics.OuterMargin,
            rows * cellSizeWithTracks + 2 * trackMetrics.OuterMargin);
        var gridPosition = (Size - contentSize) / 2
            + new Vector2(trackMetrics.OuterMargin, trackMetrics.OuterMargin);
        return new Rect2(
            gridPosition,
            new Vector2(columns * cellSizeWithTracks, rows * cellSizeWithTracks));
    }

    private HyperspaceTrackMetrics GetHyperspaceTrackMetrics(float cellSize)
    {
        var gap = Math.Max(3.0f, Galaxy.SectorLineWidth);
        var coreLength = 3 * cellSize * TrackLengthMultiplier;
        // Entry Space, seven squares, and seven gaps fill exactly three sectors.
        var squareSize = Math.Max(1.0f, (coreLength - 7 * gap) / 8.2f);
        var numberGap = gap;
        var originalNumberFontSize = Math.Max(12, Mathf.RoundToInt(squareSize * 0.65f));
        var numberFontSize = Math.Max(6, Mathf.RoundToInt(originalNumberFontSize / 2.0f));
        var numberWidth = ThemeDB.FallbackFont
            .GetStringSize("7", HorizontalAlignment.Left, -1, numberFontSize)
            .X;
        var accessoryGap = gap * 5;
        var accessoryHeight = squareSize * TrackAccessoryHeightMultiplier;
        var outerMargin = TrackBoardGap
            + squareSize
            + numberGap
            + numberWidth
            + TrackOuterPadding;

        return new HyperspaceTrackMetrics(
            squareSize,
            gap,
            numberGap,
            numberFontSize,
            numberWidth,
            accessoryGap,
            accessoryHeight,
            coreLength,
            outerMargin);
    }

    private void DrawHyperspaceTrackBackground(Rect2 gridRect, HyperspaceTrackMetrics metrics)
    {
        var outerRect = new Rect2(
            gridRect.Position - Vector2.One * metrics.OuterMargin,
            gridRect.Size + Vector2.One * metrics.OuterMargin * 2);
        DrawRect(outerRect, HyperspaceTrackBackgroundColor);
    }

    private void DrawHyperspaceTracks(Rect2 gridRect, HyperspaceTrackMetrics metrics)
    {
        for (var quarterTurns = 0; quarterTurns < 4; quarterTurns++)
        {
            // South, west, north, and east players use the west, north, east, and south tracks.
            var rotation = quarterTurns * Mathf.Pi / 2;
            var pivot = GetTrackPivot(gridRect, metrics, quarterTurns);
            var hasLabelBox = quarterTurns is 0 or 2;
            DrawPlayerHyperspaceTrack(
                metrics,
                pivot,
                rotation,
                hasLabelBox);
        }

        SetMapTransform();
        DrawWarpJourneys(gridRect, metrics);
        SetMapTransform();
    }

    private void DrawWarpJourneys(Rect2 gridRect, HyperspaceTrackMetrics metrics)
    {
        if (DisplayState == null)
        {
            return;
        }

        var cellSize = gridRect.Size.X / Math.Max(1, Galaxy.Columns);
        foreach (var journey in DisplayState.WarpJourneys)
        {
            if (journey.TravelTimeTurns == 1)
            {
                continue;
            }

            var forceIndex = DisplayState.Forces.FindIndex(force => force.Id == journey.OwnerForceId);
            if (forceIndex is < 0 or > 3)
            {
                throw new InvalidOperationException(
                    $"Warp journey '{journey.Id}' references unknown force '{journey.OwnerForceId}'.");
            }

            if (journey.HyperspaceLevel is < 1 or > 7)
            {
                throw new InvalidOperationException(
                    $"Warp journey '{journey.Id}' has invalid hyperspace level {journey.HyperspaceLevel}.");
            }

            var quarterTurns = forceIndex;
            var trackRotation = quarterTurns * Mathf.Pi / 2;
            var pivot = GetTrackPivot(gridRect, metrics, quarterTurns);
            var squareY = pivot.Y - metrics.CoreLength / 2
                + (7 - journey.HyperspaceLevel) * (metrics.SquareSize + metrics.Gap);
            var squareCenter = pivot + (
                new Vector2(pivot.X, squareY + metrics.SquareSize / 2) - pivot
            ).Rotated(trackRotation);

            var markerSize = new Vector2(metrics.SquareSize * 0.72f, metrics.SquareSize * 0.66f);
            var markerBounds = new Rect2(squareCenter - markerSize / 2, markerSize);
            var origin = Galaxy.Stars.Find(star => star.Id == journey.OriginStarId);
            var sector = origin == null
                ? null
                : Galaxy.Sectors.Find(candidate => candidate.Id == origin.SectorId);
            var holeIndex = -1;
            if (sector?.Name.Length == 1)
            {
                var letter = char.ToLowerInvariant(sector.Name[0]);
                if (letter is >= 'a' and <= 'l')
                {
                    holeIndex = letter - 'a';
                }
            }

            var force = DisplayState.Forces[forceIndex];
            var markerRotation = trackRotation + Mathf.Pi / 2;
            GamePieceRenderer.DrawWarpMarker(
                this,
                markerBounds,
                HyperspaceTrackBackgroundColor,
                GetViewOrigin(),
                _zoom,
                holeIndex,
                ParseColor(force.Color, Colors.White),
                markerRotation);

            var shipStacks = new List<(Color Color, int ShipCount)>();
            foreach (var stack in journey.ShipStacks)
            {
                var stackForce = DisplayState.Forces.Find(candidate => candidate.Id == stack.ForceId)
                    ?? throw new InvalidOperationException(
                        $"Warp journey '{journey.Id}' references unknown ship force '{stack.ForceId}'.");
                shipStacks.Add((ParseColor(stackForce.Color, Colors.White), stack.ShipCount));
            }

            GamePieceRenderer.DrawWarpShipMarkers(
                this,
                markerBounds,
                shipStacks,
                cellSize * ShipMarkerSizeMultiplier,
                markerRotation);
        }
    }

    private Vector2 GetTrackPivot(
        Rect2 gridRect,
        HyperspaceTrackMetrics metrics,
        int quarterTurns)
    {
        return quarterTurns switch
        {
            0 => new Vector2(
                gridRect.Position.X - TrackBoardGap - metrics.NumberGap
                    - metrics.NumberWidth - metrics.SquareSize / 2,
                gridRect.GetCenter().Y
                    + metrics.CoreLength * TrackVerticalAdjustment
                    + metrics.SquareSize),
            1 => new Vector2(
                gridRect.GetCenter().X,
                gridRect.Position.Y - TrackBoardGap - metrics.NumberGap
                    - metrics.NumberWidth - metrics.SquareSize / 2),
            2 => new Vector2(
                gridRect.End.X + TrackBoardGap + metrics.NumberGap
                    + metrics.NumberWidth + metrics.SquareSize / 2,
                gridRect.GetCenter().Y
                    - metrics.CoreLength * TrackVerticalAdjustment
                    - metrics.SquareSize),
            _ => new Vector2(
                gridRect.GetCenter().X,
                gridRect.End.Y + TrackBoardGap + metrics.NumberGap
                    + metrics.NumberWidth + metrics.SquareSize / 2)
        };
    }

    private void DrawPlayerHyperspaceTrack(
        HyperspaceTrackMetrics metrics,
        Vector2 pivot,
        float rotation,
        bool hasLabelBox)
    {
        var squareX = pivot.X - metrics.SquareSize / 2;
        var trackTop = pivot.Y - metrics.CoreLength / 2;
        if (hasLabelBox)
        {
            var label = new Rect2(
                squareX,
                trackTop - metrics.AccessoryGap - metrics.AccessoryHeight,
                metrics.SquareSize,
                metrics.AccessoryHeight);
            var backgroundColor = Mathf.IsEqualApprox(rotation, Mathf.Pi)
                ? EastHyperspaceAccessoryBackgroundColor
                : WestHyperspaceAccessoryBackgroundColor;
            DrawHyperspaceAccessory(RotateRectAround(label, pivot, rotation), backgroundColor);
            if (Mathf.IsZeroApprox(rotation))
            {
                DrawWestTrackLabel(label, pivot, rotation);
            }
            else if (Mathf.IsEqualApprox(rotation, Mathf.Pi))
            {
                DrawEastTrackLabel(label, pivot, rotation);
            }
        }

        for (var number = 7; number >= 1; number--)
        {
            var y = trackTop + (7 - number) * (metrics.SquareSize + metrics.Gap);
            var square = new Rect2(squareX, y, metrics.SquareSize, metrics.SquareSize);
            DrawHyperspaceSquare(
                square,
                number,
                metrics,
                pivot,
                rotation);
        }

        var entryY = trackTop + 7 * (metrics.SquareSize + metrics.Gap);
        DrawEntrySpace(
            new Rect2(
                squareX,
                entryY,
                metrics.SquareSize,
                metrics.SquareSize * 1.2f),
            metrics.SquareSize,
            pivot,
            rotation);
    }

    private void DrawEntrySpace(
        Rect2 rect,
        float squareSize,
        Vector2 center,
        float rotation)
    {
        DrawRect(RotateRectAround(rect, center, rotation), Colors.Black);
        var font = ThemeDB.FallbackFont;
        var leftWidth = rect.Size.X * 0.4f;
        var padding = Math.Max(1.0f, squareSize * 0.035f);
        var dividerX = rect.Position.X + leftWidth;
        var arrowFontSize = Math.Max(6, Mathf.RoundToInt(rect.Size.Y * 0.5f));
        var arrowWidth = font.GetStringSize("↑", HorizontalAlignment.Left, -1, arrowFontSize).X;
        const float arrowHorizontalScale = 0.6f;
        var arrowMargin = arrowWidth * arrowHorizontalScale / 2 + padding * 0.2f;
        var englishWidth = leftWidth - padding - arrowMargin;
        var frenchWidth = rect.Size.X - leftWidth - padding - arrowMargin;
        var fontSize = Math.Max(4, Mathf.RoundToInt(squareSize * 0.22f));
        while (fontSize > 4
               && (Math.Max(
                       font.GetStringSize("ENTRY", HorizontalAlignment.Left, -1, fontSize).X,
                       font.GetStringSize("SPACE", HorizontalAlignment.Left, -1, fontSize).X) > englishWidth
                   || Math.Max(
                       font.GetStringSize("ENTRÉE", HorizontalAlignment.Left, -1, fontSize).X,
                       font.GetStringSize("D'ESPACE", HorizontalAlignment.Left, -1, fontSize).X) > frenchWidth))
        {
            fontSize--;
        }

        var lineAdvance = fontSize * 0.9f;
        var firstBaseline = rect.Position.Y + rect.Size.Y * 0.34f
            - lineAdvance - font.GetDescent(fontSize);
        var englishFirstWidth = font.GetStringSize("ENTRY", HorizontalAlignment.Left, -1, fontSize).X;
        DrawTrackString(
            font,
            new Vector2(dividerX - arrowMargin - englishFirstWidth, firstBaseline),
            "ENTRY",
            fontSize,
            EntrySpaceTextColor,
            center,
            rotation);
        DrawTrackString(
            font,
            new Vector2(
                dividerX - arrowMargin
                    - font.GetStringSize("SPACE", HorizontalAlignment.Left, -1, fontSize).X,
                firstBaseline + lineAdvance),
            "SPACE",
            fontSize,
            EntrySpaceTextColor,
            center,
            rotation);
        DrawTrackString(
            font,
            new Vector2(dividerX + arrowMargin, firstBaseline),
            "ENTRÉE",
            fontSize,
            EntrySpaceTextColor,
            center,
            rotation);
        DrawTrackString(
            font,
            new Vector2(dividerX + arrowMargin, firstBaseline + lineAdvance),
            "D'ESPACE",
            fontSize,
            EntrySpaceTextColor,
            center,
            rotation);

        var arrowBaseline = rect.Position.Y + rect.Size.Y * 0.55f
            - font.GetDescent(arrowFontSize);
        DrawTrackString(
            font,
            new Vector2(dividerX - arrowWidth * arrowHorizontalScale / 2, arrowBaseline),
            "↑",
            arrowFontSize,
            EntrySpaceTextColor,
            center,
            rotation,
            arrowHorizontalScale);
    }

    private void DrawHyperspaceSquare(
        Rect2 rect,
        int number,
        HyperspaceTrackMetrics metrics,
        Vector2 center,
        float rotation)
    {
        DrawRect(RotateRectAround(rect, center, rotation), Colors.Black);
        var font = ThemeDB.FallbackFont;
        var text = number.ToString();
        var textWidth = font
            .GetStringSize(text, HorizontalAlignment.Left, -1, metrics.NumberFontSize)
            .X;
        var textX = rect.End.X + metrics.NumberGap
            + (metrics.NumberWidth - textWidth) / 2;
        var baselineY = rect.GetCenter().Y
            + (font.GetAscent(metrics.NumberFontSize) - font.GetDescent(metrics.NumberFontSize)) / 2;
        DrawTrackString(
            font,
            new Vector2(textX, baselineY),
            text,
            metrics.NumberFontSize,
            Colors.Black,
            center,
            rotation);
    }

    private void DrawHyperspaceAccessory(Rect2 rect, Color backgroundColor)
    {
        DrawRect(rect, backgroundColor);
        DrawRect(rect, Colors.Black, false, 2.5f);
    }

    private void DrawWestTrackLabel(Rect2 label, Vector2 trackCenter, float trackRotation)
    {
        var font = ThemeDB.FallbackFont;
        var layoutWidth = label.Size.Y;
        var layoutHeight = label.Size.X;
        var margin = layoutWidth * 0.04f;
        const string title = "4000 A.D.";
        var titleFontSize = Math.Max(4, Mathf.RoundToInt(layoutHeight * 0.34f));
        var titleStartMargin = margin;
        var titleWidths = new float[title.Length];
        var titleNaturalWidth = 0.0f;
        for (var index = 0; index < title.Length; index++)
        {
            titleWidths[index] = font.GetStringSize(
                title[index].ToString(),
                HorizontalAlignment.Left,
                -1,
                titleFontSize).X;
            titleNaturalWidth += titleWidths[index];
        }
        var titleGap = (layoutWidth - titleStartMargin - margin - titleNaturalWidth) / (title.Length - 1);
        var titleX = titleStartMargin;
        var titleRegionHeight = layoutHeight * 0.38f;
        var titleBaseline = titleRegionHeight * 0.88f;
        for (var index = 0; index < title.Length; index++)
        {
            DrawWestTrackLabelString(
                label,
                font,
                new Vector2(titleX, titleBaseline),
                title[index].ToString(),
                titleFontSize,
                trackCenter,
                trackRotation);
            titleX += titleWidths[index] + titleGap;
        }

        var bodyTop = titleRegionHeight;
        var bodyHeight = layoutHeight - bodyTop;
        var englishFirstLine = "AN INTERSTELLAR";
        var englishSecondLine = "CONFLICT GAME";
        var frenchFirstLine = "LA GUERRE";
        var frenchSecondLine = "DES ASTRES";
        var contentWidth = layoutWidth - 2 * margin;
        var columnGap = contentWidth * 0.035f;
        var columnWidth = contentWidth - columnGap;
        var englishWidth = columnWidth * 0.6f;
        var frenchWidth = columnWidth - englishWidth;
        var bodyFontSize = Math.Max(4, titleFontSize / 2);
        while (bodyFontSize > 4
               && (Math.Max(
                       font.GetStringSize(englishFirstLine, HorizontalAlignment.Left, -1, bodyFontSize).X,
                       font.GetStringSize(englishSecondLine, HorizontalAlignment.Left, -1, bodyFontSize).X) > englishWidth
                   || Math.Max(
                       font.GetStringSize(frenchFirstLine, HorizontalAlignment.Left, -1, bodyFontSize).X,
                       font.GetStringSize(frenchSecondLine, HorizontalAlignment.Left, -1, bodyFontSize).X) > frenchWidth))
        {
            bodyFontSize--;
        }

        var lineAdvance = bodyFontSize * 1.2f;
        var firstBaseline = bodyTop + (bodyHeight - lineAdvance * 2) / 2
            + font.GetAscent(bodyFontSize);
        var secondBaseline = firstBaseline + lineAdvance;
        var englishX = margin;
        var frenchX = margin + englishWidth + columnGap;
        DrawWestTrackLabelString(
            label, font, new Vector2(englishX, firstBaseline), englishFirstLine,
            bodyFontSize, trackCenter, trackRotation);
        DrawWestTrackLabelString(
            label, font, new Vector2(englishX, secondBaseline), englishSecondLine,
            bodyFontSize, trackCenter, trackRotation);
        DrawWestTrackLabelString(
            label, font, new Vector2(frenchX, firstBaseline), frenchFirstLine,
            bodyFontSize, trackCenter, trackRotation);
        DrawWestTrackLabelString(
            label, font, new Vector2(frenchX, secondBaseline), frenchSecondLine,
            bodyFontSize, trackCenter, trackRotation);
    }

    private void DrawEastTrackLabel(Rect2 label, Vector2 trackCenter, float trackRotation)
    {
        var font = ThemeDB.FallbackFont;
        var layoutWidth = label.Size.Y;
        var layoutHeight = label.Size.X;
        var regionStart = layoutWidth * 0.02f;
        var regionEnd = layoutWidth;
        var contentWidth = regionEnd - regionStart;
        var columnGap = contentWidth * 0.035f;
        var columnWidth = contentWidth - columnGap;
        var englishWidth = columnWidth * 0.4f;
        var frenchWidth = columnWidth - englishWidth;
        var bodyFontSize = Math.Max(4, Mathf.RoundToInt(layoutHeight * 0.17f));
        while (bodyFontSize > 4
               && (Math.Max(
                       font.GetStringSize("HOME", HorizontalAlignment.Left, -1, bodyFontSize).X,
                       font.GetStringSize("STARS", HorizontalAlignment.Left, -1, bodyFontSize).X) > englishWidth
                   || Math.Max(
                       font.GetStringSize("ÉTOILES", HorizontalAlignment.Left, -1, bodyFontSize).X,
                       font.GetStringSize("NATIONALES", HorizontalAlignment.Left, -1, bodyFontSize).X) > frenchWidth))
        {
            bodyFontSize--;
        }

        var englishX = regionStart;
        var frenchX = regionStart + englishWidth + columnGap;
        var bodyLineAdvance = bodyFontSize * 1.2f;
        var titleLeftMargin = layoutHeight * 0.04f;
        var titleFirstBaseline = titleLeftMargin
            + font.GetAscent(bodyFontSize);
        var titleSecondBaseline = titleFirstBaseline + bodyLineAdvance;

        foreach (var (text, baseline) in new[]
                 {
                     ("HOME", titleFirstBaseline),
                     ("STARS", titleSecondBaseline)
                 })
        {
            DrawWestTrackLabelString(
                label,
                font,
                new Vector2(englishX, baseline),
                text,
                bodyFontSize,
                trackCenter,
                trackRotation,
                HorizontalAlignment.Right,
                englishWidth);
        }

        DrawWestTrackLabelString(
            label, font, new Vector2(frenchX, titleFirstBaseline), "ÉTOILES",
            bodyFontSize, trackCenter, trackRotation);
        DrawWestTrackLabelString(
            label, font, new Vector2(frenchX, titleSecondBaseline), "NATIONALES",
            bodyFontSize, trackCenter, trackRotation);

        var basePlayerFontSize = Math.Max(4, bodyFontSize / 2);
        var testFontSize = Math.Max(4, Mathf.RoundToInt(basePlayerFontSize * 0.8f));
        var starFontSize = Math.Max(4, Mathf.RoundToInt(basePlayerFontSize * 0.75f));
        var testLineBaseline = layoutHeight * 0.55f;
        var testLineAdvance = testFontSize * 1.1f;
        var testHalfWidth = layoutWidth / 2;
        var secondHalfMargin = testHalfWidth * 0.1f;
        foreach (var (text, halfIndex, lineIndex) in new[]
                 {
                     ("4 PLAYERS", 0, 0),
                     ("3 PLAYERS", 1, 0),
                     ("4 PERSONNES", 0, 1),
                     ("3 PERSONNES", 1, 1)
                 })
        {
            var x = halfIndex == 0 ? 0 : testHalfWidth + secondHalfMargin;
            DrawWestTrackLabelString(
                label,
                font,
                new Vector2(x, testLineBaseline + lineIndex * testLineAdvance),
                text,
                testFontSize,
                trackCenter,
                trackRotation,
                halfIndex == 0 ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                halfIndex == 0 ? testHalfWidth : -1);
        }

        foreach (var (text, halfIndex) in new[]
                 {
                     ("ALGOL", 0),
                     ("REGULUS", 1)
                 })
        {
            var x = halfIndex == 0 ? 0 : testHalfWidth + secondHalfMargin;
            DrawWestTrackLabelString(
                label,
                font,
                new Vector2(x, testLineBaseline + testLineAdvance * 2),
                text,
                starFontSize,
                trackCenter,
                trackRotation,
                halfIndex == 0 ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                halfIndex == 0 ? testHalfWidth : -1);
        }

        foreach (var (text, halfIndex) in new[]
                 {
                     ("REGULUS", 0),
                     ("MIRA", 1)
                 })
        {
            var x = halfIndex == 0 ? 0 : testHalfWidth + secondHalfMargin;
            DrawWestTrackLabelString(
                label,
                font,
                new Vector2(x, testLineBaseline + testLineAdvance * 3),
                text,
                starFontSize,
                trackCenter,
                trackRotation,
                halfIndex == 0 ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                halfIndex == 0 ? testHalfWidth : -1);
        }

        foreach (var (text, halfIndex) in new[]
                 {
                     ("PAVO", 0),
                     ("ANTARES", 1)
                 })
        {
            var textWidth = font.GetStringSize(text, HorizontalAlignment.Left, -1, starFontSize).X;
            var x = halfIndex == 0
                ? testHalfWidth - textWidth
                : testHalfWidth + secondHalfMargin;
            DrawWestTrackLabelString(
                label,
                font,
                new Vector2(x, testLineBaseline + testLineAdvance * 4),
                text,
                starFontSize,
                trackCenter,
                trackRotation);
        }

        const string finalStarName = "ANTARES";
        DrawWestTrackLabelString(
            label,
            font,
            new Vector2(0, testLineBaseline + testLineAdvance * 5),
            finalStarName,
            starFontSize,
            trackCenter,
            trackRotation,
            HorizontalAlignment.Right,
            testHalfWidth);
    }

    private void DrawWestTrackLabelString(
        Rect2 label,
        Font font,
        Vector2 layoutPosition,
        string text,
        int fontSize,
        Vector2 trackCenter,
        float trackRotation,
        HorizontalAlignment alignment = HorizontalAlignment.Left,
        float width = -1)
    {
        var layoutCenter = new Vector2(label.Size.Y, label.Size.X) / 2;
        var labelPosition = label.GetCenter() + (layoutPosition - layoutCenter).Rotated(Mathf.Pi / 2);
        var rotatedPosition = trackCenter + (labelPosition - trackCenter).Rotated(trackRotation);
        var screenPosition = GetViewOrigin() + rotatedPosition * _zoom;
        DrawSetTransform(screenPosition, trackRotation + Mathf.Pi / 2, Vector2.One);
        DrawString(
            font,
            Vector2.Zero,
            text,
            alignment,
            width < 0 ? width : width * _zoom,
            Math.Max(1, Mathf.RoundToInt(fontSize * _zoom)),
            Colors.Black);
        SetMapTransform();
    }

    private static Rect2 RotateRectAround(Rect2 rect, Vector2 center, float rotation)
    {
        var rotatedCenter = center + (rect.GetCenter() - center).Rotated(rotation);
        var cosine = Mathf.Abs(Mathf.Cos(rotation));
        var sine = Mathf.Abs(Mathf.Sin(rotation));
        var rotatedSize = new Vector2(
            cosine * rect.Size.X + sine * rect.Size.Y,
            sine * rect.Size.X + cosine * rect.Size.Y);
        return new Rect2(rotatedCenter - rotatedSize / 2, rotatedSize);
    }

    private void DrawTrackString(
        Font font,
        Vector2 position,
        string text,
        int fontSize,
        Color color,
        Vector2 center,
        float rotation,
        float horizontalScale = 1.0f)
    {
        var rotatedPosition = center + (position - center).Rotated(rotation);
        var screenPosition = GetViewOrigin() + rotatedPosition * _zoom;
        DrawSetTransform(screenPosition, rotation, new Vector2(horizontalScale, 1));
        DrawString(
            font,
            Vector2.Zero,
            text,
            HorizontalAlignment.Left,
            -1,
            Math.Max(1, Mathf.RoundToInt(fontSize * _zoom)),
            color);
        SetMapTransform();
    }

    private void SetMapTransform() =>
        DrawSetTransform(GetViewOrigin(), 0, Vector2.One * _zoom);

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
            if (AvailableGameOriginStarIds.Contains(star.Id))
            {
                DrawCircle(position, radius + cellSize * 0.035f, Colors.LightGreen, false, 2, true);
            }

            if (AvailableGameDestinationStarIds.Contains(star.Id))
            {
                DrawCircle(position, radius + cellSize * 0.045f, Colors.Cyan, false, 2, true);
            }

            if (star.Id == SelectedGameOriginStarId)
            {
                DrawCircle(position, radius + cellSize * 0.055f, Colors.Gold, false, 2, true);
            }

            if (star.Id == SelectedGameDestinationStarId)
            {
                DrawCircle(position, radius + cellSize * 0.065f, Colors.Gold, false, 2, true);
            }

            DrawShipMarkers(star.Id, position, diameter, cellSize);
        }
    }

    private void DrawShipMarkers(string starId, Vector2 starPosition, float starDiameter, float cellSize)
    {
        if (DisplayState == null)
        {
            return;
        }

        var starState = DisplayState.Stars.Find(candidate => candidate.Id == starId);
        if (starState == null || starState.ShipStacks.Count == 0)
        {
            return;
        }

        var markers = new List<(Color Color, bool RepresentsFiveShips)>();
        foreach (var stack in starState.ShipStacks)
        {
            if (stack.ShipCount <= 0)
            {
                continue;
            }

            var force = DisplayState.Forces.Find(candidate => candidate.Id == stack.ForceId)
                ?? throw new InvalidOperationException(
                    $"Ship stack at star '{starId}' references unknown force '{stack.ForceId}'.");
            var forceColor = ParseColor(force.Color, Colors.White);
            if (string.Equals(starState.HomeForceId, stack.ForceId, StringComparison.Ordinal))
            {
                var fiveShipMarkers = stack.ShipCount <= 15
                    ? 0
                    : (stack.ShipCount - 15 + 4) / 5;
                var singleShipMarkers = stack.ShipCount - fiveShipMarkers * 5;
                for (var index = 0; index < fiveShipMarkers; index++)
                {
                    markers.Add((forceColor, true));
                }

                for (var index = 0; index < singleShipMarkers; index++)
                {
                    markers.Add((forceColor, false));
                }
            }
            else if (DisplayState.TurnNumber <= 1)
            {
                for (var index = 0; index < stack.ShipCount; index++)
                {
                    markers.Add((forceColor, false));
                }
            }
            else
            {
                var fiveShipMarkers = stack.ShipCount / 5;
                var singleShipMarkers = stack.ShipCount % 5;
                for (var index = 0; index < fiveShipMarkers; index++)
                {
                    markers.Add((forceColor, true));
                }

                for (var index = 0; index < singleShipMarkers; index++)
                {
                    markers.Add((forceColor, false));
                }
            }
        }

        if (markers.Count == 0)
        {
            return;
        }

        var markerSize = cellSize * ShipMarkerSizeMultiplier;
        var markerRadius = starDiameter / 2 + markerSize * 0.48f + cellSize * 0.008f;
        for (var index = 0; index < markers.Count; index++)
        {
            var angle = -Mathf.Pi / 2 + Mathf.Tau * index / markers.Count;
            var radial = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var markerCenter = starPosition + radial * markerRadius;
            var marker = markers[index];
            GamePieceRenderer.DrawShipMarker(
                this,
                markerCenter,
                markerSize,
                starPosition - markerCenter,
                marker.Color,
                marker.RepresentsFiveShips);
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

    private readonly record struct HyperspaceTrackMetrics(
        float SquareSize,
        float Gap,
        float NumberGap,
        int NumberFontSize,
        float NumberWidth,
        float AccessoryGap,
        float AccessoryHeight,
        float CoreLength,
        float OuterMargin);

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
