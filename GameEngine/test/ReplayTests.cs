using System;
using System.IO;
using Xunit;
using com.heynow.games;
using Newtonsoft.Json.Linq;

namespace test;

public class ReplayTests {
    [Fact]
    public void SaveThenReplayMatches() {
        var live = GameEngineTests.PlayUntil(1, wantWin: true);
        var json = live.GetRecording().ToJson();
        var recording = GameRecording.FromJson(json);
        Assert.Equal(1, recording.FormatVersion);
        Assert.Equal(GameEngine.Version, recording.EngineVersion);
        Assert.Equal(live.Seed, recording.Seed);
        Assert.Equal(live.GetRecording().Moves.Count, recording.Moves.Count);

        var replayer = new GameReplayer(recording);
        replayer.StepAll();
        Assert.Equal(live.ComputeStateHash(), replayer.Engine.ComputeStateHash());
        Assert.Equal(live.GetState().status, replayer.State.status);
        Assert.Equal(live.GetState().size, replayer.State.size);
        Assert.Equal(replayer.TotalSteps, replayer.CurrentStep);
    }

    [Fact]
    public void WrongSeedIsDetected() {
        var live = GameEngineTests.PlayUntil(1, wantWin: true);
        var obj = JObject.Parse(live.GetRecording().ToJson());
        obj["seed"] = live.Seed + 1;
        var replayerError = Assert.Throws<ReplayHashMismatchException>(() => GameReplayer.FromJson(obj.ToString()));
        Assert.Equal(0, replayerError.StepNumber);
    }

    [Fact]
    public void AlteredMoveIsDetected() {
        var live = GameEngineTests.PlayUntil(1, wantWin: true);
        var recording = live.GetRecording();
        Assert.True(recording.Moves.Count > 0);
        var original = recording.Moves[0].Direction;
        recording.Moves[0].Direction = original == "e" ? "w" : "e";
        var replayer = new GameReplayer(recording);
        var ex = Assert.ThrowsAny<ReplayException>(() => replayer.StepForward());
        Assert.True(ex is ReplayHashMismatchException || ex is ReplayIllegalMoveException);
        if (ex is ReplayHashMismatchException hash) {
            Assert.Equal(1, hash.StepNumber);
        }
        if (ex is ReplayIllegalMoveException illegal) {
            Assert.Equal(1, illegal.StepNumber);
        }
    }

    [Fact]
    public void EngineVersionMismatchIsReported() {
        var live = new GameEngine(3);
        live.MoveEast();
        var obj = JObject.Parse(live.GetRecording().ToJson());
        obj["engineVersion"] = "9.9.9";
        var ex = Assert.Throws<ReplayVersionMismatchException>(() => GameReplayer.FromJson(obj.ToString()));
        Assert.Equal("9.9.9", ex.RecordedEngineVersion);
        Assert.Equal(GameEngine.Version, ex.CurrentEngineVersion);

        var allowed = GameReplayer.FromJson(obj.ToString(), new ReplayOptions { AllowEngineVersionMismatch = true });
        Assert.True(allowed.EngineVersionMismatch);
        allowed.StepAll();
    }

    [Fact]
    public void SteppingBackwardsMatchesReplayingFromTheStart() {
        var live = GameEngineTests.PlayUntil(1, wantWin: true);
        var recording = GameRecording.FromJson(live.GetRecording().ToJson());
        var fromStart = new GameReplayer(recording);
        var hashes = new string[fromStart.TotalSteps + 1];
        hashes[0] = fromStart.Engine.ComputeStateHash();
        while (!fromStart.IsComplete) {
            fromStart.StepForward();
            hashes[fromStart.CurrentStep] = fromStart.Engine.ComputeStateHash();
        }

        var stepper = new GameReplayer(recording);
        stepper.StepAll();
        for (int step = stepper.TotalSteps; step >= 0; step--) {
            var info = stepper.StepTo(step);
            Assert.Equal(step, stepper.CurrentStep);
            Assert.Equal(hashes[step], stepper.Engine.ComputeStateHash());
            Assert.Equal(hashes[step], info.StateHash);
            if (step == 0) {
                Assert.Equal("start", info.Describe());
            } else {
                Assert.True(info.Moved);
            }
        }

        stepper.StepTo(2);
        Assert.Equal(2, stepper.CurrentStep);
        Assert.Equal(hashes[2], stepper.Engine.ComputeStateHash());
        stepper.StepBack();
        Assert.Equal(1, stepper.CurrentStep);
        Assert.Equal(hashes[1], stepper.Engine.ComputeStateHash());
        stepper.StepForward();
        Assert.Equal(2, stepper.CurrentStep);
        Assert.Equal(recording.Moves.Count, stepper.TotalSteps);
    }

