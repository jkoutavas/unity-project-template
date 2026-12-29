using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace com.heynow.project.Tests.PlayMode {
    /// <summary>
    /// Batchmode-safe PlayMode smoke tests for CapsuleScene.
    /// Demonstrates:
    ///   - Capturing Console errors/warnings so any unexpected log fails the test.
    ///   - Using a static test seam (CapsuleGameMB.ForceSeedForTesting) for determinism.
    ///   - Always resetting static state in [TearDown] so tests never leak into each other.
    /// </summary>
    public class CapsuleScenePlayModeTests {
        readonly List<string> unexpectedLogs = new List<string>();

        [SetUp]
        public void SetUp() {
            unexpectedLogs.Clear();
            CapsuleGameMB.ResetTestState();
            Application.logMessageReceived += OnLog;
        }

        [TearDown]
        public void TearDown() {
            Application.logMessageReceived -= OnLog;
            CapsuleGameMB.ResetTestState();
        }

        void OnLog(string condition, string stackTrace, LogType type) {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert || type == LogType.Warning) {
                unexpectedLogs.Add($"[{type}] {condition}");
            }
        }

        [UnityTest]
        public IEnumerator CapsuleScene_LoadsMovesAndReplaysWithoutWarningsOrErrors() {
            // Use the documented static test seam for a deterministic starting board.
            CapsuleGameMB.ForceSeedForTesting = 12345;

            var loadOp = SceneManager.LoadSceneAsync("CapsuleScene", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "CapsuleScene must be enabled in EditorBuildSettings.");
            while (!loadOp.isDone) {
                yield return null;
            }
            yield return null;

            var game = Object.FindFirstObjectByType<CapsuleGameMB>();
            Assert.IsNotNull(game, "CapsuleGameMB should exist in CapsuleScene.");
            Assert.IsNotNull(game.LiveEngine, "LiveEngine should be initialized in Start().");
            Assert.AreEqual(12345, game.LiveEngine.Seed);

            // Verify TMP labels default to Truncate (never Ellipsis).
            var labels = Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.Greater(labels.Length, 0, "Expected TextMeshProUGUI labels in the sample UI.");
            foreach (var label in labels) {
                Assert.AreNotEqual(TextOverflowModes.Ellipsis, label.overflowMode,
                    $"Label '{label.name}' must not use Ellipsis overflow.");
            }

            // Exercise live moves.
            game.MoveNorth();
            game.MoveEast();
            yield return null;
            Assert.AreEqual(2, game.LiveEngine.GetState().moveCount);

            // Enter replay, step forward, toggle playback, and exit cleanly.
            game.StartReplay();
            Assert.IsTrue(game.IsReplaying);
            Assert.IsNotNull(game.Replayer);
            Assert.AreEqual(0, game.Replayer.CurrentStep);

            game.StepForward();
            yield return null;
            Assert.AreEqual(1, game.Replayer.CurrentStep);

            game.TogglePlay();
            Assert.IsTrue(game.Clock.IsPlaying);

            game.ExitReplay();
            yield return null;
            Assert.IsFalse(game.IsReplaying);
            Assert.AreEqual(2, game.LiveEngine.GetState().moveCount,
                "Live engine state must remain untouched by replay.");

            Assert.IsEmpty(unexpectedLogs,
                "Expected zero errors or warnings during scene load and playback:\n" + string.Join("\n", unexpectedLogs));
        }
    }
}
