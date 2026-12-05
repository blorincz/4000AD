using Game.Engine;
using Game.Scenarios;
using Xunit;

public sealed class GameSessionTests
{
    [Fact]
    public void StartBeginsTheFirstSeatAndNamesItsTeamAndForce()
    {
        var session = CreateSession(sameSectorDestination: false);

        Assert.Equal(1, session.State.TurnNumber);
        Assert.Equal(1, session.State.CurrentSeatNumber);
        Assert.Equal("force-red", session.State.CurrentForceId);
        Assert.Contains("Red — Red Force", session.CurrentTurnLabel);
    }

    [Fact]
    public void DestinationsExcludeStarsOccupiedByOpposingTeams()
    {
        var session = CreateSession(sameSectorDestination: false);

        var destinations = session.GetValidDestinations("home-red");

        Assert.Contains(destinations, destination => destination.StarId == "neutral");
        Assert.DoesNotContain(destinations, destination => destination.StarId == "home-blue");
    }

    [Fact]
    public void DepartureTravelsAndArrivesAutomaticallyAfterCalculatedTurns()
    {
        var session = CreateSession(sameSectorDestination: false);
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");

        Assert.Equal(2, destination.TravelTimeTurns);
        session.Depart(departure, destination.StarId, 4);

        var journey = Assert.Single(session.State.WarpJourneys);
        Assert.Equal(1, journey.HyperspaceLevel);
        Assert.Equal(6, Assert.Single(session.State.Stars.Find(star => star.Id == "home-red")!.ShipStacks).ShipCount);
        Assert.Equal(2, session.State.CurrentSeatNumber);

        session.FinishCurrentForceTurn();

        Assert.Equal(2, session.State.TurnNumber);
        Assert.Empty(session.State.WarpJourneys);
        Assert.Equal(4, Assert.Single(session.State.Stars.Find(star => star.Id == "neutral")!.ShipStacks).ShipCount);
        Assert.Equal("force-red", session.State.Stars.Find(star => star.Id == "neutral")!.ControllerForceId);
        Assert.Contains(session.State.Events, gameEvent => gameEvent.Type == "travel");
        Assert.Contains(session.State.Events, gameEvent => gameEvent.Type == "arrived");
    }

    [Fact]
    public void SameSectorDepartureArrivesImmediately()
    {
        var session = CreateSession(sameSectorDestination: true);
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");

        Assert.Equal(1, destination.TravelTimeTurns);
        session.Depart(departure, destination.StarId, 3);

        Assert.Empty(session.State.WarpJourneys);
        Assert.Equal(3, Assert.Single(session.State.Stars.Find(star => star.Id == "neutral")!.ShipStacks).ShipCount);
        Assert.Contains(session.State.Events, gameEvent => gameEvent.Type == "arrived");
    }

    private static GameSession CreateSession(bool sameSectorDestination)
    {
        var firstSector = new SectorDefinition { Id = "sector-a", Row = 0, Column = 0 };
        var middleSector = sameSectorDestination
            ? firstSector
            : new SectorDefinition { Id = "sector-b", Row = 0, Column = 1 };
        var lastSector = new SectorDefinition { Id = "sector-c", Row = 0, Column = 2 };
        var scenario = new ScenarioData
        {
            Scenario = new ScenarioDefinition
            {
                SchemaVersion = 1,
                Id = "movement-test",
                Name = "Movement test"
            },
            Galaxy = new GalaxyDefinition
            {
                Rows = 1,
                Columns = 3,
                Sectors = new[] { firstSector, middleSector, lastSector }
                    .DistinctBy(sector => sector.Id)
                    .ToList(),
                StarTypes = [new StarTypeDefinition
                {
                    Id = "type",
                    Name = "Test",
                    DisplayColor = "#FFFFFF"
                }],
                Stars =
                [
                    CreateStar("home-red", "Red Home", firstSector.Id, isHomeStar: true),
                    CreateStar("neutral", "Neutral", middleSector.Id),
                    CreateStar("home-blue", "Blue Home", lastSector.Id, isHomeStar: true)
                ]
            },
            Players = new PlayersDefinition
            {
                Players =
                [
                    new PlayerDefinition { Id = "player-red", Name = "Red player" },
                    new PlayerDefinition { Id = "player-blue", Name = "Blue player" }
                ],
                Forces =
                [
                    new ForceDefinition { Id = "force-red", Name = "Red Force", Color = "#FF0000" },
                    new ForceDefinition { Id = "force-blue", Name = "Blue Force", Color = "#0000FF" }
                ]
            },
            Rules = new RulesDefinition
            {
                Combat = new RuleDefinition { Id = "combat", Type = "test" },
                Production = new RuleDefinition { Id = "production", Type = "test" },
                Movement = new RuleDefinition { Id = "movement", Type = "warp" },
                Victory = new RuleDefinition { Id = "victory", Type = "test" }
            },
            Theme = new ThemeDefinition(),
            Variants = new VariantCatalogDefinition
            {
                Variants =
                [
                    new GameVariantDefinition
                    {
                        Id = "test-variant",
                        Name = "Test teams",
                        AllowedPlayerCounts = [2],
                        ForceSetups =
                        [
                            new VariantForceSetupDefinition
                            {
                                ForceId = "force-red",
                                IsActive = true,
                                HomeStarId = "home-red",
                                StartingShips = 10
                            },
                            new VariantForceSetupDefinition
                            {
                                ForceId = "force-blue",
                                IsActive = true,
                                HomeStarId = "home-blue",
                                StartingShips = 10
                            }
                        ],
                        SeatForceAssignments =
                        [
                            new SeatForceAssignmentDefinition
                            {
                                PlayerCount = 2,
                                SeatNumber = 1,
                                ForceId = "force-red",
                                TeamId = "Red"
                            },
                            new SeatForceAssignmentDefinition
                            {
                                PlayerCount = 2,
                                SeatNumber = 2,
                                ForceId = "force-blue",
                                TeamId = "Blue"
                            }
                        ]
                    }
                ]
            }
        };

        var state = new GameSetupService().CreateNewGame(scenario, "test-variant", 2);
        var session = new GameSession(scenario, state);
        session.Start();
        return session;
    }

    private static StarDefinition CreateStar(
        string id,
        string name,
        string sectorId,
        bool isHomeStar = false)
    {
        return new StarDefinition
        {
            Id = id,
            Name = name,
            SectorId = sectorId,
            StarTypeId = "type",
            HasPopulation = true,
            HasResources = true,
            IsHomeStar = isHomeStar
        };
    }
}
