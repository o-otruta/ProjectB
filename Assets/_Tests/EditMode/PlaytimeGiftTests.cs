using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Data;
using ProjectB.Meta;
using ProjectB.UI;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Plan 22.7b: gifts for time in the game today replace the daily bonus. Time counts only while the player is here,
    /// the gifts open at their minutes, the player claims every gift and it is paid once, and the day starts over at local
    /// midnight — gifts opened and not claimed are lost then, a clock set back keeps the day. While the lucky wheel is
    /// hidden, no gift gives a ticket.
    /// </summary>
    public class PlaytimeGiftTests
    {
        private static readonly DateTime Start = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Local);

        private sealed class FakeClock : IClock
        {
            public DateTime LocalNow { get; set; } = Start;
            public DateTime UtcNow => LocalNow.ToUniversalTime();
        }

        private readonly List<IDisposable> disposables = new List<IDisposable>();
        private readonly List<Object> created = new List<Object>();
        private FakeClock clock;
        private InMemorySaveStorage storage;
        private SaveManager save;
        private RetentionConfig config;

        [SetUp]
        public void SetUp()
        {
            clock = new FakeClock();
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

        private PlaytimeGiftService Service(AppPresenceService presence = null)
        {
            var service = new PlaytimeGiftService(save, config, clock, presence);
            service.Initialize();
            disposables.Add(service);
            return service;
        }

        private static float Minutes(float minutes) => minutes * 60f;

        // ---------------------------------------------------------------- Config

        [Test]
        public void ShippedConfig_HoldsTheEightStartingGifts()
        {
            var shipped = Resources.Load<RetentionConfig>(RetentionConfig.RESOURCE_PATH);
            Assert.IsNotNull(shipped);
            Assert.IsNotNull(shipped.playtimeGifts);
            float[] minutes = { 2, 5, 10, 15, 20, 30, 45, 60 };
            Assert.AreEqual(minutes.Length, shipped.playtimeGifts.Length, "The asset stores the gifts, not only the code defaults");
            int tickets = 0, shards = 0;
            for (int i = 0; i < minutes.Length; i++)
            {
                PlaytimeGiftReward gift = shipped.playtimeGifts[i];
                Assert.AreEqual(minutes[i], gift.minutes, 1e-4f, $"gift {i}");
                Assert.IsTrue(gift.HasCoins || gift.shards > 0 || gift.tickets > 0, $"gift {i} gives something");
                tickets += gift.tickets;
                shards += gift.shards;
            }
            Assert.AreEqual(4, tickets, "Wheel tickets a day from gifts — kept for when the wheel comes back");
            Assert.AreEqual(6, shards, "Boss Shards a day from gifts");
        }

        [Test]
        public void ShippedConfig_HidesTheWheel_AndNoGiftIsEmptyWithoutItsTicket()
        {
            var shipped = Resources.Load<RetentionConfig>(RetentionConfig.RESOURCE_PATH);
            Assert.IsNotNull(shipped);
            Assert.IsFalse(shipped.luckyWheelEnabled, "The lucky wheel is hidden until the third submission (author 13.12.2026)");
            for (int i = 0; i < shipped.playtimeGifts.Length; i++)
            {
                PlaytimeGiftReward gift = shipped.playtimeGifts[i];
                Assert.AreEqual(0, shipped.GiftTickets(gift), $"gift {i}: no ticket while the wheel is hidden");
                Assert.IsTrue(gift.HasCoins || gift.shards > 0, $"gift {i} gives something besides its ticket");
            }
            Assert.IsFalse(shipped.QuestsGiveTickets, "Quests give no ticket while the wheel is hidden");
        }

        [Test]
        public void Coins_AreAShareOfTheBestRun_WithAFloor()
        {
            PlaytimeGiftService service = Service();
            Assert.AreEqual(30, service.CoinsFor(0), "No best run: the 2-minute gift gives its floor");
            Assert.AreEqual(40, service.CoinsFor(1), "The 5-minute gift: coins and a ticket");
            Assert.AreEqual(0, service.CoinsFor(3), "The 15-minute gift is a shard only");

            save.Data.bestRunCoins = 400;
            Assert.AreEqual(60, service.CoinsFor(0), "15 % of 400");
            Assert.AreEqual(80, service.CoinsFor(1), "20 % of 400");
            Assert.AreEqual(100, service.CoinsFor(2), "25 % of 400");
            Assert.AreEqual(300, service.CoinsFor(7), "75 % of 400");
        }

        // ---------------------------------------------------------------- Counting time

        [Test]
        public void Playtime_OpensGiftsAtTheirMinutes()
        {
            PlaytimeGiftService service = Service();
            int changed = 0;
            service.Changed += () => changed++;

            service.AddPlaytime(Minutes(2f) - 1f);
            Assert.AreEqual(0, service.ReadyCount);
            Assert.AreEqual(1f, service.SecondsToNextGift, 1e-3f);
            Assert.AreEqual(0, changed, "No gift crossed — no event, no save");

            service.AddPlaytime(1f);
            Assert.IsTrue(service.IsReady(0));
            Assert.AreEqual(1, service.ReadyCount);
            Assert.AreEqual(1, changed);
            Assert.AreEqual(Minutes(3f), service.SecondsToNextGift, 1e-3f, "5 minutes is next");

            service.AddPlaytime(Minutes(60f));
            Assert.AreEqual(8, service.ReadyCount, "An hour opens every gift of the day");
            Assert.Less(service.SecondsToNextGift, 0f, "Nothing left to open today");
        }

        [Test]
        public void Seconds_StayInMemory_UntilASaveOrAGiftWritesThem()
        {
            PlaytimeGiftService service = Service();
            service.AddPlaytime(30f);
            Assert.AreEqual(0f, save.Data.giftSecondsToday, "Not written every frame");
            Assert.AreEqual(30f, service.SecondsToday, 1e-3f);

            save.Save();
            Assert.AreEqual(30f, save.Data.giftSecondsToday, 1e-3f, "Any save stamps the play time");

            service.AddPlaytime(Minutes(2f));
            var reloaded = new SaveManager(storage);
            disposables.Add(reloaded);
            Assert.AreEqual(150f, reloaded.Data.giftSecondsToday, 1e-3f, "An opened gift saves at once");
        }

        [Test]
        public void TimeAway_IsNotCounted_AndLeavingKeepsThePlayTime()
        {
            var presence = new AppPresenceService(followApplicationFocus: false);
            disposables.Add(presence);
            PlaytimeGiftService service = Service(presence);
            service.AddPlaytime(40f);

            presence.SetPresent(false);
            Assert.AreEqual(40f, save.Data.giftSecondsToday, 1e-3f, "Leaving writes the play time, in case the page closes");
            var reloaded = new SaveManager(storage);
            disposables.Add(reloaded);
            Assert.AreEqual(40f, reloaded.Data.giftSecondsToday, 1e-3f);

            for (int i = 0; i < 10; i++) service.Tick();
            Assert.AreEqual(40f, service.SecondsToday, 1e-3f, "A hidden or unfocused tab does not count");
        }

        [Test]
        public void ReloadedSave_PicksUpTheDayTheTimeAndTheClaims()
        {
            save.Data.giftDay = "2026-12-13";
            save.Data.giftSecondsToday = Minutes(6f);
            save.Data.giftsClaimedMask = 1;
            PlaytimeGiftService service = Service();

            Assert.AreEqual(Minutes(6f), service.SecondsToday, 1e-3f);
            Assert.IsTrue(service.IsClaimed(0));
            Assert.IsTrue(service.IsReady(1), "5 minutes reached, not claimed");
            Assert.AreEqual(1, service.ReadyCount);
            Assert.AreEqual("2026-12-13", save.Data.giftDay, "The same local day keeps its gifts");
        }

        // ---------------------------------------------------------------- Claims

        [Test]
        public void Claim_PaysCoinsShardsAndTickets_Once()
        {
            save.Data.bestRunCoins = 400;
            PlaytimeGiftService service = Service();
            service.AddPlaytime(Minutes(15f));
            Assert.AreEqual(4, service.ReadyCount, "2, 5, 10 and 15 minutes");

            Assert.IsTrue(service.Claim(0));
            Assert.AreEqual(60, save.Data.coins);
            Assert.IsFalse(service.Claim(0), "A claimed gift is paid once");
            Assert.AreEqual(60, save.Data.coins);
            Assert.AreEqual(1, save.Data.giftDays, "The first gift of the day counts the day");

            Assert.IsTrue(service.Claim(1));
            Assert.AreEqual(1, save.Data.wheelTickets);
            Assert.AreEqual(140, save.Data.coins, "+80 for 5 minutes");

            Assert.AreEqual(2, service.ClaimAllReady(), "10 and 15 minutes");
            Assert.AreEqual(240, save.Data.coins, "+100 for 10 minutes");
            Assert.AreEqual(1, save.Data.bossShards, "+1 for 15 minutes");
            Assert.AreEqual(0, service.ReadyCount);
            Assert.AreEqual(0, service.ClaimAllReady());
            Assert.AreEqual(1, save.Data.giftDays, "Still one day");
            Assert.AreEqual(0b1111, save.Data.giftsClaimedMask);
        }

        [Test]
        public void Claim_BeforeTheGiftOpens_OrOutOfRange_DoesNothing()
        {
            PlaytimeGiftService service = Service();
            service.AddPlaytime(Minutes(3f));
            Assert.IsFalse(service.Claim(1), "5 minutes not reached");
            Assert.IsFalse(service.Claim(-1));
            Assert.IsFalse(service.Claim(99));
            Assert.AreEqual(0, save.Data.coins);
            Assert.AreEqual(0, save.Data.wheelTickets);
            Assert.AreEqual(0, save.Data.giftDays);
        }

        [Test]
        public void WheelHidden_GiftsGiveNoTickets_AndKeepTheirOtherRewards()
        {
            config.luckyWheelEnabled = false;
            PlaytimeGiftService service = Service();
            service.AddPlaytime(Minutes(60f));
            Assert.AreEqual(0, service.TicketsFor(1), "The 5-minute gift shows no ticket");
            Assert.AreEqual(8, service.ClaimAllReady());
            Assert.AreEqual(0, save.Data.wheelTickets, "No gift gives a ticket while the wheel is hidden");
            Assert.AreEqual(30 + 40 + 50 + 70 + 100 + 150, save.Data.coins, "The coins stay");
            Assert.AreEqual(6, save.Data.bossShards, "The shards stay");
        }

        // ---------------------------------------------------------------- Days

        [Test]
        public void LocalMidnight_StartsOver_AndTheUnclaimedGiftsAreLost()
        {
            PlaytimeGiftService service = Service();
            Assert.AreEqual("2026-12-13", save.Data.giftDay);
            service.AddPlaytime(Minutes(6f));
            int changed = 0;
            service.Changed += () => changed++;

            clock.LocalNow = new DateTime(2026, 12, 13, 23, 59, 0, DateTimeKind.Local);
            Assert.IsFalse(service.CheckDay(), "Same local day");

            clock.LocalNow = new DateTime(2026, 12, 14, 0, 1, 0, DateTimeKind.Local);
            Assert.IsTrue(service.CheckDay());
            Assert.AreEqual(1, changed);
            Assert.AreEqual(0, save.Data.coins, "Nothing is paid by itself: the player claims every gift");
            Assert.AreEqual(0, save.Data.wheelTickets);
            Assert.AreEqual(0, save.Data.giftDays, "A day without a claimed gift does not count");
            Assert.AreEqual(0f, service.SecondsToday);
            Assert.AreEqual(0, save.Data.giftsClaimedMask);
            Assert.AreEqual("2026-12-14", save.Data.giftDay);
            Assert.AreEqual(0, service.ReadyCount);
            Assert.IsFalse(service.CheckDay(), "Checked once per day");
        }

        [Test]
        public void ClockSetBack_KeepsTheDay()
        {
            PlaytimeGiftService service = Service();
            service.AddPlaytime(Minutes(6f));
            Assert.IsTrue(service.Claim(0));

            clock.LocalNow = Start.AddDays(-3);
            Assert.IsFalse(service.CheckDay(), "An earlier date does not start a day");
            Assert.AreEqual(Minutes(6f), service.SecondsToday, 1e-3f);
            Assert.IsTrue(service.IsClaimed(0), "The claim stays — no second payout");
            Assert.AreEqual("2026-12-13", save.Data.giftDay);

            clock.LocalNow = Start;
            Assert.IsFalse(service.CheckDay(), "Back to the real date: still the same day");
        }

        [Test]
        public void GiftDays_CountOnlyDaysWithAGift()
        {
            PlaytimeGiftService service = Service();
            service.AddPlaytime(Minutes(2f));
            service.ClaimAllReady();
            Assert.AreEqual(1, save.Data.giftDays);

            clock.LocalNow = Start.AddDays(1);
            service.CheckDay();
            service.AddPlaytime(Minutes(1f));
            clock.LocalNow = Start.AddDays(2);
            service.CheckDay();
            Assert.AreEqual(1, save.Data.giftDays, "A day without an opened gift does not count");

            service.AddPlaytime(Minutes(2f));
            service.Claim(0);
            Assert.AreEqual(2, save.Data.giftDays);
        }

        [Test]
        public void DevNextDay_StartsANewDay()
        {
            PlaytimeGiftService service = Service();
            service.DevAddMinutes(2f);
            Assert.AreEqual(1, service.ReadyCount);
            Assert.IsTrue(service.DevStartNextDay());
            Assert.AreEqual(0, save.Data.coins, "The unclaimed gift is lost");
            Assert.AreEqual(0, service.ReadyCount);
            Assert.AreEqual(0f, service.SecondsToday);
            Assert.AreEqual("2026-12-13", save.Data.giftDay, "The real date stays the day");
        }

        // ---------------------------------------------------------------- Window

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

        private PlaytimeGiftTileUI Tile(Transform parent, int index)
        {
            var go = new GameObject("Gift" + index, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var ready = new GameObject("Ready");
            ready.transform.SetParent(go.transform, false);
            ready.SetActive(false);
            var claimed = new GameObject("Claimed");
            claimed.transform.SetParent(go.transform, false);
            claimed.SetActive(false);
            var progress = new GameObject("Progress");
            progress.transform.SetParent(go.transform, false);
            var tile = go.AddComponent<PlaytimeGiftTileUI>();
            SetField(tile, "button", go.GetComponent<Button>());
            SetField(tile, "readyMark", ready);
            SetField(tile, "claimedMark", claimed);
            SetField(tile, "progressRoot", progress);
            return tile;
        }

        [Test]
        public void Window_ShowsTheStates_AndClaimsByTileOrAllAtOnce()
        {
            PlaytimeGiftService service = Service();
            var root = new GameObject("PlaytimeGiftsPopup");
            created.Add(root);
            var panel = new GameObject("PopupPanel");
            panel.transform.SetParent(root.transform, false);
            panel.SetActive(false);
            var tiles = new PlaytimeGiftTileUI[8];
            for (int i = 0; i < tiles.Length; i++) tiles[i] = Tile(panel.transform, i);
            var claimGo = new GameObject("ClaimButton", typeof(RectTransform), typeof(Image), typeof(Button));
            claimGo.transform.SetParent(panel.transform, false);
            var claim = claimGo.GetComponent<Button>();
            var popup = root.AddComponent<PlaytimeGiftsPopupUI>();
            SetField(popup, "popupPanel", panel);
            SetField(popup, "tiles", tiles);
            SetField(popup, "claimButton", claim);
            popup.Construct(service);

            var todayGo = new GameObject("Today", typeof(RectTransform), typeof(TMPro.TextMeshProUGUI));
            todayGo.transform.SetParent(panel.transform, false);
            var today = todayGo.GetComponent<TMPro.TextMeshProUGUI>();
            SetField(popup, "todayText", today);

            service.AddPlaytime(Minutes(12f));
            popup.Show();
            StringAssert.Contains("12:00", today.text, "The time in the game today");
            StringAssert.DoesNotContain("3:00", today.text, "No countdown to the next gift");
            Assert.IsTrue(popup.IsOpen);
            Assert.IsTrue(tiles[0].IsReadyShown && tiles[1].IsReadyShown && tiles[2].IsReadyShown, "2, 5 and 10 minutes open");
            Assert.IsFalse(tiles[3].IsReadyShown, "15 minutes still ahead");
            Assert.IsFalse(tiles[3].Button.interactable, "A locked tile cannot be pressed");
            Assert.IsTrue(claim.interactable);

            tiles[0].Button.onClick.Invoke();
            Assert.AreEqual(30, save.Data.coins, "Pressing an open tile claims its gift");
            Assert.IsTrue(tiles[0].IsClaimedShown, "The window follows the claim at once");
            Assert.IsFalse(tiles[0].IsReadyShown);

            claim.onClick.Invoke();
            Assert.AreEqual(120, save.Data.coins, "+40 for 5 minutes and +50 for 10 minutes");
            Assert.AreEqual(1, save.Data.wheelTickets, "+1 ticket for 5 minutes");
            Assert.IsFalse(claim.interactable, "Nothing left to claim");
            Assert.IsTrue(tiles[1].IsClaimedShown && tiles[2].IsClaimedShown);

            popup.Hide();
            Assert.IsFalse(popup.IsOpen);
        }
    }
}
