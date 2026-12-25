#nullable enable

using System;
using System.Collections.Generic;

namespace com.heynow.games {
    public class ReplayException : Exception {
        public ReplayException(string message) : base(message) { }
        public ReplayException(string message, Exception inner) : base(message, inner) { }
    }

    public sealed class ReplayFormatException : ReplayException {
        public ReplayFormatException(string message) : base(message) { }
        public ReplayFormatException(string message, Exception inner) : base(message, inner) { }
    }

    public sealed class ReplayVersionMismatchException : ReplayException {
        public string RecordedEngineVersion { get; }
        public string CurrentEngineVersion { get; }

        public ReplayVersionMismatchException(string recordedVersion, string currentVersion)
            : base($"Recording was created with engine version '{recordedVersion}', but current engine is '{currentVersion}'.") {
            RecordedEngineVersion = recordedVersion;
            CurrentEngineVersion = currentVersion;
        }
    }

    public sealed class ReplayIllegalMoveException : ReplayException {
        public int StepNumber { get; }
        public string Direction { get; }
        public string EngineError { get; }

        public ReplayIllegalMoveException(int stepNumber, string direction, string engineError)
            : base($"Illegal move at step #{stepNumber} ({direction}): {engineError}") {
            StepNumber = stepNumber;
            Direction = direction;
            EngineError = engineError;
        }
    }

    public sealed class ReplayHashMismatchException : ReplayException {
        public int StepNumber { get; }
        public string ExpectedHash { get; }
        public string ActualHash { get; }

        public bool IsFinal { get; }

        public ReplayHashMismatchException(int stepNumber, string expectedHash, string actualHash, bool isFinal = false)
            : base(isFinal
                ? $"Final state hash mismatch after step #{stepNumber}: expected '{expectedHash}', got '{actualHash}'."
                : stepNumber == 0
                    ? $"State hash mismatch at initial state before step #1: expected '{expectedHash}', got '{actualHash}'."
                    : $"State hash mismatch at step #{stepNumber}: expected '{expectedHash}', got '{actualHash}'.") {
            StepNumber = stepNumber;
            ExpectedHash = expectedHash;
            ActualHash = actualHash;
            IsFinal = isFinal;
        }
    }

    public sealed class ReplayOptions {
        /// <summary>
        /// When false (default), loading a recording whose engineVersion differs from
        /// GameEngine.Version throws ReplayVersionMismatchException. When true, loading
        /// is allowed and GameReplayer.EngineVersionMismatch is set so callers can surface it.
        /// </summary>
        public bool AllowEngineVersionMismatch { get; set; } = false;

        /// <summary>
        /// When true (default), verifies initialStateHash and every move's stateHash checkpoint.
        /// </summary>
        public bool VerifyHashes { get; set; } = true;
    }

    /// <summary>
    /// One replay position a UI can show or animate. Step 0 is the opening board.
    /// Later steps describe the accepted move that produced the current state.
    /// </summary>
    public sealed class ReplayStepResult {
        public int StepNumber { get; }
        public string? Direction { get; }
        public GameEngine.MoveResult? Move { get; }
        public GameEngine.State State { get; }
        public string StateHash { get; }
        public bool Moved { get; }
        public bool Ate { get; }
        public bool Grew { get; }
        public bool Shrank { get; }
        public bool Won { get; }
        public bool Lost { get; }
        public bool IsGameOver { get; }

        public ReplayStepResult(int stepNumber, GameEngine.MoveResult? move, GameEngine.State state, string stateHash) {
            StepNumber = stepNumber;
            Move = move;
            Direction = move == null ? null : GameEngine.DirectionCode(move.Direction);
            State = state;
            StateHash = stateHash;
            Moved = move != null && move.Moved;
            Ate = move != null && move.Ate;
            Grew = move != null && move.Grew;
            Shrank = move != null && move.Shrank;
            Won = move != null && move.Won;
            Lost = move != null && move.Lost;
            IsGameOver = state.IsOver;
        }

        public string Describe() {
            if (StepNumber == 0 || Move == null) {
                return "start";
            }
            return Move.Describe();
        }
    }

    /// <summary>
    /// Replays a GameRecording into its own fresh GameEngine, one step at a time.
    /// A UI can StepForward, StepBack, or StepTo any step (including backwards).
    /// Going backwards rebuilds from the recorded seed on a new engine instance.
    /// </summary>
    public sealed class GameReplayer {
        private readonly ReplayOptions options;
        private readonly List<ReplayStepResult> history = new List<ReplayStepResult>();

        public GameRecording Recording { get; }
        public GameEngine Engine { get; private set; } = null!;
        public int CurrentStep { get; private set; }
        public int TotalSteps => Recording.Moves.Count;
        public bool IsComplete => CurrentStep >= TotalSteps;
        public string RecordedEngineVersion => Recording.EngineVersion;
        public bool EngineVersionMismatch => !string.Equals(Recording.EngineVersion, GameEngine.Version, StringComparison.Ordinal);
        public ReplayStepResult CurrentStepInfo => history[CurrentStep];
        public GameEngine.State State => Engine.GetState();

