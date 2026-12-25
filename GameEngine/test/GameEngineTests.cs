using System;
using System.IO;
using System.Runtime.CompilerServices;
using Xunit;
using com.csutil.model.immutable;
using com.heynow.games;

namespace test;

public class GameEngineTests {
    [Fact]
    public void StartsAtCenterWithNamedConstants() {
        var ge = new GameEngine(1);
        var state = ge.GetState();
        Assert.Equal(GameEngine.StartSize, state.size);
        Assert.Equal(GameEngine.StartX, state.x);
        Assert.Equal(GameEngine.StartY, state.y);
        Assert.Equal(GameEngine.Status.Playing, state.status);
        Assert.False(state.foodX == state.x && state.foodY == state.y);
        Assert.True(GameEngine.InBounds(state.foodX, state.foodY));
        Assert.False(GameEngine.AllowDiagonals);
        Assert.Equal(1, GameEngine.FoodCount);
    }

    [Fact]
    public void MoveChangesPosition() {
        var ge = new GameEngine(1);
        var result = ge.MoveEast();
        Assert.True(result.Accepted);
        Assert.True(result.Moved);
        Assert.Equal(GameEngine.StartX + 1, ge.GetState().x);
        Assert.Equal(GameEngine.StartY, ge.GetState().y);
    }

    [Fact]
    public void OffBoardMoveIsRejectedAndLeavesStateUnchanged() {
        GameEngine? ge = null;
        for (int seed = 1; seed < 200; seed++) {
            var candidate = new GameEngine(seed);
            while (candidate.GetState().x > 0 && !candidate.GetState().IsOver) {
                candidate.MoveWest();
            }
            if (!candidate.GetState().IsOver && candidate.GetState().x == 0) {
                ge = candidate;
                break;
            }
        }
        Assert.NotNull(ge);
        var before = ge!.ComputeStateHash();
        var x = ge.GetState().x;
        var y = ge.GetState().y;
        var result = ge.MoveWest();
        Assert.False(result.Accepted);
        Assert.Equal("That move leaves the board.", result.RejectReason);
        Assert.Equal(before, ge.ComputeStateHash());
        Assert.Equal(x, ge.GetState().x);
        Assert.Equal(y, ge.GetState().y);
    }

    [Fact]
    public void EatingFoodGrowsAndRespawnsFood() {
        var ge = new GameEngine(FindSeedWithFoodNextToStart());
        var foodX = ge.GetState().foodX;
        var foodY = ge.GetState().foodY;
        WalkTo(ge, foodX, foodY);
        var state = ge.GetState();
        Assert.Equal(GameEngine.StartSize + 1, state.size);
        Assert.Equal(0, state.movesWithoutFood);
        Assert.False(state.foodX == state.x && state.foodY == state.y);
        Assert.Equal(GameEngine.Status.Playing, state.status);
    }

    [Fact]
    public void ShrinksAfterMovesWithoutFood() {
        var ge = new GameEngine(FindSeedWhereStartIsNotAdjacentToFood());
        int startSize = ge.GetState().size;
        WanderWithoutEating(ge, GameEngine.ShrinkEveryMoves);
        Assert.Equal(startSize - 1, ge.GetState().size);
        Assert.Equal(0, ge.GetState().movesWithoutFood);
        Assert.True(ge.LastMove!.Shrank);
    }

    [Fact]
    public void WinOnReachingSizeFive() {
        var ge = PlayUntil(seedStart: 1, wantWin: true);
        Assert.Equal(GameEngine.Status.Won, ge.GetState().status);
        Assert.Equal(GameEngine.WinSize, ge.GetState().size);
        var after = ge.MoveEast();
        Assert.False(after.Accepted);
        Assert.Equal(GameEngine.Status.Won, ge.GetState().status);
    }

    [Fact]
    public void LoseWhenShrinkingAway() {
        var ge = new GameEngine(FindSeedWhereStartIsNotAdjacentToFood());
        while (!ge.GetState().IsOver) {
            WanderWithoutEating(ge, 1);
        }
        Assert.Equal(GameEngine.Status.Lost, ge.GetState().status);
        Assert.Equal(0, ge.GetState().size);
        var hash = ge.ComputeStateHash();
        var rejected = ge.MoveSouth();
        Assert.False(rejected.Accepted);
        Assert.Equal(hash, ge.ComputeStateHash());
    }

    [Fact]
    public void SameSeedGivesTheSameGame() {
        var a = new GameEngine(42);
        var b = new GameEngine(42);
        Assert.Equal(a.ComputeStateHash(), b.ComputeStateHash());
        Assert.Equal(a.GetState().foodX, b.GetState().foodX);
        Assert.Equal(a.GetState().foodY, b.GetState().foodY);

        foreach (var dir in new[] {
            GameEngine.Direction.East,
            GameEngine.Direction.South,
            GameEngine.Direction.West,
            GameEngine.Direction.North
        }) {
            a.Move(dir);
            b.Move(dir);
            Assert.Equal(a.ComputeStateHash(), b.ComputeStateHash());
        }
    }

    [Fact]
    public void DifferentSeedsCanPlaceFoodDifferently() {
        var a = new GameEngine(1);
        bool foundDifference = false;
        for (int seed = 2; seed < 50; seed++) {
            var b = new GameEngine(seed);
            if (a.GetState().foodX != b.GetState().foodX || a.GetState().foodY != b.GetState().foodY) {
                foundDifference = true;
                break;
            }
        }
        Assert.True(foundDifference);
    }