    [Fact]
    public void ReplayStepReportsEatGrowShrinkWinAndLoss() {
        var win = GameEngineTests.PlayUntil(1, wantWin: true);
        var winReplay = new GameReplayer(win.GetRecording());
        bool sawEat = false, sawGrow = false, sawWin = false;
        while (!winReplay.IsComplete) {
            var step = winReplay.StepForward();
            sawEat |= step.Ate;
            sawGrow |= step.Grew;
            sawWin |= step.Won;
        }
        Assert.True(sawEat);
        Assert.True(sawGrow);
        Assert.True(sawWin);

        var lose = new GameEngine(GameEngineTests.FindSeedWhereStartIsNotAdjacentToFood());
        while (!lose.GetState().IsOver) {
            GameEngineTests.WanderWithoutEating(lose, 1);
        }
        var loseReplay = new GameReplayer(lose.GetRecording());
        bool sawShrink = false, sawLoss = false;
        while (!loseReplay.IsComplete) {
            var step = loseReplay.StepForward();
            sawShrink |= step.Shrank;
            sawLoss |= step.Lost;
        }
        Assert.True(sawShrink);
        Assert.True(sawLoss);
    }

    [Fact]
    public void RecordingIsReadableJsonWithSeedMovesAndHashes() {
        var live = new GameEngine(11);
        live.MoveEast();
        live.MoveSouth();
        var json = live.GetRecording().ToJson();
        Assert.Contains("\"formatVersion\": 1", json);
        Assert.Contains("\"seed\": 11", json);
        Assert.Contains("\"direction\":", json);
        Assert.Contains("\"stateHash\":", json);
        var parsed = GameRecording.FromJson(json);
        Assert.Equal(2, parsed.Moves.Count);
        Assert.False(string.IsNullOrEmpty(parsed.InitialStateHash));
        Assert.False(string.IsNullOrEmpty(parsed.Moves[1].StateHash));
        Assert.False(string.IsNullOrEmpty(parsed.FinalStateHash));
    }

    [Fact]
    public void HashMismatchLeavesTheReplayerOnTheLastGoodStep() {
        var live = new GameEngine(1);
        live.MoveEast();
        live.MoveSouth();
        live.MoveWest();
        var recording = live.GetRecording();
        string goodHash = recording.Moves[0].StateHash;
        recording.Moves[1].StateHash = "deadbeefdeadbeef";

        var replayer = new GameReplayer(recording);
        replayer.StepForward();
        Assert.Equal(1, replayer.CurrentStep);

        var first = Assert.Throws<ReplayHashMismatchException>(() => replayer.StepForward());
        Assert.Equal(2, first.StepNumber);
        Assert.Equal(1, replayer.CurrentStep);
        Assert.Equal(goodHash, replayer.Engine.ComputeStateHash());
        Assert.Equal(goodHash, replayer.StateHash());
        Assert.Equal(1, replayer.CurrentStepInfo.StepNumber);
        Assert.Equal(replayer.CurrentStep, replayer.CurrentStepInfo.StepNumber);

        var again = Assert.Throws<ReplayHashMismatchException>(() => replayer.StepForward());
        Assert.Equal(2, again.StepNumber);
        Assert.Equal(1, replayer.CurrentStep);

        var back = replayer.StepBack();
        Assert.Equal(0, replayer.CurrentStep);
        Assert.Equal("start", back.Describe());
        Assert.Equal(replayer.Engine.ComputeStateHash(), replayer.CurrentStepInfo.StateHash);
    }