        public GameReplayer(GameRecording recording, ReplayOptions? options = null) {
            Recording = recording ?? throw new ArgumentNullException(nameof(recording));
            this.options = options ?? new ReplayOptions();

            if (recording.FormatVersion != GameRecording.CurrentFormatVersion) {
                throw new ReplayFormatException(
                    $"Unsupported recording formatVersion {recording.FormatVersion} (expected {GameRecording.CurrentFormatVersion}).");
            }

            if (recording.BoardColumns != GameEngine.BoardSize || recording.BoardRows != GameEngine.BoardSize) {
                throw new ReplayFormatException(
                    $"Recording board is {recording.BoardColumns}x{recording.BoardRows}, expected {GameEngine.BoardSize}x{GameEngine.BoardSize}.");
            }

            if (EngineVersionMismatch && !this.options.AllowEngineVersionMismatch) {
                throw new ReplayVersionMismatchException(recording.EngineVersion, GameEngine.Version);
            }

            RequireHashes(recording);
            Reset();
        }

        public static GameReplayer FromJson(string json, ReplayOptions? options = null) {
            return new GameReplayer(GameRecording.FromJson(json), options);
        }

        public void Reset() {
            Engine = new GameEngine(Recording.Seed);
            CurrentStep = 0;
            history.Clear();

            string actual = Engine.ComputeStateHash();
            if (options.VerifyHashes && !string.IsNullOrEmpty(Recording.InitialStateHash)
                && !string.Equals(actual, Recording.InitialStateHash, StringComparison.Ordinal)) {
                throw new ReplayHashMismatchException(0, Recording.InitialStateHash, actual);
            }

            history.Add(new ReplayStepResult(0, null, Engine.GetState(), actual));
            VerifyFinalHashIfComplete();
        }

        public ReplayStepResult StepForward() {
            if (IsComplete) {
                throw new InvalidOperationException("Replay has already reached the end of the recording.");
            }

            var recorded = Recording.Moves[CurrentStep];
            int stepNumber = CurrentStep + 1;
            if (!GameEngine.TryParseDirection(recorded.Direction, out var direction)) {
                throw new ReplayIllegalMoveException(stepNumber, recorded.Direction, "Unknown direction.");
            }

            var result = Engine.Move(direction);
            if (!result.Accepted) {
                throw new ReplayIllegalMoveException(stepNumber, recorded.Direction, result.RejectReason ?? "Move rejected.");
            }

            string actualHash = Engine.ComputeStateHash();
            try {
                if (options.VerifyHashes
                    && !string.Equals(actualHash, recorded.StateHash, StringComparison.Ordinal)) {
                    throw new ReplayHashMismatchException(stepNumber, recorded.StateHash, actualHash);
                }
                if (stepNumber == TotalSteps) {
                    VerifyFinalHash(actualHash);
                }
            } catch (ReplayException) {
                RestoreToCurrentStep();
                throw;
            }

            CurrentStep++;
            var step = new ReplayStepResult(stepNumber, result, Engine.GetState(), actualHash);
            if (history.Count > CurrentStep) {
                history[CurrentStep] = step;
            } else {
                history.Add(step);
            }
            return step;
        }

        public ReplayStepResult StepBack() {
            if (CurrentStep <= 0) {
                throw new InvalidOperationException("Replay is already at the opening board.");
            }
            return StepTo(CurrentStep - 1);
        }

        public ReplayStepResult StepTo(int targetStep) {
            if (targetStep < 0 || targetStep > TotalSteps) {
                throw new ArgumentOutOfRangeException(nameof(targetStep), $"targetStep must be in 0..{TotalSteps}.");
            }
            if (targetStep < CurrentStep) {
                Reset();
            }
            while (CurrentStep < targetStep) {
                StepForward();
            }
            return CurrentStepInfo;
        }

        public IReadOnlyList<ReplayStepResult> StepAll() {
            var results = new List<ReplayStepResult>(TotalSteps - CurrentStep);
            while (!IsComplete) {
                results.Add(StepForward());
            }
            VerifyFinalHashIfComplete();
            return results;
        }

        private static void RequireHashes(GameRecording recording) {
            if (string.IsNullOrEmpty(recording.InitialStateHash)) {
                throw new ReplayFormatException("Recording initialStateHash is missing.");
            }
            if (string.IsNullOrEmpty(recording.FinalStateHash)) {
                throw new ReplayFormatException("Recording finalStateHash is missing.");
            }
            for (int i = 0; i < recording.Moves.Count; i++) {
                if (string.IsNullOrEmpty(recording.Moves[i].StateHash)) {
                    throw new ReplayFormatException($"Recording moves[{i}].stateHash is missing.");
                }
            }
        }

        private void RestoreToCurrentStep() {
            int step = CurrentStep;
            Reset();
            while (CurrentStep < step) {
                StepForward();
            }
        }

        private void VerifyFinalHashIfComplete() {
            if (!IsComplete) {
                return;
            }
            VerifyFinalHash(Engine.ComputeStateHash());
        }

        private void VerifyFinalHash(string actualHash) {
            if (!options.VerifyHashes) {
                return;
            }
            if (!string.Equals(actualHash, Recording.FinalStateHash, StringComparison.Ordinal)) {
                throw new ReplayHashMismatchException(TotalSteps, Recording.FinalStateHash, actualHash, isFinal: true);
            }
        }
    }
}
