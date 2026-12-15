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
        [TestCase("GoblinShamanData", "goblin_shaman", "projectile")]
        [TestCase("BombSlimeData", "bomb_slime", "explosion")]
        [TestCase("SnowlingData", "snowling", "melee")]
        [TestCase("FrostSlimeData", "frost_slime", "melee")]
        [TestCase("YetiData", "yeti", "melee")]
        [TestCase("SnowmanArcherData", "snowman_archer", "projectile")]
        [TestCase("IceMageData", "ice_mage", "projectile")]
        [TestCase("IceGolemData", "ice_golem", "melee")]
        [TestCase("StoneGolem_Slam", "golem_slam", "telegraph")]
        [TestCase("FrostLich_Blizzard", "blizzard", "ground")]
        [TestCase("status_burning", "burning", "element")]
        [TestCase("status_poisoned", "poisoned", "element")]
        [TestCase("status_current", "current", "element")]
        [TestCase("reaction_explosion", "explosion", "element")]
        [TestCase("reaction_wildfire", "wildfire", "element")]
        [TestCase("status_burning_self", "own_fire", "self_element")]
        [TestCase("status_poisoned_self", "own_poison", "self_element")]
        [TestCase("status_current_self", "own_current", "self_element")]
        [TestCase("reaction_explosion_self", "own_explosion", "self_element")]
        [TestCase("reaction_wildfire_self", "own_wildfire", "self_element")]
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
        public void HeroStatusDeathCauses_AreAllInTheCatalog()
        {
            // 22.4c / 22.4e: every id HeroElementStatus can die from has a name and a tip.
            var catalog = Resources.Load<DeathTipCatalog>(DeathTipCatalog.ResourcePath);
            string[] ids =
            {
                ProjectB.Elements.StatusDamageIds.Burning, ProjectB.Elements.StatusDamageIds.Poisoned,
                ProjectB.Elements.HeroElementStatus.CurrentSourceId,
                ProjectB.Elements.ReactionIds.DamageSourceId(ProjectB.Elements.ReactionId.Explosion),
                ProjectB.Elements.ReactionIds.DamageSourceId(ProjectB.Elements.ReactionId.Wildfire),
                ProjectB.Elements.HeroElementStatus.BurningSelfSourceId, ProjectB.Elements.HeroElementStatus.PoisonedSelfSourceId,
                ProjectB.Elements.HeroElementStatus.CurrentSelfSourceId, ProjectB.Elements.HeroElementStatus.ExplosionSelfSourceId,
                ProjectB.Arena.IceGeyserSystem.SourceId, ProjectB.Enemies.HailEvent.SourceId,
                ProjectB.Elements.HeroElementStatus.WildfireSelfSourceId
            };
            foreach (string id in ids)
            {
                var (nameKey, tipKey) = catalog.Resolve(id);
                Assert.AreNotEqual("ui.gameover.source.unknown", nameKey, id);
                Assert.IsNotNull(tipKey, id);
            }
        }

        [Test]
        public void LivingBossTakesPriorityOverTheTimeLines()
        {
            Assert.AreEqual(Loc.Format("ui.gameover.boss_remaining", "Golem", 22),
                GameOverUI.GetNearMissText("Golem", 0.22f, 905f, 900f, 950f));
        }

        [TestCase(770f, 900f, "2:10")]
        [TestCase(720f, 900f, "3:00")]
        [TestCase(719f, 900f, null)]
        [TestCase(899.5f, 900f, "0:01")]
        [TestCase(910f, 900f, null)]
        public void BossLine_AppearsWithinThreeMinutesOfTheBoss(float run, float boss, string left)
        {
            string expected = left != null ? Loc.Format("ui.gameover.to_boss", left) : null;
            Assert.AreEqual(expected, GameOverUI.GetNearMissText(null, 0f, run, boss, 0f));
        }

        [TestCase(417f, 462f, "0:45")]
        [TestCase(403f, 462f, "0:59")]
        [TestCase(402f, 462f, null)]
        [TestCase(462f, 462f, null)]
        [TestCase(500f, 462f, null)]
        [TestCase(30f, 0f, null)]
        public void RecordLine_AppearsWhenLessThanAMinuteShort(float run, float record, string left)
        {
            string expected = left != null ? Loc.Format("ui.gameover.to_record", left) : null;
            Assert.AreEqual(expected, GameOverUI.GetNearMissText("Defeated boss", 0f, run, -1f, record));
        }

        [Test]
        public void BossLine_GoesBeforeTheRecordLine()
        {
            Assert.AreEqual(Loc.Format("ui.gameover.to_boss", "1:40"),
                GameOverUI.GetNearMissText(null, 0f, 800f, 900f, 830f));
            Assert.AreEqual(Loc.Format("ui.gameover.to_record", "0:30"),
                GameOverUI.GetNearMissText(null, 0f, 300f, 900f, 330f), "far from the boss, near the record");
        }

        [Test]
        public void NewBest_ComparesWholeSecondsOfRunTime()
        {
            Assert.IsTrue(GameOverUI.IsNewTimeRecord(463.2f, 462.9f));
            Assert.IsFalse(GameOverUI.IsNewTimeRecord(462.95f, 462.1f), "the same second is no record");
            Assert.IsFalse(GameOverUI.IsNewTimeRecord(300f, 462f));
            Assert.IsTrue(GameOverUI.IsNewTimeRecord(12f, 0f), "the first run sets the first record");
            Assert.IsFalse(GameOverUI.IsNewTimeRecord(500f, -1f), "no save, no record");
        }
    }
}
