using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Data;
using ProjectB.Meta;
using ProjectB.UI;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Plan 22.7c: the lucky wheel. A spin costs a ticket, the sector is picked by its chance and its prize is credited
    /// and saved before the wheel turns; the wheel then stops inside the won sector, away from its edges. Coins follow
    /// the best run with a floor.
    /// </summary>
    public class LuckyWheelTests
    {
        private readonly List<IDisposable> disposables = new List<IDisposable>();
        private readonly List<Object> created = new List<Object>();
        private InMemorySaveStorage storage;
        private SaveManager save;
        private RetentionConfig config;

        [SetUp]
        public void SetUp()
        {
            storage = new InMemorySaveStorage();
            save = new SaveManager(storage);
            disposables.Add(save);
            config = RetentionConfig.CreateRuntimeDefault();
            created.Add(config);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i]?.Dispose();
            disposables.Clear();
            foreach (Object o in created)
            {
                if (o != null) Object.DestroyImmediate(o);
            }
            created.Clear();
        }

        private LuckyWheelService Service(int seed = 7) => new LuckyWheelService(save, config, new System.Random(seed));

        [Test]
        public void DefaultSectors_ChancesAddUpToOne_AndEachSectorGivesOneKindOfPrize()
        {
            LuckyWheelService wheel = Service();
            Assert.AreEqual(8, wheel.SectorCount);
            float percent = 0f;
            float share = 0f;
            for (int i = 0; i < wheel.SectorCount; i++)
            {
                WheelSector sector = wheel.GetSector(i);
                percent += sector.chancePercent;
                share += wheel.ChanceOf(i);
                int kinds = (sector.HasCoins ? 1 : 0) + (sector.shards > 0 ? 1 : 0) + (sector.tickets > 0 ? 1 : 0);
                Assert.AreEqual(1, kinds, $"Sector {i} gives one kind of prize");
                Assert.AreNotEqual(LuckyWheelPopupUI.SectorColor(sector),
                    LuckyWheelPopupUI.SectorColor(wheel.GetSector((i + 1) % wheel.SectorCount)),
                    $"Sectors {i} and {(i + 1) % wheel.SectorCount} are told apart by colour");
            }
            Assert.AreEqual(100f, percent, 0.001f, "The brief's chances add up to 100 %");
            Assert.AreEqual(1f, share, 0.0001f);
        }

        [Test]
        public void PickSector_TakesTheSectorsInOrder_AndSkipsEmptyOnes()
        {
            LuckyWheelService wheel = Service();
            Assert.AreEqual(0, wheel.PickSector(0.0));
            Assert.AreEqual(0, wheel.PickSector(0.2499));
            Assert.AreEqual(1, wheel.PickSector(0.25));
            Assert.AreEqual(7, wheel.PickSector(0.999));
            Assert.AreEqual(7, wheel.PickSector(1.0), "A roll of 1 stays on the line");

            config.wheelSectors[1].chancePercent = 0f;
            Assert.AreEqual(0f, wheel.ChanceOf(1));
            // The line is now 83 long: sector 0 takes [0, 25), sector 2 takes [25, 45).
            Assert.AreEqual(2, wheel.PickSector(0.31), "A sector without a chance is never picked");
        }

        [Test]
        public void ManyRolls_FollowTheChances()
        {
            LuckyWheelService wheel = Service();
            var random = new System.Random(2026);
            var hits = new int[wheel.SectorCount];
            const int rolls = 100000;
            for (int i = 0; i < rolls; i++) hits[wheel.PickSector(random.NextDouble())]++;
            for (int i = 0; i < hits.Length; i++)
            {
                Assert.AreEqual(wheel.ChanceOf(i), hits[i] / (float)rolls, 0.01f, $"Sector {i}");
            }
        }

        [Test]
        public void NoTicket_NoSpin()
        {
            LuckyWheelService wheel = Service();
            Assert.IsFalse(wheel.CanSpin);
            Assert.IsFalse(wheel.TrySpin(out _));
            Assert.AreEqual(0, save.Data.coins);
            Assert.AreEqual(0, save.Data.wheelSpins);
        }

        [Test]
        public void Spin_SpendsATicket_CreditsThePrize_AndSavesAtOnce()
        {
            save.Data.bestRunCoins = 1000;
            save.AddWheelTickets(200, saveImmediately: false);
            LuckyWheelService wheel = Service();
            int spunEvents = 0;
            wheel.Spun += _ => spunEvents++;

            int coins = 0, shards = 0, ticketsBack = 0, spins = 0;
            var seen = new HashSet<int>();
            while (wheel.TrySpin(out WheelSpinResult result))
            {
                spins++;
                seen.Add(result.sector);
                WheelSector sector = wheel.GetSector(result.sector);
                Assert.AreEqual(sector.Coins(1000), result.coins);
                Assert.AreEqual(sector.shards, result.shards);
                Assert.AreEqual(sector.tickets, result.tickets);
                coins += result.coins;
                shards += result.shards;
                ticketsBack += result.tickets;
                Assert.Less(spins, 1000, "Tickets won back must run out");
            }

            Assert.AreEqual(200 + ticketsBack, spins, "One ticket per spin, won tickets spin too");
            Assert.AreEqual(0, save.Data.wheelTickets);
            Assert.AreEqual(spins, save.Data.wheelSpins);
            Assert.AreEqual(spins, spunEvents);
            Assert.AreEqual(coins, save.Data.coins);
            Assert.AreEqual(shards, save.Data.bossShards);
            Assert.AreEqual(8, seen.Count, "Every sector comes up over a few hundred spins");

            // Already in the save: the animation only shows the prize.
            var reloaded = new SaveManager(storage);
            disposables.Add(reloaded);
            Assert.AreEqual(coins, reloaded.Data.coins);
            Assert.AreEqual(shards, reloaded.Data.bossShards);
            Assert.AreEqual(spins, reloaded.Data.wheelSpins);
        }

        [Test]
        public void Coins_FollowTheBestRun_WithAFloor()
        {
            LuckyWheelService wheel = Service();
            Assert.AreEqual(50, wheel.CoinsFor(0), "No best run yet: the floor");
            Assert.AreEqual(400, wheel.CoinsFor(6));
            save.Data.bestRunCoins = 1000;
            Assert.AreEqual(250, wheel.CoinsFor(0), "25 % of the best run");
            Assert.AreEqual(2000, wheel.CoinsFor(6), "200 % of the best run");
            Assert.AreEqual(0, wheel.CoinsFor(1), "A Shard sector gives no coins");
        }

        [Test]
        public void StopOffset_StaysInTheMiddleOfTheSector()
        {
            LuckyWheelService wheel = Service();
            for (int i = 0; i < 1000; i++)
            {
                float offset = wheel.PickStopOffset();
                Assert.LessOrEqual(Mathf.Abs(offset), 0.6f);
            }
        }

        // --- Window ---

        private sealed class WheelWindow
        {
            public LuckyWheelPopupUI popup;
            public RectTransform wheel;
            public TMP_Text[] labels;
            public Image[] slices;
            public Button spin;
            public TMP_Text result;
            public TMP_Text hint;
            public TMP_Text tickets;
        }

        private WheelWindow BuildWindow(LuckyWheelService service)
        {
            var root = new GameObject("LuckyWheelPopup", typeof(RectTransform));
            created.Add(root);
            var panel = new GameObject("PopupPanel", typeof(RectTransform));
            panel.transform.SetParent(root.transform, false);
            panel.SetActive(false);

            var w = new WheelWindow();
            w.wheel = (RectTransform)new GameObject("Wheel", typeof(RectTransform)).transform;
            w.wheel.SetParent(panel.transform, false);
            int count = service.SectorCount;
            w.slices = new Image[count];
            w.labels = new TMP_Text[count];
            for (int i = 0; i < count; i++)
            {
                var slice = new GameObject("Slice" + i, typeof(RectTransform), typeof(Image));
                slice.transform.SetParent(w.wheel, false);
                w.slices[i] = slice.GetComponent<Image>();
                w.slices[i].type = Image.Type.Filled;
                var holder = new GameObject("Sector" + i, typeof(RectTransform));
                holder.transform.SetParent(w.wheel, false);
                var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                label.transform.SetParent(holder.transform, false);
                w.labels[i] = label.GetComponent<TMP_Text>();
            }
            w.tickets = Text(panel.transform, "Tickets");
            w.result = Text(panel.transform, "Result");
            w.hint = Text(panel.transform, "Hint");
            var spinGo = new GameObject("SpinButton", typeof(RectTransform), typeof(Image), typeof(Button));
            spinGo.transform.SetParent(panel.transform, false);
            w.spin = spinGo.GetComponent<Button>();

            w.popup = root.AddComponent<LuckyWheelPopupUI>();
            SetField(w.popup, "popupPanel", panel);
            SetField(w.popup, "wheel", w.wheel);
            SetField(w.popup, "sectorSlices", w.slices);
            SetField(w.popup, "sectorLabels", w.labels);
            SetField(w.popup, "ticketsText", w.tickets);
            SetField(w.popup, "resultText", w.result);
            SetField(w.popup, "hintText", w.hint);
            SetField(w.popup, "spinButton", w.spin);
            w.popup.Construct(service);
            return w;
        }

        private static TMP_Text Text(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            return go.GetComponent<TMP_Text>();
        }

        /// <summary>How far the pointer (top) is from the centre of <paramref name="sector"/>, in that sector's half-widths.</summary>
        private static float OffsetInSector(float wheelAngle, int sector, int count)
        {
            float step = 360f / count;
            return Mathf.DeltaAngle(sector * step, wheelAngle) / (step * 0.5f);
        }

        [Test]
        public void Window_WithoutTickets_ShowsWhereTicketsComeFrom()
        {
            WheelWindow w = BuildWindow(Service());
            w.popup.Show();
            Assert.IsTrue(w.popup.IsOpen);
            Assert.IsFalse(w.spin.interactable, "No ticket: Spin is disabled");
            Assert.IsTrue(w.hint.gameObject.activeSelf, "...and the hint says where tickets come from");
            Assert.IsFalse(w.result.gameObject.activeSelf);
            StringAssert.Contains("50", w.labels[0].text, "Sector 0 shows its coins (the floor without a best run)");
            StringAssert.Contains("25", w.labels[0].text, "...and its chance");
            StringAssert.Contains("shard", w.labels[1].text);
            StringAssert.Contains("ticket", w.labels[3].text);
            Assert.AreEqual(1f / 8f, w.slices[0].fillAmount, 0.0001f, "Slices follow the number of sectors");
            Assert.AreEqual(-45f, Mathf.DeltaAngle(0f, w.labels[1].transform.parent.localEulerAngles.z), 0.01f,
                "Sector 1 sits one sector clockwise from the top");
        }

        [Test]
        public void Window_Spin_CreditsAtOnce_AndStopsInsideTheWonSector()
        {
            save.AddWheelTickets(3, saveImmediately: false);
            LuckyWheelService service = Service(11);
            WheelWindow w = BuildWindow(service);
            w.popup.Show();
            Assert.IsTrue(w.spin.interactable);
            Assert.IsFalse(w.hint.gameObject.activeSelf);
            StringAssert.Contains("3", w.tickets.text);

            WheelSpinResult last = default;
            service.Spun += r => last = r;
            for (int spin = 0; spin < 3; spin++)
            {
                int coinsBefore = save.Data.coins;
                int shardsBefore = save.Data.bossShards;
                w.spin.onClick.Invoke();
                Assert.IsTrue(w.popup.IsSpinning);
                Assert.AreEqual(coinsBefore + last.coins, save.Data.coins, "The prize is in the save before the wheel stops");
                Assert.AreEqual(shardsBefore + last.shards, save.Data.bossShards);
                Assert.IsTrue(w.spin.interactable, "Spin skips a running spin");
                Assert.IsFalse(w.result.gameObject.activeSelf, "The result waits for the wheel");

                w.spin.onClick.Invoke(); // skip
                Assert.IsFalse(w.popup.IsSpinning);
                Assert.IsTrue(w.result.gameObject.activeSelf);
                float offset = OffsetInSector(w.popup.WheelAngle, last.sector, service.SectorCount);
                Assert.LessOrEqual(Mathf.Abs(offset), 0.61f, $"Stopped inside sector {last.sector}, away from its edges");
            }

            if (save.Data.wheelTickets == 0)
            {
                Assert.IsFalse(w.spin.interactable, "Out of tickets");
                Assert.IsTrue(w.hint.gameObject.activeSelf);
            }
        }

        [Test]
        public void Window_ClosedMidSpin_LosesNothing()
        {
            save.AddWheelTickets(1, saveImmediately: false);
            LuckyWheelService service = Service(3);
            WheelSpinResult won = default;
            service.Spun += r => won = r;
            WheelWindow w = BuildWindow(service);
            w.popup.Show();
            w.spin.onClick.Invoke();
            Assert.IsTrue(w.popup.IsSpinning);

            w.popup.Hide();
            Assert.IsFalse(w.popup.IsOpen);
            Assert.IsFalse(w.popup.IsSpinning, "Closing stops the wheel on its result");
            Assert.LessOrEqual(Mathf.Abs(OffsetInSector(w.popup.WheelAngle, won.sector, service.SectorCount)), 0.61f);
            Assert.AreEqual(0, save.Data.wheelTickets);
            Assert.AreEqual(won.coins, save.Data.coins);

            w.popup.Show();
            Assert.IsFalse(w.result.gameObject.activeSelf, "A new visit starts without the old result");
        }

        private static void SetField(object target, string name, object value)
        {
            for (Type t = target.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
                if (f == null) continue;
                f.SetValue(target, value);
                return;
            }
            Assert.Fail($"No field {name} on {target.GetType().Name}");
        }
    }
}