    [Fact]
    public void TwoEnginesAreIndependent() {
        var first = new GameEngine(7);
        var second = new GameEngine(7);
        first.MoveEast();
        Assert.Equal(GameEngine.StartX + 1, first.GetState().x);
        Assert.Equal(GameEngine.StartX, second.GetState().x);
    }

    [Fact]
    public void GrowAndShrinkStillWorkForTheUnitySampleScene() {
        var ge = new GameEngine(1);
        int size = 0;
        ge.GetStore().AddStateChangeListener(state => state.size, s => { size = s; });
        ge.Grow();
        Assert.Equal(GameEngine.StartSize + 1, size);
        ge.Shrink();
        Assert.Equal(GameEngine.StartSize, size);
        Assert.Throws<InvalidOperationException>(() => ge.GetRecording());
    }

    [Fact]
    public void GrowAfterAMoveInvalidatesTheRecording() {
        var ge = new GameEngine(1);
        ge.MoveEast();
        ge.Grow();
        ge.MoveSouth();
        ge.MoveWest();
        ge.MoveNorth();
        ge.MoveNorth();
        ge.MoveWest();
        var ex = Assert.Throws<InvalidOperationException>(() => ge.GetRecording());
        Assert.Contains("no longer valid", ex.Message);
    }

    [Fact]
    public void GrowWithNoMovesInvalidatesTheRecording() {
        var ge = new GameEngine(1);
        ge.Grow();
        Assert.Throws<InvalidOperationException>(() => ge.GetRecording());
    }

    [Fact]
    public void ShrinkAfterAWinInvalidatesTheRecording() {
        var ge = PlayUntil(seedStart: 1, wantWin: true);
        Assert.Equal(GameEngine.Status.Won, ge.GetState().status);
        ge.Shrink();
        Assert.Equal(4, ge.GetState().size);
        Assert.Equal(GameEngine.Status.Won, ge.GetState().status);
        Assert.Throws<InvalidOperationException>(() => ge.GetRecording());
    }

    [Fact]
    public void NoNewRandomInGameEngineSrc() {
        var srcDir = FindEngineSrc();
        foreach (var file in Directory.GetFiles(srcDir, "*.cs")) {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("new Random(", text);
            Assert.DoesNotContain("System.Random", text);
        }
    }

    internal static GameEngine PlayUntil(int seedStart, bool wantWin) {
        for (int seed = seedStart; seed < seedStart + 200; seed++) {
            var ge = new GameEngine(seed);
            int guard = 0;
            while (!ge.GetState().IsOver && guard++ < 200) {
                StepTowardFood(ge);
            }
            if (wantWin && ge.GetState().status == GameEngine.Status.Won) {
                return ge;
            }
            if (!wantWin && ge.GetState().status == GameEngine.Status.Lost) {
                return ge;
            }
        }
        throw new InvalidOperationException(wantWin ? "Could not produce a win." : "Could not produce a loss.");
    }

    internal static void StepTowardFood(GameEngine ge) {
        var s = ge.GetState();
        if (s.x < s.foodX) { ge.MoveEast(); return; }
        if (s.x > s.foodX) { ge.MoveWest(); return; }
        if (s.y < s.foodY) { ge.MoveSouth(); return; }
        if (s.y > s.foodY) { ge.MoveNorth(); return; }
    }

    internal static void WalkTo(GameEngine ge, int x, int y) {
        int guard = 0;
        while ((ge.GetState().x != x || ge.GetState().y != y) && !ge.GetState().IsOver && guard++ < 50) {
            var s = ge.GetState();
            if (s.x < x) { ge.MoveEast(); }
            else if (s.x > x) { ge.MoveWest(); }
            else if (s.y < y) { ge.MoveSouth(); }
            else { ge.MoveNorth(); }
        }
    }

    internal static void WanderWithoutEating(GameEngine ge, int moves) {
        for (int i = 0; i < moves && !ge.GetState().IsOver; i++) {
            var s = ge.GetState();
            GameEngine.Direction dir;
            if (s.x < GameEngine.BoardSize - 1 && !(s.x + 1 == s.foodX && s.y == s.foodY)) {
                dir = GameEngine.Direction.East;
            } else if (s.x > 0 && !(s.x - 1 == s.foodX && s.y == s.foodY)) {
                dir = GameEngine.Direction.West;
            } else if (s.y < GameEngine.BoardSize - 1 && !(s.x == s.foodX && s.y + 1 == s.foodY)) {
                dir = GameEngine.Direction.South;
            } else {
                dir = GameEngine.Direction.North;
            }
            var result = ge.Move(dir);
            Assert.True(result.Accepted);
            Assert.False(result.Ate);
        }
    }

    internal static int FindSeedWithFoodNextToStart() {
        for (int seed = 1; seed < 500; seed++) {
            var s = GameEngine.CreateInitialState(seed);
            int dist = Math.Abs(s.foodX - s.x) + Math.Abs(s.foodY - s.y);
            if (dist == 1) {
                return seed;
            }
        }
        throw new InvalidOperationException("No seed with adjacent food.");
    }

    internal static int FindSeedWhereStartIsNotAdjacentToFood() {
        for (int seed = 1; seed < 500; seed++) {
            var s = GameEngine.CreateInitialState(seed);
            int dist = Math.Abs(s.foodX - s.x) + Math.Abs(s.foodY - s.y);
            if (dist > 2) {
                return seed;
            }
        }
        throw new InvalidOperationException("No seed with distant food.");
    }

    internal static string FindEngineSrc([CallerFilePath] string testFile = "") {
        return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(testFile)!, "..", "src"));
    }
}
