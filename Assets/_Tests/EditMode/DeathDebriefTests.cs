using NUnit.Framework;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.UI;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    public class DeathDebriefTests
    {
        [TestCase("SkeletonData", "skeleton", "melee")]
        [TestCase("BatData", "bat", "melee")]
        [TestCase("GoblinRaiderData", "goblin_raider", "melee")]
        [TestCase("OilSlimeData", "oil_slime", "melee")]
        [TestCase("GoblinData", "goblin", "projectile")]
        [TestCase("BombSlimeData", "bomb_slime", "explosion")]
        [TestCase("StoneGolem_Slam", "golem_slam", "telegraph")]
        [TestCase("FrostLich_Blizzard", "blizzard", "ground")]
        [TestCase("unmapped", "unknown", null)]
        public void CatalogResolvesSourceAndTip(string id, string name, string category)
        {
            var catalog = Resources.Load<DeathTipCatalog>(DeathTipCatalog.ResourcePath);
            Assert.IsNotNull(catalog);
            var (nameKey, tipKey) = catalog.Resolve(id);
            Assert.AreEqual("ui.gameover.source." + name, nameKey);
            Assert.AreEqual(category == null ? null : "ui.gameover.tip." + category, tipKey);
        }

        [Test]
        public void LivingBossTakesPriorityOverWaveRecord()
        {
            Assert.AreEqual(Loc.Format("ui.gameover.boss_remaining", "Golem", 22),
                GameOverUI.GetNearMissText("Golem", 0.22f, 23, 25));
        }

        [TestCase(23, 24, 1)]
        [TestCase(23, 26, 3)]
        [TestCase(23, 27, 0)]
        [TestCase(23, 23, 0)]
        [TestCase(23, 22, 0)]
        public void WaveRecordAppearsOnlyWithinThreeWaves(int wave, int record, int gap)
        {
            string expected = gap > 0 ? Loc.FormatInt("ui.gameover.waves_to_record", gap) : null;
            Assert.AreEqual(expected, GameOverUI.GetNearMissText("Defeated boss", 0f, wave, record));
        }
    }
}
