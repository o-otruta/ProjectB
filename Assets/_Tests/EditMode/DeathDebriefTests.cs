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
        public void NothingBetweenTheTipAndThePanels()
        {
            // No "almost" line and no upgrade goal under the tip (author 16.12.2026): their texts are gone.
            foreach (string key in new[] { "ui.gameover.to_record", "ui.gameover.to_boss", "ui.gameover.boss_remaining", "ui.gameover.goal_coins" })
            {
                Assert.AreEqual("missing", Loc.Get(key, "missing"), key);
            }
            Assert.IsNull(typeof(GameOverUI).GetMethod("GetNearMissText"), "no near-miss line");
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
