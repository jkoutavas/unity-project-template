#nullable enable

using System;
using System.Globalization;
using System.Text;
using com.csutil.model.immutable;

/**
 * Capsule game: a piece on a 5x5 board eats food, grows, and shrinks if it
 * goes too long without eating. Front ends send moves; this engine applies
 * the rules, owns the RNG, and can record a match for replay.
 *
 * Start every new match with a new GameEngine instance. Never reuse one.
 **/
namespace com.heynow.games {
    public class GameEngine {
        public const string Version = "0.1.0";

        public const int BoardSize = 5;
        public const int StartX = 2;
        public const int StartY = 2;
        public const int StartSize = 2;
        public const int WinSize = 5;
        public const int ShrinkEveryMoves = 6;
        public const int FoodCount = 1;
        public const bool AllowDiagonals = false;

        public enum Direction {
            North,
            South,
            East,
            West
        }

        public enum Status {
            Playing,
            Won,
            Lost
        }

        public class State {
            public readonly int size;
            public readonly int x;
            public readonly int y;
            public readonly int foodX;
            public readonly int foodY;
            public readonly int movesWithoutFood;
            public readonly int moveCount;
            public readonly Status status;
            public readonly int seed;
            public readonly ulong rngState;

            public State(
                int size,
                int x,
                int y,
                int foodX,
                int foodY,
                int movesWithoutFood,
                int moveCount,
                Status status,
                int seed,
                ulong rngState) {
                this.size = size;
                this.x = x;
                this.y = y;
                this.foodX = foodX;
                this.foodY = foodY;
                this.movesWithoutFood = movesWithoutFood;
                this.moveCount = moveCount;
                this.status = status;
                this.seed = seed;
                this.rngState = rngState;
            }

            public bool IsOver => status != Status.Playing;
        }

        /// <summary>
        /// What happened when a front end asked the capsule to move.
        /// Rejected moves leave state unchanged and are not recorded.
        /// </summary>
        public sealed class MoveResult {
            public bool Accepted { get; }
            public string? RejectReason { get; }
            public Direction Direction { get; }
            public int FromX { get; }
            public int FromY { get; }
            public int ToX { get; }
            public int ToY { get; }
            public bool Moved { get; }
            public bool Ate { get; }
            public bool Grew { get; }
            public bool Shrank { get; }
            public bool Won { get; }
            public bool Lost { get; }
            public int Size { get; }
            public string StateHash { get; }

            public MoveResult(
                bool accepted,
                string? rejectReason,
                Direction direction,
                int fromX,
                int fromY,
                int toX,
                int toY,
                bool moved,
                bool ate,
                bool grew,
                bool shrank,
                bool won,
                bool lost,
                int size,
                string stateHash) {
                Accepted = accepted;
                RejectReason = rejectReason;
                Direction = direction;
                FromX = fromX;
                FromY = fromY;
                ToX = toX;
                ToY = toY;
                Moved = moved;
                Ate = ate;
                Grew = grew;
                Shrank = shrank;
                Won = won;
                Lost = lost;
                Size = size;
                StateHash = stateHash;
            }

            public string Describe() {
                if (!Accepted) {
                    return RejectReason ?? "rejected";
                }
                var sb = new StringBuilder();
                sb.Append("moved ").Append(DirectionName(Direction));
                if (Ate) { sb.Append(", ate"); }
                if (Grew) { sb.Append(", grew to ").Append(Size); }
                if (Shrank) { sb.Append(", shrank to ").Append(Size); }
                if (Won) { sb.Append(", won"); }
                if (Lost) { sb.Append(", lost"); }
                return sb.ToString();
            }
        }

        private readonly State initialState;
        public DataStore<State> store;
        private GameRecording? recording;
        private bool recordingInvalidated;
        public MoveResult? LastMove { get; private set; }

        public int Seed => initialState.seed;

        public GameEngine() : this(GameRng.CreateRandomSeed()) { }

        public GameEngine(int seed) {
            initialState = CreateInitialState(seed);
            store = new DataStore<State>(Reducers.ReduceState, initialState);
            BeginRecording();
        }

        public DataStore<State> GetStore() => store;

        public State GetState() => store.GetState();

        public static State CreateInitialState(int seed) {
            var rng = new GameRng(seed);
            PlaceFood(rng, StartX, StartY, out int foodX, out int foodY);
            return new State(
                StartSize,
                StartX,
                StartY,
                foodX,
                foodY,
                0,
                0,
                Status.Playing,
                seed,
                rng.State);
        }

