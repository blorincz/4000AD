using System;

namespace Game.Scenarios;

public static class TravelDistanceCalculator
{
    public static long Calculate(
        GalaxyDefinition galaxy,
        StarDefinition origin,
        StarDefinition destination)
    {
        var originSector = galaxy.Sectors.Find(sector => sector.Id == origin.SectorId)
            ?? throw new InvalidOperationException($"Star '{origin.Id}' references unknown sector '{origin.SectorId}'.");
        var originType = galaxy.StarTypes.Find(starType => starType.Id == origin.StarTypeId)
            ?? throw new InvalidOperationException($"Star '{origin.Id}' references unknown star type '{origin.StarTypeId}'.");
        var destinationSector = galaxy.Sectors.Find(sector => sector.Id == destination.SectorId)
            ?? throw new InvalidOperationException(
                $"Star '{destination.Id}' references unknown sector '{destination.SectorId}'.");
        var destinationType = galaxy.StarTypes.Find(starType => starType.Id == destination.StarTypeId)
            ?? throw new InvalidOperationException(
                $"Star '{destination.Id}' references unknown star type '{destination.StarTypeId}'.");

        // Classic travel distance counts each traversed sector, including the origin sector.
        return origin.Id == destination.Id
            ? 0
            : 1L
                + Math.Abs((long)originSector.Row - destinationSector.Row)
                + Math.Abs((long)originSector.Column - destinationSector.Column)
                + Math.Abs((long)originType.ZCoordinate - destinationType.ZCoordinate);
    }
}
