using UnityEngine;

namespace com.heynow.project {
    /// <summary>
    /// Play/pause and speed for a step-by-step playback. Knows nothing about
    /// the game being shown: each frame, Tick() says whether the next step is due.
    /// Speeds are 0.5x, 1x and 2x.
    /// </summary>
    public class PlaybackClock {
        public const float SecondsPerStepAt1x = 0.6f;
        static readonly float[] Speeds = { 0.5f, 1f, 2f };

        int speedIndex = 1;
        float elapsed;

        public bool IsPlaying { get; private set; }
        public float Speed => Speeds[speedIndex];

        /// <summary>Seconds one step takes on screen at the current speed.</summary>
        public float StepSeconds => SecondsPerStepAt1x / Speed;

        public void Play() {
            IsPlaying = true;
            elapsed = 0f;
        }

        public void Pause() {
            IsPlaying = false;
        }

        /// <summary>Picks the next speed: 1x, 2x, 0.5x, 1x, ...</summary>
        public void NextSpeed() {
            speedIndex = (speedIndex + 1) % Speeds.Length;
        }

        /// <summary>Restarts the wait before the next step, e.g. after a manual step.</summary>
        public void RestartStepTimer() {
            elapsed = 0f;
        }

        /// <summary>True once per step while playing. Never skips ahead: at most one step per frame.</summary>
        public bool Tick(float deltaTime) {
            if (!IsPlaying) {
                return false;
            }
            elapsed += deltaTime;
            if (elapsed < StepSeconds) {
                return false;
            }
            elapsed = Mathf.Min(elapsed - StepSeconds, StepSeconds);
            return true;
        }
    }
}

