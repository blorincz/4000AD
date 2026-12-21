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
    public void EvenTurnReinforcementsUseTheLowerOccupiedResourceCountAndHomeStarsProduceOne()
    {
        var session = CreateSession(
            sameSectorDestination: false,
            neutralHasPopulation: true,
            neutralHasResources: false,
            initialRedNeutralShips: 3);

        Assert.DoesNotContain(session.State.Events, gameEvent => gameEvent.Type == "reinforcements-awarded");
        session.FinishCurrentForceTurn();
        session.FinishCurrentForceTurn();

        Assert.Equal(2, session.State.TurnNumber);
        Assert.Equal(
            11,
            Assert.Single(session.State.Stars.Find(star => star.Id == "home-red")!.ShipStacks).ShipCount);
        Assert.Equal(
            10,
            Assert.Single(session.State.Stars.Find(star => star.Id == "home-blue")!.ShipStacks).ShipCount);
        Assert.Contains(
            session.State.Events,
            gameEvent => gameEvent.Type == "reinforcements-awarded"
                && gameEvent.ForceId == "force-red"
                && gameEvent.Message.Contains("1 reinforcement ship", StringComparison.Ordinal)
                && gameEvent.Message.Contains("population 2, materials 1", StringComparison.Ordinal));
        Assert.DoesNotContain(
            session.State.Events,
            gameEvent => gameEvent.Type == "reinforcements-awarded" && gameEvent.ForceId == "force-blue");

        session.FinishCurrentForceTurn();

        Assert.Equal(
            11,
            Assert.Single(session.State.Stars.Find(star => star.Id == "home-blue")!.ShipStacks).ShipCount);
        Assert.Contains(
            session.State.Events,
            gameEvent => gameEvent.Type == "reinforcements-awarded"
                && gameEvent.ForceId == "force-blue"
                && gameEvent.Message.Contains("1 reinforcement ship", StringComparison.Ordinal));
    }

    [Fact]
    public void HeldHomeStarsCanRestartMovementThroughTheMinimumEvenTurnReinforcement()
    {
        var session = CreateSession(
            sameSectorDestination: false,
            redStartingShips: 0,
            blueStartingShips: 0);

        Assert.Equal(2, session.State.TurnNumber);
        Assert.Equal("movement", session.State.PhaseId);
        Assert.Equal(
            1,
            Assert.Single(session.State.Stars.Find(star => star.Id == "home-red")!.ShipStacks).ShipCount);
        Assert.Empty(session.State.Stars.Find(star => star.Id == "home-blue")!.ShipStacks);

        session.FinishCurrentForceTurn();

        Assert.Equal(
            1,
            Assert.Single(session.State.Stars.Find(star => star.Id == "home-blue")!.ShipStacks).ShipCount);
    }

    [Fact]
    public void DestinationsIncludeStarsOccupiedByOpposingTeams()
    {
        var session = CreateSession(sameSectorDestination: false);

        var destinations = session.GetValidDestinations("home-red");

        Assert.Contains(destinations, destination => destination.StarId == "neutral");
        Assert.Contains(destinations, destination => destination.StarId == "home-blue");
    }

    [Fact]
    public void UndeclaredWarpCanContinueAndArriveAtAnExactTravelLevel()
    {
        var session = CreateSession(
            sameSectorDestination: false,
            allowUndeclaredWarpDestinations: true);
        var departure = Assert.Single(session.GetAvailableDepartures());

        session.LaunchUndeclaredWarpJourney(departure, 4);

        var journey = Assert.Single(session.State.WarpJourneys);
        Assert.True(journey.IsDestinationUncommitted);
        Assert.Empty(session.GetUndeclaredWarpJourneyDestinations(journey.Id, 1));
        session.ContinueUndeclaredWarpJourney(journey.Id);
        Assert.Equal(2, journey.HyperspaceLevel);

        session.FinishCurrentForceTurn();
        Assert.Equal(2, session.State.TurnNumber);
        Assert.Equal("force-red", session.State.CurrentForceId);
        Assert.Contains(
            session.GetUndeclaredWarpJourneyDestinations(journey.Id, 2),
            destination => destination.StarId == "neutral");

        session.ArriveUndeclaredWarpJourney(journey.Id, "neutral");

        Assert.Empty(session.State.WarpJourneys);
        Assert.Equal(
            4,
            Assert.Single(session.State.Stars.Find(star => star.Id == "neutral")!.ShipStacks).ShipCount);
        Assert.Equal("force-red", session.State.CurrentForceId);
        var nextDeparture = Assert.Single(
            session.GetAvailableDepartures(),
            candidate => candidate.OriginStarId == "home-red");
        session.LaunchUndeclaredWarpJourney(nextDeparture, 1);
        Assert.True(Assert.Single(session.State.WarpJourneys).IsDestinationUncommitted);
    }

    [Fact]
    public void UndeclaredJourneysArrivingAtTheSameStarResolveTogether()
    {
        var session = CreateSession(
            sameSectorDestination: false,
            allowUndeclaredWarpDestinations: true);
        var journeys = new[]
        {
            CreateUndeclaredTestJourney("warp-batch-1", 1, 2),
            CreateUndeclaredTestJourney("warp-batch-2", 2, 3)
        };
        session.State.WarpJourneys.AddRange(journeys);

        foreach (var journey in journeys)
        {
            journey.HyperspaceLevel = 2;
        }
        session.State.TurnNumber++;

        session.ArriveUndeclaredWarpJourney(journeys[0].Id, "neutral");

        Assert.Contains(journeys[0], session.State.WarpJourneys);
        Assert.Empty(session.State.Stars.Find(star => star.Id == "neutral")!.ShipStacks);

        session.ArriveUndeclaredWarpJourney(journeys[1].Id, "neutral");

        Assert.Empty(session.State.WarpJourneys);
        Assert.Equal(
            5,
            Assert.Single(session.State.Stars.Find(star => star.Id == "neutral")!.ShipStacks).ShipCount);
    }

    private static WarpJourneyState CreateUndeclaredTestJourney(string id, int warpNumber, int shipCount)
    {
        return new WarpJourneyState
        {
            Id = id,
            OwnerForceId = "force-red",
            WarpNumber = warpNumber,
            OriginStarId = "home-red",
            DestinationStarId = string.Empty,
            TravelTimeTurns = GameSession.MaximumHyperspaceLevel,
            HyperspaceLevel = 1,
            IsDestinationUncommitted = true,
            ShipStacks = [new ShipStackState { ForceId = "force-red", ShipCount = shipCount }]
        };
    }

    [Fact]
    public void LevelSevenRequiresArrivalAndUsesFallbackWhenNoExactDistanceExists()
    {
        var session = CreateSession(
            sameSectorDestination: false,
            allowUndeclaredWarpDestinations: true);
        var journey = new WarpJourneyState
        {
            Id = "warp-forced",
            OwnerForceId = "force-red",
            OriginStarId = "home-red",
            TravelTimeTurns = GameSession.MaximumHyperspaceLevel,
            HyperspaceLevel = GameSession.MaximumHyperspaceLevel,
            LastDecisionTurnNumber = session.State.TurnNumber,
            IsDestinationUncommitted = true,
            ShipStacks = [new ShipStackState { ForceId = "force-red", ShipCount = 3 }]
        };
        session.State.WarpJourneys.Add(journey);

        var decision = Assert.Single(session.GetUndeclaredWarpJourneyDecisions());
        var destinations = session.GetUndeclaredWarpJourneyDestinations(
            journey.Id,
            GameSession.MaximumHyperspaceLevel);

        Assert.True(decision.MustArrive);
        Assert.NotEmpty(destinations);
        Assert.Throws<GameActionException>(() => session.ContinueUndeclaredWarpJourney(journey.Id));
        session.ArriveUndeclaredWarpJourney(journey.Id, destinations[0].StarId);

        Assert.DoesNotContain(session.State.WarpJourneys, candidate => candidate.Id == journey.Id);
    }

    [Fact]
    public void AiLaunchesUndeclaredWarpAndContinuesWhenNoCurrentLevelDestinationExists()
    {
        var session = CreateSession(
            sameSectorDestination: false,
            allowUndeclaredWarpDestinations: true);
        var seat = session.State.Seats.Find(candidate => candidate.SeatNumber == 1)!;
        seat.IsAi = true;
        seat.StrategyId = AiStrategyIds.Balanced;
        var ai = new AiPlayerController(new Random(17));

        var launch = ai.PlayOneAction(session);

        Assert.Contains("into hyperspace", launch.Description);
        var journey = Assert.Single(session.State.WarpJourneys);
        Assert.True(journey.IsDestinationUncommitted);
        Assert.Empty(session.GetUndeclaredWarpJourneyDestinations(journey.Id, 1));

        var continuation = ai.PlayOneAction(session);

        Assert.Contains("continues", continuation.Description);
        Assert.Equal(2, journey.HyperspaceLevel);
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

    [Theory]
    [InlineData(3, 4, "combat-attacker-wins")]
    [InlineData(5, 4, "combat-attacker-destroyed")]
    [InlineData(4, 4, "combat-tie")]
    public void ArrivalCombatUsesFleetTotals(int defendingShips, int attackingShips, string expectedCombatEvent)
    {
        var session = CreateSession(sameSectorDestination: false, neutralBlueShips: defendingShips);
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");

        session.Depart(departure, destination.StarId, attackingShips);
        session.FinishCurrentForceTurn();

        Assert.Contains(session.State.Events, gameEvent => gameEvent.Type == expectedCombatEvent);
        var neutral = session.State.Stars.Find(star => star.Id == "neutral")!;
        var redShips = neutral.ShipStacks.Find(stack => stack.ForceId == "force-red")?.ShipCount ?? 0;
        var blueShips = neutral.ShipStacks.Find(stack => stack.ForceId == "force-blue")?.ShipCount ?? 0;
        var redJourney = session.State.WarpJourneys.Find(journey => journey.OwnerForceId == "force-red");

        if (expectedCombatEvent == "combat-attacker-wins")
        {
            Assert.Equal(attackingShips, redShips);
            Assert.Equal(0, blueShips);
            Assert.Null(redJourney);
        }
        else if (expectedCombatEvent == "combat-attacker-destroyed")
        {
            Assert.Equal(0, redShips);
            Assert.Equal(defendingShips, blueShips);
            Assert.Null(redJourney);
        }
        else
        {
            Assert.Equal(0, redShips);
            Assert.Equal(defendingShips, blueShips);
            Assert.NotNull(redJourney);
            Assert.True(redJourney.IsArrivalBlockedByCombat);
        }
    }

    [Fact]
    public void DiceBattleShowsEachRoundAndCanEliminateBothForces()
    {
        var session = CreateSession(
            sameSectorDestination: true,
            neutralBlueShips: 2,
            useDiceBattleResolution: true,
            battleRandom: new SequenceRandom(6, 1, 1, 6, 4, 4));
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");

        session.Depart(departure, destination.StarId, 2);

        var firstRound = Assert.IsType<DiceBattleOption>(session.GetPendingDiceBattle());
        Assert.Equal(1, firstRound.RoundNumber);
        Assert.Equal(1, firstRound.AttackingShipCount);
        Assert.Equal(1, firstRound.DefendingShipCount);
        Assert.Contains("6 vs 1 attacker wins", firstRound.RoundSummaries[0]);
        Assert.Contains("1 vs 6 attacker lost", firstRound.RoundSummaries[0]);
        Assert.Contains(
            firstRound.RetreatDestinations,
            option => option.StarId == "neutral-alternate");

        session.ContinueDiceBattle();

        Assert.Null(session.GetPendingDiceBattle());
        Assert.Empty(session.State.WarpJourneys);
        Assert.Empty(session.State.Stars.Find(star => star.Id == "neutral")!.ShipStacks);
        Assert.Contains(
            session.State.Events,
            gameEvent => gameEvent.Type == "dice-battle-mutual-destruction");
    }

    [Fact]
    public void DiceBattleRerollsTiesUntilOneSideWinsWhenEnabled()
    {
        var session = CreateSession(
            sameSectorDestination: true,
            neutralBlueShips: 1,
            useDiceBattleResolution: true,
            rerollTiedBattleDice: true,
            battleRandom: new SequenceRandom(4, 4, 3, 3, 6, 1));
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");

        session.Depart(departure, destination.StarId, 1);

        var neutral = session.State.Stars.Find(star => star.Id == "neutral")!;
        Assert.Equal(1, Assert.Single(neutral.ShipStacks).ShipCount);
        Assert.Equal("force-red", neutral.ControllerForceId);
        Assert.Empty(session.State.WarpJourneys);
        Assert.Contains(
            session.State.Events,
            gameEvent => gameEvent.Type == "dice-battle-round"
                && gameEvent.Message.Contains(
                    "4 vs 4 -> 3 vs 3 -> 6 vs 1 attacker wins",
                    StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(2, 1, 5)]
    [InlineData(3, 2, 4)]
    [InlineData(4, 3, 3)]
    [InlineData(5, 4, 2)]
    [InlineData(6, 5, 1)]
    public void DiceBattleForceRatioModifierUsesHighestThreshold(
        int attackerShips,
        int modifier,
        int attackerRoll)
    {
        var session = CreateSession(
            sameSectorDestination: true,
            neutralBlueShips: 1,
            useDiceBattleResolution: true,
            useBattleDiceModifiers: true,
            battleRandom: new SequenceRandom(attackerRoll, 5));
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");

        session.Depart(departure, destination.StarId, attackerShips);

        Assert.Contains(
            session.State.Events,
            gameEvent => gameEvent.Type == "dice-battle-round"
                && gameEvent.Message.Contains($"attacker +{modifier}", StringComparison.Ordinal)
                && gameEvent.Message.Contains(
                    $"{attackerRoll}+{modifier}=6 vs 5 attacker wins",
                    StringComparison.Ordinal));
    }

    [Fact]
    public void DiceBattleForceRatioModifierRecalculatesAfterCasualtiesEachRound()
    {
        var session = CreateSession(
            sameSectorDestination: true,
            neutralBlueShips: 3,
            useDiceBattleResolution: true,
            useBattleDiceModifiers: true,
            battleRandom: new SequenceRandom(6, 1, 6, 1, 1, 6, 3, 5));
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");
        session.Depart(departure, destination.StarId, 4);

        var firstRound = Assert.IsType<DiceBattleOption>(session.GetPendingDiceBattle());
        Assert.DoesNotContain("attacker +", firstRound.RoundSummaries[0]);

        session.ContinueDiceBattle();

        Assert.Contains(
            session.State.Events,
            gameEvent => gameEvent.Type == "dice-battle-round"
                && gameEvent.Message.Contains("battle round 2", StringComparison.Ordinal)
                && gameEvent.Message.Contains("attacker +2", StringComparison.Ordinal)
                && gameEvent.Message.Contains("3+2=5 vs 5 both lost", StringComparison.Ordinal));
        Assert.Equal(
            2,
            Assert.Single(session.State.Stars.Find(star => star.Id == "neutral")!.ShipStacks).ShipCount);
    }

    [Fact]
    public void DiceBattleRetreatUsesTheEscapeRoundAndLeavesDefendersIntact()
    {
        var session = CreateSession(
            sameSectorDestination: true,
            neutralBlueShips: 2,
            useDiceBattleResolution: true,
            useBattleDiceModifiers: true,
            rerollTiedBattleDice: true,
            battleRandom: new SequenceRandom(1, 2, 6, 1, 2, 3, 1, 6));
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");
        session.Depart(departure, destination.StarId, 3);

        Assert.Throws<GameActionException>(() => session.RetreatFromDiceBattle("home-red"));
        session.RetreatFromDiceBattle("neutral-alternate");

        var retreatStar = session.State.Stars.Find(star => star.Id == "neutral-alternate")!;
        Assert.Equal(1, Assert.Single(retreatStar.ShipStacks).ShipCount);
        Assert.Equal("force-red", retreatStar.ControllerForceId);
        Assert.Equal(
            1,
            Assert.Single(session.State.Stars.Find(star => star.Id == "neutral")!.ShipStacks).ShipCount);
        Assert.Contains(
            session.State.Events,
            gameEvent => gameEvent.Type == "dice-battle-retreated");
        Assert.Contains(
            session.State.Events,
            gameEvent => gameEvent.Type == "dice-battle-round"
                && gameEvent.Message.Contains("retreat round 2", StringComparison.Ordinal)
                && gameEvent.Message.Contains("attacker +1", StringComparison.Ordinal)
                && gameEvent.Message.Contains(
                    "2+1=3 vs 3 -> 1+1=2 vs 6 attacker lost",
                    StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(1, 6)]
    [InlineData(4, 4)]
    public void DiceBattleRetreatFailsWhenAnAttackerLosesOrTies(int retreatAttackRoll, int retreatDefenseRoll)
    {
        var session = CreateSession(
            sameSectorDestination: true,
            neutralBlueShips: 2,
            useDiceBattleResolution: true,
            battleRandom: new SequenceRandom(1, 2, 6, 1, retreatAttackRoll, retreatDefenseRoll));
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");
        session.Depart(departure, destination.StarId, 2);

        session.RetreatFromDiceBattle("neutral-alternate");

        Assert.Empty(session.State.WarpJourneys);
        Assert.Empty(session.State.Stars.Find(star => star.Id == "neutral-alternate")!.ShipStacks);
        Assert.Equal(
            1,
            Assert.Single(session.State.Stars.Find(star => star.Id == "neutral")!.ShipStacks).ShipCount);
        Assert.Contains(
            session.State.Events,
            gameEvent => gameEvent.Type == "dice-battle-retreat-failed");
    }

    [Fact]
    public void DiceBattleDoesNotOfferAnOccupiedRetreatStar()
    {
        var session = CreateSession(
            sameSectorDestination: true,
            neutralBlueShips: 2,
            useDiceBattleResolution: true,
            battleRandom: new SequenceRandom(1, 2, 6, 1, 6, 1));
        var alternateStar = session.State.Stars.Find(star => star.Id == "neutral-alternate")!;
        alternateStar.ControllerForceId = "force-blue";
        alternateStar.ShipStacks.Add(new ShipStackState { ForceId = "force-blue", ShipCount = 1 });
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");
        session.Depart(departure, destination.StarId, 2);

        var battle = Assert.IsType<DiceBattleOption>(session.GetPendingDiceBattle());

        Assert.Empty(battle.RetreatDestinations);
        Assert.Throws<GameActionException>(() => session.RetreatFromDiceBattle("neutral-alternate"));
    }

    [Fact]
    public void DiceBattleDoesNotOfferARetreatStarWithADifferentColor()
    {
        var session = CreateSession(
            sameSectorDestination: true,
            neutralBlueShips: 2,
            useDiceBattleResolution: true,
            neutralAlternateDifferentColor: true,
            battleRandom: new SequenceRandom(1, 2, 6, 1, 6, 1));
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");
        session.Depart(departure, destination.StarId, 2);

        var battle = Assert.IsType<DiceBattleOption>(session.GetPendingDiceBattle());

        Assert.Empty(battle.RetreatDestinations);
    }

    [Fact]
    public void AiAttackerAutomaticallyContinuesADiceBattleWhenAggressive()
    {
        var session = CreateSession(
            sameSectorDestination: true,
            neutralBlueShips: 2,
            useDiceBattleResolution: true,
            battleRandom: new SequenceRandom(1, 2, 6, 1, 6, 1));
        var redSeat = session.State.Seats.Find(seat => seat.SeatNumber == 1)!;
        redSeat.IsAi = true;
        redSeat.StrategyId = AiStrategyIds.Aggressive;
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");
        session.Depart(departure, destination.StarId, 2);

        var move = new AiPlayerController(new Random(5)).PlayOneAction(session);

        Assert.Contains("continues the battle", move.Description);
        Assert.Null(session.GetPendingDiceBattle());
        Assert.Contains(
            session.State.Events,
            gameEvent => gameEvent.Type == "dice-battle-attacker-wins");
    }

    [Fact]
    public void DefensiveAiRetreatsWhenOutnumberedAndEscapeIsAvailable()
    {
        var session = CreateSession(
            sameSectorDestination: true,
            neutralBlueShips: 3,
            useDiceBattleResolution: true,
            battleRandom: new SequenceRandom(1, 2, 6, 1, 6, 1));
        var redSeat = session.State.Seats.Find(seat => seat.SeatNumber == 1)!;
        redSeat.IsAi = true;
        redSeat.StrategyId = AiStrategyIds.Defensive;
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");
        session.Depart(departure, destination.StarId, 2);

        var move = new AiPlayerController(new Random(5)).PlayOneAction(session);

        Assert.Contains("retreats from the battle", move.Description);
        Assert.Equal(
            1,
            Assert.Single(session.State.Stars.Find(star => star.Id == "neutral-alternate")!.ShipStacks)
                .ShipCount);
    }

    [Fact]
    public void PlayerSummaryIncludesLastMoveAndStarAndHyperspacePositions()
    {
        var session = CreateSession(sameSectorDestination: false);
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");
        var previousEventCount = session.State.Events.Count;

        session.Depart(departure, destination.StarId, 4);

        var summary = session.GetPlayerSummary(1, previousEventCount);

        Assert.Contains("Last move: Red Force departs Red Home", summary);
        Assert.Contains("Red Home (6 ships)", summary);
        Assert.Contains("hyperspace 1/2 to Neutral (4 ships)", summary);
    }

    [Fact]
    public void TiedArrivalCanRedirectToAnotherStarInTheSameSector()
    {
        var session = CreateSession(sameSectorDestination: false, neutralBlueShips: 4);
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");

        session.Depart(departure, destination.StarId, 4);
        session.FinishCurrentForceTurn();

        var blockedArrival = Assert.Single(session.GetCombatBlockedArrivals());
        var alternatives = session.GetBlockedArrivalAlternatives(blockedArrival.JourneyId);
        Assert.Contains(alternatives, option => option.StarId == "neutral-alternate");
        session.RedirectBlockedArrival(blockedArrival.JourneyId, "neutral-alternate");

        var alternateStar = session.State.Stars.Find(star => star.Id == "neutral-alternate")!;
        Assert.Equal(4, Assert.Single(alternateStar.ShipStacks).ShipCount);
        Assert.DoesNotContain(
            session.State.WarpJourneys,
            journey => journey.Id == blockedArrival.JourneyId);
    }

    [Fact]
    public void SameTurnArrivalsToOneStarCombineForCombat()
    {
        var session = CreateSession(
            sameSectorDestination: false,
            neutralBlueShips: 4,
            initialRedWarpShips: [3, 3]);

        var neutral = session.State.Stars.Find(star => star.Id == "neutral")!;
        Assert.Equal(6, Assert.Single(neutral.ShipStacks).ShipCount);
        Assert.Contains(
            session.State.Events,
            gameEvent => gameEvent.Type == "combat-attacker-wins"
                && gameEvent.Message.Contains("6 arriving ships", StringComparison.Ordinal));
        Assert.Empty(session.State.WarpJourneys);
    }

    [Fact]
    public void SameTurnAlliedForceArrivalsCombineForCombat()
    {
        var session = CreateSession(
            sameSectorDestination: false,
            neutralBlueShips: 4,
            initialRedWarpShips: [3],
            initialBlueWarpShips: [3],
            blueAlliedWithRed: true);

        var neutral = session.State.Stars.Find(star => star.Id == "neutral")!;
        Assert.Equal(3, neutral.ShipStacks.Find(stack => stack.ForceId == "force-red")?.ShipCount);
        Assert.Equal(3, neutral.ShipStacks.Find(stack => stack.ForceId == "force-blue")?.ShipCount);
        Assert.DoesNotContain(neutral.ShipStacks, stack => stack.ForceId == "force-defender");
        Assert.Contains(
            session.State.Events,
            gameEvent => gameEvent.Type == "combat-attacker-wins"
                && gameEvent.Message.Contains("6 arriving ships", StringComparison.Ordinal));
        Assert.Empty(session.State.WarpJourneys);
    }

    [Fact]
    public void SameSectorTiedDepartureOffersRedirectBeforeAdvancingTurn()
    {
        var session = CreateSession(sameSectorDestination: true, neutralBlueShips: 4);
        var departure = Assert.Single(session.GetAvailableDepartures());
        var destination = Assert.Single(
            session.GetValidDestinations(departure.OriginStarId),
            candidate => candidate.StarId == "neutral");

        session.Depart(departure, destination.StarId, 4);

        Assert.Equal(1, session.State.CurrentSeatNumber);
        var blockedArrival = Assert.Single(session.GetCombatBlockedArrivals());
        session.RedirectBlockedArrival(blockedArrival.JourneyId, "neutral-alternate");

        Assert.Equal(2, session.State.CurrentSeatNumber);
        Assert.Equal(
            4,
            Assert.Single(
                session.State.Stars.Find(star => star.Id == "neutral-alternate")!.ShipStacks).ShipCount);
    }

    [Theory]
    [InlineData(AiStrategyIds.Random)]
    [InlineData(AiStrategyIds.Aggressive)]
    [InlineData(AiStrategyIds.Defensive)]
    [InlineData(AiStrategyIds.Expansionist)]
    [InlineData(AiStrategyIds.Balanced)]
    public void AiStrategyMakesALegalMove(string strategyId)
    {
        var session = CreateSession(sameSectorDestination: false);
        var seat = session.State.Seats.Find(candidate => candidate.SeatNumber == 1)!;
        seat.IsAi = true;
        seat.StrategyId = strategyId;

        var move = new AiPlayerController().PlayOneAction(session);

        Assert.Equal(strategyId, move.StrategyId);
        Assert.Contains(
            session.State.Events,
            gameEvent => gameEvent.Type is "departed" or "force-turn-finished");
    }

    [Fact]
    public void AiWithoutASpecifiedStrategyDefaultsToRandom()
    {
        var session = CreateSession(sameSectorDestination: false);
        var seat = session.State.Seats.Find(candidate => candidate.SeatNumber == 1)!;
        seat.IsAi = true;

        var move = new AiPlayerController().PlayOneAction(session);

        Assert.Equal(AiStrategyIds.Random, move.StrategyId);
        Assert.Contains(
            session.State.Events,
            gameEvent => gameEvent.Type is "departed" or "force-turn-finished");
    }

    [Fact]
    public void RandomAiPrioritizesAnAccessibleEnemyHomeOverRoutineExpansion()
    {
        var session = CreateSession(
            sameSectorDestination: false,
            redStartingShips: 15,
            blueStartingShips: 4);
        var seat = session.State.Seats.Find(candidate => candidate.SeatNumber == 1)!;
        seat.IsAi = true;
        seat.StrategyId = AiStrategyIds.Random;

        var move = new AiPlayerController(new Random(7)).PlayOneAction(session);

        Assert.Contains("Blue Home", move.Description);
        var journey = Assert.Single(session.State.WarpJourneys);
        Assert.Equal("home-blue", journey.DestinationStarId);
        Assert.True(journey.ShipStacks.Single().ShipCount > 4);
    }

    [Fact]
    public void ExpansionistAiValuesStarsThatIncreaseFutureReinforcements()
    {
        var session = CreateSession(
            sameSectorDestination: false,
            redStartingShips: 15,
            blueStartingShips: 100);
        var seat = session.State.Seats.Find(candidate => candidate.SeatNumber == 1)!;
        seat.IsAi = true;
        seat.StrategyId = AiStrategyIds.Expansionist;

        var move = new AiPlayerController().PlayOneAction(session);

        Assert.Contains("Neutral", move.Description);
    }

    [Fact]
    public void RandomAiPrefersAnAlternateLaunchPointWhenHomeIsThreatened()
    {
        var session = CreateSession(
            sameSectorDestination: false,
            initialRedNeutralShips: 8,
            redStartingShips: 15,
            blueStartingShips: 4);
        var seat = session.State.Seats.Find(candidate => candidate.SeatNumber == 1)!;
        seat.IsAi = true;
        seat.StrategyId = AiStrategyIds.Random;
        session.State.WarpJourneys.Add(new WarpJourneyState
        {
            Id = "enemy-inbound",
            OwnerForceId = "force-blue",
            OriginStarId = "home-blue",
            DestinationStarId = "home-red",
            TravelTimeTurns = 3,
            HyperspaceLevel = 1,
            LastAdvancedTurnNumber = session.State.TurnNumber,
            ShipStacks = [new ShipStackState { ForceId = "force-blue", ShipCount = 12 }]
        });

        var move = new AiPlayerController(new Random(7)).PlayOneAction(session);

        Assert.Contains("from Neutral", move.Description);
        Assert.Equal(
            15,
            Assert.Single(session.State.Stars.Find(star => star.Id == "home-red")!.ShipStacks).ShipCount);
    }

    [Fact]
    public void AiRunnerPersistsIndependentReplaySnapshotsAndCanStepThroughThem()
    {
        var session = CreateSession(sameSectorDestination: false);
        foreach (var seat in session.State.Seats)
        {
            seat.IsAi = true;
            seat.StrategyId = AiStrategyIds.Balanced;
        }

        var recorder = new GameReplayRecorder(session.State);
        var result = new AiGameRunner().Run(session, recorder, maximumTurnNumber: 1);
        var replayPath = Path.Combine(Path.GetTempPath(), $"4000ad-{Guid.NewGuid():N}.json");
        try
        {
            var savedPath = recorder.Save(replayPath);
            var replay = GameReplayPlayer.Load(savedPath);

            Assert.True(result.ActionsTaken > 0);
            Assert.Equal("Turn limit reached.", result.StopReason);
            Assert.Equal(2, replay.Document.SchemaVersion);
            Assert.True(replay.Document.Frames.Count > 1);
            Assert.Empty(replay.Document.Frames[0].State.Events);
            Assert.NotEmpty(replay.Document.Frames[0].Events);
            Assert.Empty(replay.Document.Frames[0].State.WarpJourneys);
            Assert.True(replay.MoveNext());
            Assert.NotEmpty(replay.CurrentFrame.State.WarpJourneys);
            Assert.Empty(replay.CurrentFrame.State.Events);
            Assert.NotEmpty(replay.CurrentFrame.Events);
            Assert.All(
                replay.CurrentFrame.Events,
                gameEvent => Assert.True(
                    gameEvent.Sequence > replay.Document.Frames[0].Events[^1].Sequence));
            Assert.True(replay.MovePrevious());
            Assert.Empty(replay.CurrentFrame.State.WarpJourneys);
        }
        finally
        {
            if (File.Exists(replayPath))
            {
                File.Delete(replayPath);
            }
        }
    }

    private static GameSession CreateSession(
        bool sameSectorDestination,
        int neutralBlueShips = 0,
        int[]? initialRedWarpShips = null,
        int[]? initialBlueWarpShips = null,
        bool blueAlliedWithRed = false,
        bool neutralHasPopulation = true,
        bool neutralHasResources = true,
        int initialRedNeutralShips = 0,
        int redStartingShips = 10,
        int blueStartingShips = 10,
        bool allowUndeclaredWarpDestinations = false,
        bool useDiceBattleResolution = false,
        bool rerollTiedBattleDice = false,
        bool useBattleDiceModifiers = false,
        bool neutralAlternateDifferentColor = false,
        Random? battleRandom = null)
    {
        var firstSector = new SectorDefinition { Id = "sector-a", Row = 0, Column = 0 };
        var middleSector = sameSectorDestination
            ? firstSector
            : new SectorDefinition { Id = "sector-b", Row = 0, Column = 1 };
        var lastSector = new SectorDefinition { Id = "sector-c", Row = 0, Column = 2 };
        var starTypes = new List<StarTypeDefinition>
        {
            new()
            {
                Id = "type",
                Name = "Test",
                DisplayColor = "#FFFFFF"
            }
        };
        if (neutralAlternateDifferentColor)
        {
            starTypes.Add(new StarTypeDefinition
            {
                Id = "other-type",
                Name = "Other",
                DisplayColor = "#000000"
            });
        }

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
                StarTypes = starTypes,
                Stars =
                [
                    CreateStar("home-red", "Red Home", firstSector.Id, isHomeStar: true),
                    CreateStar(
                        "neutral",
                        "Neutral",
                        middleSector.Id,
                        hasPopulation: neutralHasPopulation,
                        hasResources: neutralHasResources),
                    CreateStar(
                        "neutral-alternate",
                        "Neutral Alternate",
                        middleSector.Id,
                        starTypeId: neutralAlternateDifferentColor ? "other-type" : "type"),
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
                                StartingShips = redStartingShips
                            },
                            new VariantForceSetupDefinition
                            {
                                ForceId = "force-blue",
                                IsActive = true,
                                HomeStarId = "home-blue",
                                StartingShips = blueStartingShips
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

        if (blueAlliedWithRed)
        {
            scenario.Variants.Variants[0].SeatForceAssignments
                .Find(assignment => assignment.ForceId == "force-blue")!
                .TeamId = "Red";
        }

        var state = new GameSetupService().CreateNewGame(
            scenario,
            "test-variant",
            2,
            allowUndeclaredWarpDestinations,
            useDiceBattleResolution,
            rerollTiedBattleDice,
            useBattleDiceModifiers);
        if (blueAlliedWithRed)
        {
            state.Forces.Add(new GameForceState
            {
                Id = "force-defender",
                Name = "Defender",
                TeamId = "Blue",
                IsActive = true
            });
        }

        if (neutralBlueShips > 0)
        {
            var neutralStar = state.Stars.Find(star => star.Id == "neutral")!;
            var defendingForceId = blueAlliedWithRed ? "force-defender" : "force-blue";
            neutralStar.ControllerForceId = defendingForceId;
            neutralStar.ShipStacks.Add(new ShipStackState
            {
                ForceId = defendingForceId,
                ShipCount = neutralBlueShips
            });
        }

        if (initialRedNeutralShips > 0)
        {
            var neutralStar = state.Stars.Find(star => star.Id == "neutral")!;
            neutralStar.ControllerForceId = "force-red";
            neutralStar.ShipStacks.Add(new ShipStackState
            {
                ForceId = "force-red",
                ShipCount = initialRedNeutralShips
            });
        }

        AddInitialWarpJourneys(state, "force-red", initialRedWarpShips);
        AddInitialWarpJourneys(state, "force-blue", initialBlueWarpShips);

        var session = new GameSession(scenario, state, battleRandom);
        session.Start();
        return session;
    }

    private static void AddInitialWarpJourneys(GameState state, string forceId, int[]? shipCounts)
    {
        if (shipCounts != null)
        {
            for (var index = 0; index < shipCounts.Length; index++)
            {
                state.WarpJourneys.Add(new WarpJourneyState
                {
                    Id = $"preloaded-{forceId}-warp-{index + 1}",
                    OwnerForceId = forceId,
                    WarpNumber = index + 1,
                    OriginStarId = "home-red",
                    DestinationStarId = "neutral",
                    TravelTimeTurns = 2,
                    HyperspaceLevel = 1,
                    ShipStacks =
                    [
                        new ShipStackState
                        {
                            ForceId = forceId,
                            ShipCount = shipCounts[index]
                        }
                    ]
                });
            }
        }

    }

    private static StarDefinition CreateStar(
        string id,
        string name,
        string sectorId,
        bool isHomeStar = false,
        bool hasPopulation = true,
        bool hasResources = true,
        string starTypeId = "type")
    {
        return new StarDefinition
        {
            Id = id,
            Name = name,
            SectorId = sectorId,
            StarTypeId = starTypeId,
            HasPopulation = hasPopulation,
            HasResources = hasResources,
            IsHomeStar = isHomeStar
        };
    }

    private sealed class SequenceRandom(params int[] values) : Random
    {
        private int _index;

        public override int Next(int minValue, int maxValue)
        {
            if (_index >= values.Length)
            {
                throw new InvalidOperationException("The scripted random sequence is exhausted.");
            }

            var value = values[_index++];
            if (value < minValue || value >= maxValue)
            {
                throw new InvalidOperationException(
                    $"Scripted value {value} is outside [{minValue}, {maxValue}).");
            }

            return value;
        }
    }
}