        public MoveResult Move(Direction direction) {
            var before = store.GetState();
            if (before.IsOver) {
                LastMove = Rejected(direction, before, "The game is already over.");
                return LastMove;
            }

            Delta(direction, out int dx, out int dy);
            int toX = before.x + dx;
            int toY = before.y + dy;
            if (!InBounds(toX, toY)) {
                LastMove = Rejected(direction, before, "That move leaves the board.");
                return LastMove;
            }

            store.Dispatch(new Actions.Move { direction = direction });
            var after = store.GetState();
            bool ate = before.foodX == toX && before.foodY == toY;
            LastMove = new MoveResult(
                true,
                null,
                direction,
                before.x,
                before.y,
                after.x,
                after.y,
                true,
                ate,
                after.size > before.size,
                after.size < before.size,
                after.status == Status.Won,
                after.status == Status.Lost,
                after.size,
                ComputeStateHash(after));

            if (recording != null) {
                recording.Moves.Add(new RecordedMove {
                    Direction = DirectionCode(direction),
                    StateHash = LastMove.StateHash
                });
                recording.FinalStateHash = LastMove.StateHash;
            }

            return LastMove;
        }

        public MoveResult MoveNorth() => Move(Direction.North);
        public MoveResult MoveSouth() => Move(Direction.South);
        public MoveResult MoveEast() => Move(Direction.East);
        public MoveResult MoveWest() => Move(Direction.West);

        // SampleScene still wires Grow/Shrink buttons to these methods.
        // The capsule game itself grows and shrinks from the move rules.
        // These calls are not recorded, so a size change invalidates the recording.
        public void Grow() {
            var before = store.GetState();
            store.Dispatch(new Actions.Grow());
            InvalidateRecordingIfStateChanged(before);
        }

        public void Shrink() {
            var before = store.GetState();
            store.Dispatch(new Actions.Shrink());
            InvalidateRecordingIfStateChanged(before);
        }

        public GameRecording GetRecording() {
            if (recordingInvalidated || recording == null) {
                throw new InvalidOperationException(
                    "This recording is no longer valid. Grow() and Shrink() are not part of the recorded capsule game.");
            }
            recording.FinalStateHash = ComputeStateHash();
            return recording;
        }

        private void BeginRecording() {
            recordingInvalidated = false;
            recording = new GameRecording {
                FormatVersion = GameRecording.CurrentFormatVersion,
                EngineVersion = Version,
                CreatedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                RngAlgorithm = GameRng.AlgorithmName,
                Seed = initialState.seed,
                BoardColumns = BoardSize,
                BoardRows = BoardSize,
                InitialStateHash = ComputeStateHash(initialState),
                FinalStateHash = ComputeStateHash(initialState)
            };
        }

        private void InvalidateRecordingIfStateChanged(State before) {
            if (recording == null || recordingInvalidated) {
                return;
            }
            if (!string.Equals(ComputeStateHash(before), ComputeStateHash(), StringComparison.Ordinal)) {
                recording = null;
                recordingInvalidated = true;
            }
        }

        public string ComputeStateHash() => ComputeStateHash(store.GetState());

        public static string ComputeStateHash(State state) {
            ulong hash = 14695981039346656037UL;
            hash = Fnv1a(hash, (ulong)(uint)state.size);
            hash = Fnv1a(hash, (ulong)(uint)state.x);
            hash = Fnv1a(hash, (ulong)(uint)state.y);
            hash = Fnv1a(hash, (ulong)(uint)state.foodX);
            hash = Fnv1a(hash, (ulong)(uint)state.foodY);
            hash = Fnv1a(hash, (ulong)(uint)state.movesWithoutFood);
            hash = Fnv1a(hash, (ulong)(uint)state.moveCount);
            hash = Fnv1a(hash, (ulong)(uint)state.status);
            hash = Fnv1a(hash, (ulong)(uint)state.seed);
            hash = Fnv1a(hash, state.rngState);
            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }

        public static bool TryParseDirection(string text, out Direction direction) {
            direction = Direction.North;
            if (string.IsNullOrWhiteSpace(text)) {
                return false;
            }
            switch (text.Trim().ToLowerInvariant()) {
                case "n":
                case "north":
                    direction = Direction.North;
                    return true;
                case "s":
                case "south":
                    direction = Direction.South;
                    return true;
                case "e":
                case "east":
                    direction = Direction.East;
                    return true;
                case "w":
                case "west":
                    direction = Direction.West;
                    return true;
                default:
                    return false;
            }
        }

