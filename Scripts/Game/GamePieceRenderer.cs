using System;
using System.Collections.Generic;
using Godot;

namespace Game;

public static class GamePieceRenderer
{
    private const int WarpHoleCount = 12;
    private const int WarpOutlinePointCount = 48;
    private const float ShipHaloAlpha = 0.4f;

    private static readonly Vector2[] RegularShipShape =
    [
        new(0, -0.5f),
        new(-0.2f, -0.18f),
        new(-0.2f, 0.5f),
        new(0.2f, 0.5f),
        new(0.2f, -0.18f)
    ];

    private static readonly Vector2[] FiveShipShape =
    [
        new(0, -0.5f),
        new(-0.27f, -0.18f),
        new(-0.27f, 0.25f),
        new(-0.21f, 0.25f),
        new(-0.21f, 0.32f),
        new(-0.27f, 0.32f),
        new(-0.27f, 0.5f),
        new(0.27f, 0.5f),
        new(0.27f, 0.32f),
        new(0.21f, 0.32f),
        new(0.21f, 0.25f),
        new(0.27f, 0.25f),
        new(0.27f, -0.18f)
    ];

    private static readonly Vector2[] RegularShipNoseShape =
    [
        new(0, -0.5f),
        new(-0.2f, -0.18f),
        new(0.2f, -0.18f)
    ];

    private static readonly Vector2[] FiveShipNoseShape =
    [
        new(0, -0.5f),
        new(-0.27f, -0.18f),
        new(0.27f, -0.18f)
    ];

    public static void DrawShipMarker(
        CanvasItem canvas,
        Vector2 center,
        float size,
        Vector2 directionToStar,
        Color color,
        bool representsFiveShips = false)
    {
        ArgumentNullException.ThrowIfNull(canvas);

        var shape = representsFiveShips ? FiveShipShape : RegularShipShape;
        var rotation = directionToStar.Angle() + Mathf.Pi / 2;
        var lengthScale = representsFiveShips ? 1.2f : 1.0f;
        var haloRadius = size * (representsFiveShips ? 0.68f : 0.56f);
        canvas.DrawCircle(
            center,
            haloRadius,
            new Color(1, 1, 1, ShipHaloAlpha),
            true,
            -1,
            true);
        var points = TransformShape(shape, center, size, rotation, lengthScale);
        canvas.DrawColoredPolygon(points, color);
        var noseShape = representsFiveShips ? FiveShipNoseShape : RegularShipNoseShape;
        var nosePoints = TransformShape(noseShape, center, size, rotation, lengthScale);
        canvas.DrawColoredPolygon(nosePoints, color.Lerp(Colors.White, 0.18f));
        DrawOutline(canvas, points, Colors.Black, Math.Max(0.5f, size * 0.02f));
    }

    public static void DrawWarpMarker(
        CanvasItem canvas,
        Rect2 bounds,
        Color boardColor,
        Vector2 viewOrigin,
        float zoom,
        int departureHoleIndex = -1,
        Color? departureMarkerColor = null,
        float rotation = 0)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        if (departureHoleIndex is < -1 or >= WarpHoleCount)
        {
            throw new ArgumentOutOfRangeException(nameof(departureHoleIndex));
        }

        var center = bounds.GetCenter();
        var width = bounds.Size.X;
        var height = bounds.Size.Y;
        var hull = CreateWarpHull(center, width, height, rotation);
        canvas.DrawColoredPolygon(hull, new Color(0.5f, 0.5f, 0.5f));

        var scoopRadius = height * 0.25f;
        var scoopBorderColor = new Color(0.4f, 0.4f, 0.4f);
        var scoopBorderWidth = Math.Max(0.5f, height * 0.01f);
        canvas.DrawCircle(center, scoopRadius, boardColor, true, -1, true);
        canvas.DrawCircle(center, scoopRadius, scoopBorderColor, false, scoopBorderWidth, true);

        var shovelRadius = scoopRadius * 1.2f;
        var shovelCenter = center + Vector2.Left.Rotated(rotation) * (width / 2 - shovelRadius);
        canvas.DrawCircle(shovelCenter, shovelRadius, boardColor, true, -1, true);
        DrawShovelOutline(
            canvas,
            shovelCenter,
            center,
            scoopRadius,
            width,
            height,
            rotation,
            shovelRadius,
            scoopBorderColor,
            scoopBorderWidth);
        DrawOutline(canvas, hull, Colors.Black, Math.Max(1.0f, height * 0.025f));

