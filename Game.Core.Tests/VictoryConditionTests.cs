using Game.Engine;
using Game.Scenarios;
using Xunit;

public sealed class VictoryConditionTests
{
    [Fact]
    public void AllianceWinsOnlyAfterCapturingEveryEnemyHomeStar()
    {
        var (scenario, state) = CreateAllianceGame();
        var session = new GameSession(scenario, state);

        session.Start();

        Assert.Equal("movement", state.PhaseId);
        Assert.Equal(string.Empty, state.WinnerId);
        while (state.TurnNumber == 1 && session.IsRunning)
        {
            session.FinishCurrentForceTurn();
        }

        Assert.Equal("completed", state.PhaseId);
        Assert.Equal("Red", state.WinnerId);
        Assert.Contains("captures every enemy Home Star", state.ResultMessage);
    }

    [Fact]
    public void IndependentIsEliminatedAfterFailingToRegainHomeStarOnNextTurn()
    {
        var (scenario, state) = CreateIndependentGame();
        var session = new GameSession(scenario, state);

        session.Start();
        var blue = state.Forces.Find(force => force.Id == "blue")!;
        Assert.False(blue.IsEliminated);
        Assert.Equal(1, blue.EliminationDueTurnNumber);
        Assert.Equal(2, state.CurrentSeatNumber);

        session.FinishCurrentForceTurn();

        Assert.True(blue.IsEliminated);
        Assert.Equal("completed", state.PhaseId);
        Assert.Equal("red", state.WinnerId);
        Assert.Contains(state.Events, gameEvent => gameEvent.Type == "force-eliminated");
    }

    [Fact]
    public void RegainingHomeStarOnTheNextTurnAvoidsElimination()
    {
        var (scenario, state) = CreateIndependentGame();
        var session = new GameSession(scenario, state);
        session.Start();

        var departure = Assert.Single(session.GetAvailableDepartures());
        var homeStar = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            destination => destination.StarId == "blue-home");
        session.Depart(departure, homeStar.StarId, 12);