        public static string DirectionCode(Direction direction) {
            switch (direction) {
                case Direction.North: return "n";
                case Direction.South: return "s";
                case Direction.East: return "e";
                case Direction.West: return "w";
                default: throw new ArgumentOutOfRangeException(nameof(direction));
            }
        }

        public static string DirectionName(Direction direction) {
            switch (direction) {
                case Direction.North: return "north";
                case Direction.South: return "south";
                case Direction.East: return "east";
                case Direction.West: return "west";
                default: throw new ArgumentOutOfRangeException(nameof(direction));
            }
        }

        public static bool InBounds(int x, int y) {
            return x >= 0 && y >= 0 && x < BoardSize && y < BoardSize;
        }

        internal static void PlaceFood(GameRng rng, int capsuleX, int capsuleY, out int foodX, out int foodY) {
            int empty = BoardSize * BoardSize - 1;
            int pick = rng.Next(empty);
            int seen = 0;
            for (int y = 0; y < BoardSize; y++) {
                for (int x = 0; x < BoardSize; x++) {
                    if (x == capsuleX && y == capsuleY) {
                        continue;
                    }
                    if (seen == pick) {
                        foodX = x;
                        foodY = y;
                        return;
                    }
                    seen++;
                }
            }
            throw new InvalidOperationException("No empty square available for food.");
        }

        private MoveResult Rejected(Direction direction, State state, string reason) {
            return new MoveResult(
                false,
                reason,
                direction,
                state.x,
                state.y,
                state.x,
                state.y,
                false,
                false,
                false,
                false,
                false,
                false,
                state.size,
                ComputeStateHash(state));
        }

        private static void Delta(Direction direction, out int dx, out int dy) {
            dx = 0;
            dy = 0;
            switch (direction) {
                case Direction.North: dy = -1; break;
                case Direction.South: dy = 1; break;
                case Direction.East: dx = 1; break;
                case Direction.West: dx = -1; break;
                default: throw new ArgumentOutOfRangeException(nameof(direction));
            }
        }

        private static ulong Fnv1a(ulong hash, ulong value) {
            unchecked {
                for (int i = 0; i < 8; i++) {
                    hash ^= (value >> (i * 8)) & 0xff;
                    hash *= 1099511628211UL;
                }
                return hash;
            }
        }

        public class Actions {
            public class Move : Actions { public Direction direction; }
            public class Grow : Actions { }
            public class Shrink : Actions { }
        }

        public static class Reducers {
            public static State ReduceState(State previousState, object action) {
                if (action is Actions.Move move) {
                    return ReduceMove(previousState, move.direction);
                }
                if (action is Actions.Grow && previousState.size < WinSize) {
                    return Copy(previousState, size: previousState.size + 1);
                }
                if (action is Actions.Shrink && previousState.size > 1) {
                    return Copy(previousState, size: previousState.size - 1);
                }
                return previousState;
            }

            private static State ReduceMove(State previousState, Direction direction) {
                if (previousState.IsOver) {
                    return previousState;
                }

                Delta(direction, out int dx, out int dy);
                int toX = previousState.x + dx;
                int toY = previousState.y + dy;
                if (!InBounds(toX, toY)) {
                    return previousState;
                }

                int size = previousState.size;
                int movesWithoutFood = previousState.movesWithoutFood;
                int foodX = previousState.foodX;
                int foodY = previousState.foodY;
                ulong rngState = previousState.rngState;
                var status = previousState.status;

                bool ate = toX == foodX && toY == foodY;
                if (ate) {
                    size += 1;
                    movesWithoutFood = 0;
                    if (size >= WinSize) {
                        status = Status.Won;
                    } else {
                        var rng = new GameRng(rngState);
                        PlaceFood(rng, toX, toY, out foodX, out foodY);
                        rngState = rng.State;
                    }
                } else {
                    movesWithoutFood += 1;
                    if (movesWithoutFood >= ShrinkEveryMoves) {
                        size -= 1;
                        movesWithoutFood = 0;
                        if (size <= 0) {
                            size = 0;
                            status = Status.Lost;
                        }
                    }
                }

                return new State(
                    size,
                    toX,
                    toY,
                    foodX,
                    foodY,
                    movesWithoutFood,
                    previousState.moveCount + 1,
                    status,
                    previousState.seed,
                    rngState);
            }

            private static State Copy(State previousState, int size) {
                return new State(
                    size,
                    previousState.x,
                    previousState.y,
                    previousState.foodX,
                    previousState.foodY,
                    previousState.movesWithoutFood,
                    previousState.moveCount,
                    previousState.status,
                    previousState.seed,
                    previousState.rngState);
            }
        }
    }
}
