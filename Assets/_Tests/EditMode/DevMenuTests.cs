using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Abilities;
using ProjectB.Core.Events;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;
using ProjectB.UI.DevMenu;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// DEV menu: ability grants respect slots and levels, the Abilities tab lists every card, and the panel with every
    /// tab fits the screen in landscape and portrait (it used to run off the bottom).
    /// </summary>
    public class DevMenuTests
    {
        private readonly List<Object> spawned = new List<Object>();
        private bool hadSave;
        private string saveJson;

        [SetUp]
        public void SetUp()
        {
            hadSave = PlayerPrefs.HasKey(SaveManager.SAVE_KEY);
            saveJson = hadSave ? PlayerPrefs.GetString(SaveManager.SAVE_KEY) : null;
            PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = spawned.Count - 1; i >= 0; i--)
            {
                if (spawned[i] != null) Object.DestroyImmediate(spawned[i]);
            }
            spawned.Clear();
            if (hadSave) PlayerPrefs.SetString(SaveManager.SAVE_KEY, saveJson);
            else PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            PlayerPrefs.Save();
        }

        private T Track<T>(T obj) where T : Object
        {
            spawned.Add(obj);
            return obj;
        }

        private sealed class Rig
        {
            public SaveManager Save;
            public AbilitySlotService Slots;
            public HeroAbilities Abilities;
            public UpgradeManager Upgrades;
            public UpgradeApplier Applier;
        }

        private Rig CreateRig(List<CardData> pool, CardCatalog catalog = null)
        {
            var rig = new Rig { Save = new SaveManager() };
            rig.Slots = new AbilitySlotService(rig.Save);
            var stats = new HeroRuntimeStats();
            var bus = new GameEventBus();
            rig.Abilities = Track(new GameObject("DevMenuHero")).AddComponent<HeroAbilities>();
            rig.Abilities.Construct(stats, bus, null, null, rig.Slots);
            rig.Applier = new UpgradeApplier(null, stats, rig.Abilities, bus);
            rig.Upgrades = Track(new GameObject("DevMenuUpgrades")).AddComponent<UpgradeManager>();
            rig.Upgrades.cardPool = pool;
            rig.Upgrades.Construct(null, null, null, rig.Abilities, rig.Applier, rig.Save, cardCatalog: catalog);
            rig.Upgrades.InitializeRunPool();
            return rig;
        }

        private static void Dispose(Rig rig)
        {
            rig.Slots.Dispose();
            rig.Save.Dispose();
        }

        /// <summary>A menu over a world-space canvas of a fixed size, so the panel is laid out as on that screen.</summary>
        private DebugCheatMenu CreateMenu(Rig rig, Vector2 canvasSize)
        {
            var canvasGo = Track(new GameObject("DevMenuCanvas", typeof(RectTransform), typeof(Canvas)));
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            ((RectTransform)canvasGo.transform).sizeDelta = canvasSize;

            var menuGo = Track(new GameObject("DebugCheatMenu", typeof(RectTransform)));
            menuGo.transform.SetParent(canvasGo.transform, false);
            var rt = (RectTransform)menuGo.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var menu = menuGo.AddComponent<DebugCheatMenu>();
            menu.Construct(null, null, null, null, null, null, null, rig.Save, rig.Abilities, rig.Upgrades, rig.Applier);
            typeof(DebugCheatMenu).GetMethod("BuildOverlayUI",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(menu, null);
            return menu;
        }

        private static AbilityCardData Card(string file) =>
            AssetDatabase.LoadAssetAtPath<AbilityCardData>("Assets/_ScriptableObjects/Cards/" + file + ".asset");

        [Test]
        public void Granter_GrantsLockedAbilities_RespectsSlots_AndLevelsUp()
        {
            AbilityCardData dragon = Card("MiniDragonCard");
            AbilityCardData chain = Card("ChainLightningCard");
            AbilityCardData guardian = Card("GuardianShieldCard");
            AbilityCardData poison = Card("PoisonFlaskCard");
            AbilityCardData titan = Card("TitanHeartCard");
            Rig rig = CreateRig(new List<CardData> { dragon, chain, guardian, poison, titan });
            try
            {
                var menu = Track(new GameObject("Menu")).AddComponent<DebugCheatMenu>();
                menu.Construct(null, null, null, null, null, null, null, rig.Save, rig.Abilities, rig.Upgrades, rig.Applier);

                // A locked-by-default ability is granted and levels up with each grant.
                for (int level = 1; level <= 3; level++)
                {
                    Assert.IsTrue(menu.GrantOrUpgradeAbility(dragon));
                    Assert.AreEqual(level, rig.Abilities.GetAbilityLevel("MiniDragon"));
                }

                // Two base active slots: the third active is refused with a reason.
                Assert.IsTrue(menu.GrantOrUpgradeAbility(chain));
                Assert.IsFalse(menu.GrantOrUpgradeAbility(guardian));
                Assert.IsFalse(menu.GrantOrUpgradeAbility(poison));
                Assert.IsFalse(rig.Abilities.HasAbility("PoisonAlchemist"));
                StringAssert.Contains("slots full", menu.Granter.Notice);

                Assert.IsTrue(menu.GrantOrUpgradeAbility(titan));
                Assert.IsTrue(menu.GrantOrUpgradeAbility(titan));
                Assert.AreEqual(2, rig.Abilities.GetAbilityLevel("TitanHeart"));
                Assert.IsNull(menu.Granter.Notice);
            }
            finally
            {
                Dispose(rig);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AbilitiesTab_ListsEveryActiveAndPassive(bool fromCatalogOnly)
        {
            CardCatalog catalog = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(catalog);
            // In production UpgradeManager.cardPool is null and the cards come from the injected catalog.
            Rig rig = fromCatalogOnly ? CreateRig(null, catalog) : CreateRig(new List<CardData>(catalog.cards));
            try
            {
                DebugCheatMenu menu = CreateMenu(rig, new Vector2(1920f, 1080f));
                menu.View.Open();
                menu.View.ShowTab(menu.View.IndexOf("Abilities"));
                var tab = menu.GetTab<DevAbilitiesTab>();

                Assert.AreEqual(19, tab.ListedCount, "all 19 actives");
                Assert.IsTrue(HasButtonLabel(menu, "Actives (19)"));
                Assert.IsTrue(HasButtonLabel(menu, "Passives (9)"));

                tab.Show(true);
                Assert.AreEqual(9, tab.ListedCount, "all 9 passives, no leftovers");
                Assert.AreEqual(28, menu.Granter.Cards.Count, "19 actives + 9 passives");
            }
            finally
            {
                Dispose(rig);
            }
        }

        [TestCase(1920f, 1080f, true)]
        [TestCase(1600f, 1080f, true)]
        [TestCase(1080f, 1920f, false)]
        [TestCase(1080f, 2340f, false)]
        public void EveryTab_FitsTheScreen(float width, float height, bool landscape)
        {
            CardCatalog catalog = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
            Rig rig = CreateRig(null, catalog);
            try
            {
                DebugCheatMenu menu = CreateMenu(rig, new Vector2(width, height));
                DevMenuView view = menu.View;
                view.Open();
                Assert.AreEqual(landscape, view.IsLandscape);

                var area = (RectTransform)menu.transform;
                var panel = (RectTransform)view.Panel.transform;
                AssertInside(panel, area, "panel");

                for (int tab = 0; tab < 7; tab++)
                {
                    view.ShowTab(tab);
                    Canvas.ForceUpdateCanvases();
                    LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
                    foreach (Button button in view.Panel.GetComponentsInChildren<Button>())
                    {
                        if (button.name == "CloseBtn") continue;
                        var rt = (RectTransform)button.transform;
                        Assert.GreaterOrEqual(rt.rect.width, 150f, $"{button.name} in tab {tab} is too narrow");
                        Assert.GreaterOrEqual(rt.rect.height, 56f, $"{button.name} in tab {tab} is too short");
                    }
                    // Tab content scrolls inside the body; the body itself never leaves the panel.
                    var body = (RectTransform)view.Panel.transform.Find("Body");
                    AssertInside(body, panel, "body");
                }
            }
            finally
            {
                Dispose(rig);
            }
        }

        [Test]
        public void View_RebuildsForTheNewOrientation_AndKeepsTheTab()
        {
            Rig rig = CreateRig(null, Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH));
            try
            {
                DebugCheatMenu menu = CreateMenu(rig, new Vector2(1920f, 1080f));
                DevMenuView view = menu.View;
                view.Open();
                view.ShowTab(view.IndexOf("Spawn"));
                Assert.IsTrue(view.IsLandscape);

                ((RectTransform)menu.transform.parent).sizeDelta = new Vector2(1080f, 1920f);
                view.Tick(10f);

                Assert.IsTrue(view.IsOpen);
                Assert.IsFalse(view.IsLandscape);
                Assert.AreEqual(view.IndexOf("Spawn"), view.ActiveTab);
                AssertInside((RectTransform)view.Panel.transform, (RectTransform)menu.transform, "panel after rotation");
            }
            finally
            {
                Dispose(rig);
            }
        }

        [Test]
        public void ToggleButton_KeepsItsName_ForVisualBenchmark()
        {
            Rig rig = CreateRig(null, Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH));
            try
            {
                DebugCheatMenu menu = CreateMenu(rig, new Vector2(1920f, 1080f));
                Transform toggle = menu.transform.Find(DevMenuView.ToggleButtonName);
                Assert.IsNotNull(toggle, "VisualBenchmarkRunner hides the DEV button by this name");
                toggle.GetComponent<Button>().onClick.Invoke();
                Assert.IsTrue(menu.View.IsOpen);
                toggle.GetComponent<Button>().onClick.Invoke();
                Assert.IsFalse(menu.View.IsOpen);
            }
            finally
            {
                Dispose(rig);
            }
        }

        private static bool HasButtonLabel(DebugCheatMenu menu, string text)
        {
            foreach (TextMeshProUGUI label in menu.View.Panel.GetComponentsInChildren<TextMeshProUGUI>())
            {
                if (label.text == text) return true;
            }
            return false;
        }

        private static void AssertInside(RectTransform inner, RectTransform outer, string what)
        {
            Rect a = WorldRect(inner);
            Rect b = WorldRect(outer);
            const float eps = 0.5f;
            Assert.That(a.xMin >= b.xMin - eps && a.xMax <= b.xMax + eps && a.yMin >= b.yMin - eps && a.yMax <= b.yMax + eps,
                $"{what} {a} must lie inside {b}");
        }

        private static Rect WorldRect(RectTransform rt)
        {
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }
    }
}