        var blue = state.Forces.Find(force => force.Id == "blue")!;
        Assert.False(blue.IsEliminated);
        Assert.Null(blue.EliminationDueTurnNumber);
        Assert.Equal("blue", state.Stars.Find(star => star.Id == "blue-home")!.ControllerForceId);
        Assert.Contains(state.Events, gameEvent => gameEvent.Type == "home-star-regained");
    }

    [Fact]
    public void EliminatedPlayerChoosesWhereInFlightShipsAreSurrendered()
    {
        var (scenario, state) = CreateIndependentGame(withBlueJourney: true);
        var session = new GameSession(scenario, state);
        session.Start();
        session.FinishCurrentForceTurn();

        Assert.Equal("surrender-placement", state.PhaseId);
        var pendingJourney = Assert.Single(session.GetPendingSurrenderJourneys());
        session.PlaceSurrenderedJourney(pendingJourney.JourneyId, "red-home");

        Assert.Equal("completed", state.PhaseId);
        Assert.Equal("red", state.WinnerId);
        Assert.DoesNotContain(state.WarpJourneys, journey => journey.Id == pendingJourney.JourneyId);
        Assert.Equal(
            7,
            Assert.Single(state.Stars.Find(star => star.Id == "red-home")!.ShipStacks).ShipCount);
    }

    [Fact]
    public void SurrenderedFleetAtUnoccupiedControlledStarTransfersToController()
    {
        var (scenario, state) = CreateIndependentGame(withBlueJourney: true);
        var redHome = state.Stars.Find(star => star.Id == "red-home")!;
        redHome.ShipStacks.Clear();
        var session = new GameSession(scenario, state);

        session.Start();
        session.FinishCurrentForceTurn();

        Assert.Equal("surrender-placement", state.PhaseId);
        var pendingJourney = Assert.Single(session.GetPendingSurrenderJourneys());
        session.PlaceSurrenderedJourney(pendingJourney.JourneyId, redHome.Id);

        var surrenderedShips = Assert.Single(redHome.ShipStacks);
        Assert.Equal("red", surrenderedShips.ForceId);
        Assert.Equal(3, surrenderedShips.ShipCount);
    }

    private static (ScenarioData Scenario, GameState State) CreateIndependentGame(bool withBlueJourney = false)
    {
        var scenario = CreateScenario(
            ("red-home", "Red Home", "sector-red", 0, 0, true),
            ("blue-home", "Blue Home", "sector-blue", 0, 1, true),
            ("blue-staging", "Blue Staging", "sector-blue", 0, 1, false));
        var state = new GameState
        {
            ScenarioId = scenario.Scenario.Id,
            ScenarioName = scenario.Scenario.Name,
            VariantId = "independents",
            VariantName = "Independents",
            PlayerCount = 2,
            Seats =
            [
                new GameSeatState
                {
                    SeatNumber = 1,
                    PlayerId = "player-red",
                    PlayerName = "Red",
                    ForceIds = ["red"]
                },
                new GameSeatState
                {
                    SeatNumber = 2,
                    PlayerId = "player-blue",
                    PlayerName = "Blue",
                    ForceIds = ["blue"]
                }
            ],
            Forces =
            [
                CreateForce("red", "Red", 1, string.Empty, "red-home"),
                CreateForce("blue", "Blue", 2, string.Empty, "blue-home")
            ],
            Stars =
            [
                CreateStarState("red-home", "Red Home", "red", 4),
                CreateStarState("blue-home", "Blue Home", "blue", 10),
                CreateStarState("blue-staging", "Blue Staging", "blue", isHomeStar: false)
            ],
            RulePolicies =
            [
                new GameRulePolicyState
                {
                    Category = "victory",
                    Id = "classic-victory",
                    Type = "classic"
                }
            ],
            WarpJourneys =
            [
                new WarpJourneyState
                {
                    Id = "red-attack",
                    OwnerForceId = "red",
                    WarpNumber = 1,
                    OriginStarId = "red-home",
                    DestinationStarId = "blue-home",
                    TravelTimeTurns = 2,
                    HyperspaceLevel = 1,
                    ShipStacks = [new ShipStackState { ForceId = "red", ShipCount = 11 }]
                }
            ]
        };
        if (withBlueJourney)
        {
            state.WarpJourneys.Add(new WarpJourneyState
            {
                Id = "blue-in-flight",
                OwnerForceId = "blue",
                WarpNumber = 1,
                OriginStarId = "blue-staging",
                DestinationStarId = "red-home",
                TravelTimeTurns = 4,
                HyperspaceLevel = 1,
                ShipStacks = [new ShipStackState { ForceId = "blue", ShipCount = 3 }]
            });
        }

        return (scenario, state);
    }

    private static (ScenarioData Scenario, GameState State) CreateAllianceGame()
    {
        var scenario = CreateScenario(
            ("red-home-a", "Red Home A", "sector-red-a", 0, 0, true),
            ("red-home-b", "Red Home B", "sector-red-b", 0, 1, true),
            ("green-home-a", "Green Home A", "sector-green-a", 0, 2, true),
            ("green-home-b", "Green Home B", "sector-green-b", 0, 3, true));
        var state = new GameState
        {
            ScenarioId = scenario.Scenario.Id,
            ScenarioName = scenario.Scenario.Name,
            VariantId = "alliances",
            VariantName = "Alliances",
            PlayerCount = 4,
            Seats =
            [
                CreateSeat(1, "Red A", "red-a"),
                CreateSeat(2, "Red B", "red-b"),
                CreateSeat(3, "Green A", "green-a"),
                CreateSeat(4, "Green B", "green-b")
            ],
            Forces =
            [
                CreateForce("red-a", "Red A", 1, "Red", "red-home-a"),
                CreateForce("red-b", "Red B", 2, "Red", "red-home-b"),
                CreateForce("green-a", "Green A", 3, "Green", "green-home-a"),
                CreateForce("green-b", "Green B", 4, "Green", "green-home-b")
            ],
            Stars =
            [
                CreateStarState("red-home-a", "Red Home A", "red-a"),
                CreateStarState("red-home-b", "Red Home B", "red-b"),
                CreateStarState("green-home-a", "Green Home A", "green-a", 5),
                CreateStarState("green-home-b", "Green Home B", "green-b", 5)
            ],
            RulePolicies =
            [
                new GameRulePolicyState
                {
                    Category = "victory",
                    Id = "classic-victory",
                    Type = "classic"
                }
            ],
            WarpJourneys =
            [
                new WarpJourneyState
                {
                    Id = "attack-green-a",
                    OwnerForceId = "red-a",
                    WarpNumber = 1,
                    OriginStarId = "red-home-a",
                    DestinationStarId = "green-home-a",
                    TravelTimeTurns = 2,
                    HyperspaceLevel = 1,
                    ShipStacks = [new ShipStackState { ForceId = "red-a", ShipCount = 7 }]
                },
                new WarpJourneyState
                {
                    Id = "attack-green-b",
                    OwnerForceId = "red-b",
                    WarpNumber = 1,
                    OriginStarId = "red-home-b",
                    DestinationStarId = "green-home-b",
                    TravelTimeTurns = 3,
                    HyperspaceLevel = 1,
                    ShipStacks = [new ShipStackState { ForceId = "red-b", ShipCount = 7 }]
                }
            ]
        };

        return (scenario, state);
    }

    private static ScenarioData CreateScenario(
        params (string Id, string Name, string SectorId, int Row, int Column, bool IsHomeStar)[] stars)
    {
        var sectors = stars
            .Select(star => new SectorDefinition
            {
                Id = star.SectorId,
                Row = star.Row,
                Column = star.Column
            })
            .DistinctBy(sector => sector.Id)
            .ToList();
        return new ScenarioData
        {
            Scenario = new ScenarioDefinition
            {
                SchemaVersion = 1,
                Id = "victory-test",
                Name = "Victory test"
            },
            Galaxy = new GalaxyDefinition
            {
                Rows = 1,
                Columns = sectors.Count,
                Sectors = sectors,
                StarTypes =
                [
                    new StarTypeDefinition
                    {
                        Id = "test",
                        Name = "Test",
                        DisplayColor = "#FFFFFF"
                    }
                ],
                Stars = stars.Select(star => new StarDefinition
                {
                    Id = star.Id,
                    Name = star.Name,
                    SectorId = star.SectorId,
                    StarTypeId = "test",
                    IsHomeStar = star.IsHomeStar
                }).ToList()
            },
            Players = new PlayersDefinition(),
            Rules = new RulesDefinition
            {
                Victory = new RuleDefinition { Id = "classic-victory", Type = "classic" }
            },
            Theme = new ThemeDefinition(),
            Variants = new VariantCatalogDefinition()
        };
    }

    private static GameSeatState CreateSeat(int seatNumber, string playerName, string forceId)
    {
        return new GameSeatState
        {
            SeatNumber = seatNumber,
            PlayerId = $"player-{forceId}",
            PlayerName = playerName,
            ForceIds = [forceId]
        };
    }

    private static GameForceState CreateForce(
        string id,
        string name,
        int seatNumber,
        string teamId,
        string homeStarId)
    {
        return new GameForceState
        {
            Id = id,
            Name = name,
            IsActive = true,
            SeatNumber = seatNumber,
            TeamId = teamId,
            HomeStarId = homeStarId
        };
    }

    private static GameStarState CreateStarState(
        string id,
        string name,
        string homeForceId,
        int ships = 15,
        bool isHomeStar = true)
    {
        return new GameStarState
        {
            Id = id,
            Name = name,
            IsHomeStar = isHomeStar,
            HomeForceId = homeForceId,
            ControllerForceId = homeForceId,
            ShipStacks =
            [
                new ShipStackState { ForceId = homeForceId, ShipCount = ships }
            ]
        };
    }
}