    [Fact]
    public void IllegalMoveLeavesTheReplayerOnTheLastGoodStep() {
        var live = new GameEngine(1);
        live.MoveEast();
        var recording = live.GetRecording();
        recording.Moves.Add(new RecordedMove { Direction = "zzz", StateHash = recording.FinalStateHash });

        var replayer = new GameReplayer(recording);
        replayer.StepForward();
        Assert.Equal(1, replayer.CurrentStep);
        string goodHash = replayer.Engine.ComputeStateHash();

        var first = Assert.Throws<ReplayIllegalMoveException>(() => replayer.StepForward());
        Assert.Equal(2, first.StepNumber);
        Assert.Equal(1, replayer.CurrentStep);
        Assert.Equal(goodHash, replayer.Engine.ComputeStateHash());
        Assert.Equal(1, replayer.CurrentStepInfo.StepNumber);

        var again = Assert.Throws<ReplayIllegalMoveException>(() => replayer.StepForward());
        Assert.Equal(2, again.StepNumber);
        Assert.Equal(1, replayer.CurrentStep);

        replayer.StepBack();
        Assert.Equal(0, replayer.CurrentStep);
        Assert.Equal("start", replayer.CurrentStepInfo.Describe());
    }

    [Fact]
    public void StepToFailureLeavesTheReplayerOnTheLastGoodStep() {
        var live = new GameEngine(1);
        live.MoveEast();
        live.MoveSouth();
        live.MoveWest();
        var recording = live.GetRecording();
        recording.Moves[1].StateHash = "deadbeefdeadbeef";

        var replayer = new GameReplayer(recording);
        var ex = Assert.Throws<ReplayHashMismatchException>(() => replayer.StepTo(3));
        Assert.Equal(2, ex.StepNumber);
        Assert.Equal(1, replayer.CurrentStep);
        Assert.Equal(recording.Moves[0].StateHash, replayer.Engine.ComputeStateHash());
        Assert.Equal(1, replayer.CurrentStepInfo.StepNumber);

        replayer.StepBack();
        Assert.Equal(0, replayer.CurrentStep);
    }

    [Fact]
    public void RecordingAlwaysStartsFromTheOpeningState() {
        Assert.Null(typeof(GameEngine).GetMethod("StartRecording"));
        Assert.Null(typeof(GameEngine).GetMethod("StopRecording"));

        var live = new GameEngine(1);
        live.MoveEast();
        live.MoveSouth();
        var recording = live.GetRecording();
        Assert.Equal(GameEngine.ComputeStateHash(GameEngine.CreateInitialState(1)), recording.InitialStateHash);
        var replayer = new GameReplayer(recording);
        replayer.StepAll();
        Assert.Equal(live.ComputeStateHash(), replayer.Engine.ComputeStateHash());
    }

    [Fact]
    public void MissingMoveHashesAreRejected() {
        var live = new GameEngine(1);
        live.MoveEast();
        live.MoveSouth();
        var obj = JObject.Parse(live.GetRecording().ToJson());
        obj["seed"] = 2;
        foreach (var move in (JArray)obj["moves"]!) {
            ((JObject)move).Remove("stateHash");
        }
        var ex = Assert.Throws<ReplayFormatException>(() => GameReplayer.FromJson(obj.ToString()));
        Assert.Contains("stateHash", ex.Message);
    }

    [Fact]
    public void SteppingToTheEndChecksTheFinalStateHash() {
        var live = new GameEngine(1);
        live.MoveEast();
        live.MoveSouth();
        var recording = live.GetRecording();
        recording.FinalStateHash = "ffffffffffffffff";

        var replayer = new GameReplayer(recording);
        replayer.StepForward();
        Assert.Equal(1, replayer.CurrentStep);
        var ex = Assert.Throws<ReplayHashMismatchException>(() => replayer.StepForward());
        Assert.True(ex.IsFinal);
        Assert.Equal(2, ex.StepNumber);
        Assert.Equal(1, replayer.CurrentStep);
        Assert.Equal(recording.Moves[0].StateHash, replayer.Engine.ComputeStateHash());
        Assert.Equal(1, replayer.CurrentStepInfo.StepNumber);
    }

    [Fact]
    public void EmptyRecordingWithWrongFinalHashIsReportedAsAFinalMismatch() {
        var live = new GameEngine(1);
        var recording = live.GetRecording();
        recording.FinalStateHash = "ffffffffffffffff";
        var ex = Assert.Throws<ReplayHashMismatchException>(() => new GameReplayer(recording));
        Assert.True(ex.IsFinal);
        Assert.Equal(0, ex.StepNumber);
        Assert.Contains("Final state hash mismatch", ex.Message);
        Assert.DoesNotContain("initial state", ex.Message);
    }
}

internal static class ReplayTestExtensions {
    public static string StateHash(this GameReplayer replayer) => replayer.CurrentStepInfo.StateHash;
}