        var holes = GetWarpHolePositions(center, width, height);
        for (var index = 0; index < holes.Length; index++)
        {
            holes[index] = center + (holes[index] - center).Rotated(rotation);
        }

        var holeRadius = height * 0.055f;
        var font = ThemeDB.FallbackFont;
        var fontSize = Math.Clamp(Mathf.RoundToInt(height * zoom * 0.11f), 7, 14);
        var holeBorderColor = new Color(0.3f, 0.3f, 0.3f);
        var holeBorderWidth = 1.0f / zoom;
        for (var index = 0; index < holes.Length; index++)
        {
            canvas.DrawCircle(holes[index], holeRadius, boardColor);
            canvas.DrawCircle(holes[index], holeRadius, holeBorderColor, false, holeBorderWidth, true);

            var letter = ((char)('A' + index)).ToString();
            var letterSize = font.GetStringSize(letter, HorizontalAlignment.Left, -1, fontSize).Y;
            var inwardOffset = holeRadius + (letterSize / 2 + 1.0f) / zoom;
            var labelPosition = GetWarpHoleLabelPosition(index, center, width, height, inwardOffset);
            labelPosition = center + (labelPosition - center).Rotated(rotation);
            var textWidth = font.GetStringSize(letter, HorizontalAlignment.Left, -1, fontSize).X;
            var screenPosition = viewOrigin + labelPosition * zoom;
            canvas.DrawSetTransform(screenPosition, 0, Vector2.One);
            canvas.DrawString(
                font,
                new Vector2(-textWidth / 2, (font.GetAscent(fontSize) - font.GetDescent(fontSize)) / 2),
                letter,
                HorizontalAlignment.Left,
                -1,
                fontSize,
                Colors.Black);
            canvas.DrawSetTransform(viewOrigin, 0, Vector2.One * zoom);
        }

