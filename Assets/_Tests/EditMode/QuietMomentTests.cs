using NUnit.Framework;
using ProjectB.Core;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Quiet moments (21.17): when one long frame goes unnoticed, so the Web shader warmup's later part may run. Any
    /// registered source makes the game quiet; the run is quiet on the LevelUp cards, on pause and on the Game Over panel,
    /// never while game time flows (the quality ladder calibrates on those frames) nor during the hero's death beat.
    /// </summary>
    public class QuietMomentTests
    {
        private sealed class Source : IQuietMomentSource
        {
            public bool Quiet;
            public bool IsQuiet => Quiet;
        }

        [Test]
        public void Service_IsQuiet_WhenAnySourceIs_AndCountsHowLong()
        {
            var service = new QuietMomentService();
            Assert.IsFalse(service.IsQuiet, "no source, no quiet moment");
            Assert.AreEqual(0f, service.QuietSeconds);

            var run = new Source();
            var menu = new Source();
            service.Add(run);
            service.Add(menu);
            service.Add(run);
            service.Add(null);
            Assert.AreEqual(2, service.SourceCount, "a source counts once; null is ignored");

            service.Tick();
            Assert.IsFalse(service.IsQuiet);

            menu.Quiet = true;
            Assert.IsTrue(service.IsQuiet);
            Assert.AreEqual(0f, service.QuietSeconds, "a moment starts counting at the next tick");
            service.Tick();
            Assert.GreaterOrEqual(service.QuietSeconds, 0f);

            menu.Quiet = false;
            Assert.AreEqual(0f, service.QuietSeconds, "the moment ends as soon as no source is quiet");

            service.Remove(menu);
            run.Quiet = true;
            Assert.IsTrue(service.IsQuiet);
            service.Remove(run);
            Assert.IsFalse(service.IsQuiet);
        }

        [Test]
        public void Run_IsQuietOnlyWhereGameTimeStops()
        {
            Assert.IsFalse(GameplayQuietMoments.IsQuietState(GameState.Playing, gameOverPresented: false));
            Assert.IsTrue(GameplayQuietMoments.IsQuietState(GameState.LevelUp, gameOverPresented: false));
            Assert.IsTrue(GameplayQuietMoments.IsQuietState(GameState.Paused, gameOverPresented: false));
            Assert.IsFalse(GameplayQuietMoments.IsQuietState(GameState.GameOver, gameOverPresented: false),
                "the hero's death beat is still playing");
            Assert.IsTrue(GameplayQuietMoments.IsQuietState(GameState.GameOver, gameOverPresented: true));
        }

        [Test]
        public void Run_RegistersWhileItLives_AndIsNotQuietWithoutAGameManager()
        {
            var service = new QuietMomentService();
            var run = new GameplayQuietMoments(service, null);
            run.Start();
            Assert.AreEqual(1, service.SourceCount);
            Assert.IsFalse(run.IsQuiet);
            run.Dispose();
            Assert.AreEqual(0, service.SourceCount);
        }

        [Test]
        public void Menu_IsQuietWithoutALiveBackground()
        {
            var service = new QuietMomentService();
            var menu = new ProjectB.UI.MenuQuietMoments(service);
            menu.Start();
            Assert.IsTrue(service.IsQuiet, "a menu without the live fight has nothing to time");
            menu.Dispose();
            Assert.IsFalse(service.IsQuiet);
        }
    }
}
