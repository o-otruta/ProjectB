using System;
using System.Globalization;
using UnityEngine;
using VContainer;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.Ads
{
    public class AdManager
    {
        public const string CONFIG_RESOURCE_PATH = "AdConfig";
        private const string DATE_FORMAT = "yyyy-MM-dd";

        private readonly SaveManager saveManager;
        private readonly AdConfig config;
        private readonly IAdProvider provider;

        private int sessionRewardedCount;
        private bool isShowingAd;

        public AdConfig Config => config;
        public int SessionRewardedCount => sessionRewardedCount;
        public int DailyRewardedCount
        {
            get
            {
                EnsureDailyCounterCurrent();
                return saveManager?.Data != null ? Mathf.Max(0, saveManager.Data.rewardedAdsWatchedToday) : 0;
            }
        }
        public bool IsShowingAd => isShowingAd;
        public bool IsAdsAvailable => provider != null && !(provider is NullAdProvider);
        public float ReviveInvulnerabilitySeconds => config != null ? Mathf.Max(0f, config.reviveInvulnerabilitySeconds) : 3f;

        public event Action OnAdStateChanged;

        [Inject]
        public AdManager(SaveManager saveManager)
            : this(saveManager, Resources.Load<AdConfig>(CONFIG_RESOURCE_PATH), CreateDefaultProvider())
        {
        }

        public AdManager(SaveManager saveManager, AdConfig config, IAdProvider provider)
        {
            this.saveManager = saveManager;
            this.config = config;
            this.provider = provider ?? CreateDefaultProvider();
            this.provider.Initialize(this.config);
            EnsureDailyCounterCurrent();
        }

        /// <summary>
        /// Picks the ad provider for a build. <see cref="MockAdProvider"/> grants rewards without showing
        /// anything, so it is limited to the Editor and development builds; any release build without a real
        /// ad SDK (Web Basic Launch, PLATFORM_CRAZYGAMES before its provider exists, Android without AdMob)
        /// gets <see cref="NullAdProvider"/>, which hides every ad-gated button.
        /// </summary>
        public static AdProviderKind ResolveDefaultProviderKind(bool isEditor, bool isDevelopmentBuild, bool hasAdMobSdk)
        {
            if (hasAdMobSdk && !isEditor) return AdProviderKind.AdMob;
            if (isEditor || isDevelopmentBuild) return AdProviderKind.Mock;
            return AdProviderKind.Null;
        }

        private static IAdProvider CreateDefaultProvider()
        {
            bool isEditor = false;
            bool isDevelopmentBuild = false;
            bool hasAdMobSdk = false;
#if UNITY_EDITOR
            isEditor = true;
#endif
#if DEVELOPMENT_BUILD
            isDevelopmentBuild = true;
#endif
#if GOOGLE_MOBILE_ADS
            hasAdMobSdk = true;
#endif
            switch (ResolveDefaultProviderKind(isEditor, isDevelopmentBuild, hasAdMobSdk))
            {
#if GOOGLE_MOBILE_ADS
                case AdProviderKind.AdMob:
                    return new AdMobAdProvider();
#endif
                case AdProviderKind.Mock:
                    return new MockAdProvider();
                default:
                    return new NullAdProvider();
            }
        }

        private string GetTodayUtcString()
        {
            return DateTime.UtcNow.Date.ToString(DATE_FORMAT, CultureInfo.InvariantCulture);
        }

        private void EnsureDailyCounterCurrent()
        {
            if (saveManager?.Data == null) return;

            string today = GetTodayUtcString();
            if (!string.Equals(saveManager.Data.lastAdWatchDate, today, StringComparison.Ordinal))
            {
                saveManager.Data.lastAdWatchDate = today;
                saveManager.Data.rewardedAdsWatchedToday = 0;
            }
        }

        private void IncrementRewardedCounts()
        {
            EnsureDailyCounterCurrent();
            sessionRewardedCount++;

            if (saveManager?.Data != null)
            {
                saveManager.Data.rewardedAdsWatchedToday++;
                saveManager.Data.lastAdWatchDate = GetTodayUtcString();
                saveManager.Save();
            }
        }

        public bool CanShowRewarded()
        {
            EnsureDailyCounterCurrent();

            if (isShowingAd || provider == null || !provider.IsRewardedReady)
            {
                return false;
            }

            int maxPerSession = config != null ? config.maxRewardedPerSession : 10;
            int maxPerDay = config != null ? config.maxRewardedPerDay : 20;

            return sessionRewardedCount < maxPerSession && DailyRewardedCount < maxPerDay;
        }

        public bool ShowRewarded(AdPlacement placement, Action onRewardGranted, Action onFailed = null)
        {
            if (!CanShowRewarded())
            {
                onFailed?.Invoke();
                return false;
            }

            isShowingAd = true;
            provider.ShowRewarded(placement.ToString(), granted =>
            {
                isShowingAd = false;
                if (granted)
                {
                    IncrementRewardedCounts();
                    onRewardGranted?.Invoke();
                }
                else
                {
                    onFailed?.Invoke();
                }
                OnAdStateChanged?.Invoke();
            });

            return true;
        }

        public void NotifyRunCompleted()
        {
            if (saveManager?.Data == null) return;
            saveManager.Data.runsSinceLastInterstitial++;
        }

        public bool ShouldShowInterstitial()
        {
            if (isShowingAd || provider == null || !provider.IsInterstitialReady) return false;
            if (saveManager?.Data != null && saveManager.Data.adsRemoved) return false;

            int threshold = config != null ? config.runsPerInterstitial : 0;
            if (threshold <= 0) return false;

            int runs = saveManager?.Data != null ? saveManager.Data.runsSinceLastInterstitial : 0;
            return runs >= threshold;
        }

        public void TryShowInterstitialBetweenRuns(Action onComplete)
        {
            if (!ShouldShowInterstitial())
            {
                onComplete?.Invoke();
                return;
            }

            if (saveManager?.Data != null)
            {
                saveManager.Data.runsSinceLastInterstitial = 0;
                saveManager.Save();
            }

            isShowingAd = true;
            provider.ShowInterstitial(AdPlacement.BetweenRunsInterstitial.ToString(), () =>
            {
                isShowingAd = false;
                OnAdStateChanged?.Invoke();
                onComplete?.Invoke();
            });
        }
    }
}