        if (departureHoleIndex >= 0)
        {
            var markerColor = departureMarkerColor ?? Colors.Black;
            var hole = holes[departureHoleIndex];
            var markerRadius = Math.Max(0.5f / zoom, holeRadius - 1.0f / zoom);
            canvas.DrawCircle(hole, markerRadius, markerColor);
        }
    }

    public static void DrawWarpShipMarkers(
        CanvasItem canvas,
        Rect2 bounds,
        IReadOnlyList<(Color Color, int ShipCount)> shipStacks,
        float shipMarkerSize,
        float rotation = 0)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(shipStacks);

        var totalShipCount = 0;
        foreach (var stack in shipStacks)
        {
            totalShipCount += Math.Max(0, stack.ShipCount);
        }

        var showSingles = totalShipCount <= 15;
        var markers = new List<(Color Color, bool RepresentsFiveShips)>();
        foreach (var stack in shipStacks)
        {
            if (stack.ShipCount <= 0)
            {
                continue;
            }

            if (showSingles)
            {
                for (var index = 0; index < stack.ShipCount; index++)
                {
                    markers.Add((stack.Color, false));
                }
            }
            else
            {
                for (var index = 0; index < stack.ShipCount / 5; index++)
                {
                    markers.Add((stack.Color, true));
                }

                for (var index = 0; index < stack.ShipCount % 5; index++)
                {
                    markers.Add((stack.Color, false));
                }
            }
        }

        if (markers.Count == 0)
        {
            return;
        }

        var center = bounds.GetCenter();
        var height = bounds.Size.Y;
        var columns = Math.Min(5, markers.Count);
        var rows = (int)Math.Ceiling(markers.Count / (double)columns);
        var horizontalSpacing = height * 0.105f;
        var verticalSpacing = shipMarkerSize * 1.15f;
        var cargoCenter = center + Vector2.Left.Rotated(rotation) * height * 0.17f;

        for (var index = 0; index < markers.Count; index++)
        {
            var column = index % columns;
            var row = index / columns;
            var localCenter = center + new Vector2(
                -height * 0.17f + (column - (columns - 1) / 2.0f) * horizontalSpacing,
                (row - (rows - 1) / 2.0f) * verticalSpacing);
            var markerCenter = center + (localCenter - center).Rotated(rotation);
            var marker = markers[index];
            DrawShipMarker(
                canvas,
                markerCenter,
                shipMarkerSize,
                cargoCenter - markerCenter,
                marker.Color,
                marker.RepresentsFiveShips);
        }
    }

    private static Vector2[] TransformShape(
        Vector2[] shape,
        Vector2 center,
        float scale,
        float rotation = 0,
        float lengthScale = 1)
    {
        var points = new Vector2[shape.Length];
        for (var index = 0; index < shape.Length; index++)
        {
            points[index] = center
                + (new Vector2(shape[index].X, shape[index].Y * lengthScale) * scale)
                    .Rotated(rotation);
        }

        return points;
    }

    private static Vector2[] CreateWarpHull(Vector2 center, float width, float height, float rotation)
    {
        var points = new Vector2[WarpOutlinePointCount];
        for (var index = 0; index < points.Length; index++)
        {
            var angle = Mathf.Tau * index / points.Length;
            var offset = new Vector2(
                Mathf.Cos(angle) * width * 0.5f,
                Mathf.Sin(angle) * height * 0.5f);
            points[index] = center + offset.Rotated(rotation);
        }

        return points;
    }

    private static Vector2[] TransformShape(
        Vector2[] shape,
        Vector2 center,
        Vector2 scale,
        float rotation)
    {
        var points = new Vector2[shape.Length];
        for (var index = 0; index < shape.Length; index++)
        {
            points[index] = center
                + new Vector2(shape[index].X * scale.X, shape[index].Y * scale.Y).Rotated(rotation);
        }

        return points;
    }

    private static void DrawOutline(CanvasItem canvas, Vector2[] points, Color color, float width)
    {
        for (var index = 0; index < points.Length; index++)
        {
            canvas.DrawLine(points[index], points[(index + 1) % points.Length], color, width, true);
        }
    }

    private static void DrawShovelOutline(
        CanvasItem canvas,
        Vector2 shovelCenter,
        Vector2 scoopCenter,
        float scoopRadius,
        float hullWidth,
        float hullHeight,
        float rotation,
        float shovelRadius,
        Color borderColor,
        float borderWidth)
    {
        const int segmentCount = 64;
        var scoopRadiusSquared = scoopRadius * scoopRadius;
        for (var index = 0; index < segmentCount; index++)
        {
            var startAngle = Mathf.Tau * index / segmentCount;
            var endAngle = Mathf.Tau * (index + 1) / segmentCount;
            var start = shovelCenter + new Vector2(Mathf.Cos(startAngle), Mathf.Sin(startAngle)) * shovelRadius;
            var end = shovelCenter + new Vector2(Mathf.Cos(endAngle), Mathf.Sin(endAngle)) * shovelRadius;
            var midpoint = (start + end) / 2;
            if ((midpoint - scoopCenter).LengthSquared() < scoopRadiusSquared)
            {
                continue;
            }

            var localMidpoint = (midpoint - scoopCenter).Rotated(-rotation);
            var hullDistance =
                Mathf.Pow(localMidpoint.X / (hullWidth / 2), 2)
                + Mathf.Pow(localMidpoint.Y / (hullHeight / 2), 2);
            if (hullDistance >= 0.97f)
            {
                continue;
            }

            canvas.DrawLine(start, end, borderColor, borderWidth, true);
        }
    }

    private static Vector2[] GetWarpHolePositions(Vector2 center, float width, float height)
    {
        var positions = new Vector2[WarpHoleCount];
        for (var index = 0; index < WarpHoleCount; index++)
        {
            var angle = -Mathf.Pi / 2 + Mathf.Pi * index / (WarpHoleCount - 1);
            positions[index] = center + new Vector2(
                Mathf.Cos(angle) * width * 0.47f,
                Mathf.Sin(angle) * height * 0.42f);
        }

        return positions;
    }

    private static Vector2 GetWarpHoleLabelPosition(
        int index,
        Vector2 center,
        float width,
        float height,
        float inwardOffset)
    {
        var angle = -Mathf.Pi / 2 + Mathf.Pi * index / (WarpHoleCount - 1);
        var hole = center + new Vector2(
            Mathf.Cos(angle) * width * 0.47f,
            Mathf.Sin(angle) * height * 0.42f);
        return hole + (center - hole).Normalized() * inwardOffset;
    }
}
