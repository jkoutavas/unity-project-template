using NUnit.Framework;

namespace com.heynow.project.Tests.EditMode {
    public class PlaybackClockEditModeTests {
        [Test]
        public void Tick_FiresOncePerStepWhenPlaying() {
            var clock = new PlaybackClock();
            Assert.IsFalse(clock.IsPlaying);
            Assert.IsFalse(clock.Tick(1f));

            clock.Play();
            Assert.IsTrue(clock.IsPlaying);
            Assert.IsFalse(clock.Tick(PlaybackClock.SecondsPerStepAt1x * 0.5f));
            Assert.IsTrue(clock.Tick(PlaybackClock.SecondsPerStepAt1x * 0.6f));
        }

        [Test]
        public void NextSpeed_CyclesThroughSpeeds() {
            var clock = new PlaybackClock();
            Assert.AreEqual(1f, clock.Speed);

            clock.NextSpeed();
            Assert.AreEqual(2f, clock.Speed);

            clock.NextSpeed();
            Assert.AreEqual(0.5f, clock.Speed);

            clock.NextSpeed();
            Assert.AreEqual(1f, clock.Speed);
        }
    }
}
