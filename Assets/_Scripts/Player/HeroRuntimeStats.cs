using System;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.Meta;

namespace ProjectB.Player
{
    /// <summary>
    /// Единая модель рантайм-статов героя на время забега.
    /// Инициализируется от звёзд Созвездия (Sprint 21.6: апгрейды за монеты переехали в Созвездие) и пассивки выбранного героя,
    /// затем накапливает модификаторы карточек. Фон меню (attract) меты не читает.
    /// </summary>
    public class HeroRuntimeStats
    {
        public const float MAX_COOLDOWN_REDUCTION = 0.5f;
        public const float BASE_CRIT_MULTIPLIER = 1.1f;

        /// <summary>Hero starts the run this many levels higher (Constellation "Starting Level").</summary>
        public int StartingBonusLevels { get; private set; }

        public float HeroPassiveHpMultiplier { get; private set; } = 1f;
        public float HeroPassiveDamageMultiplier { get; private set; } = 1f;
        public float HeroPassiveSpeedMultiplier { get; private set; } = 1f;
        public float HeroPassiveXpMultiplier { get; private set; } = 1f;
        public float HeroPassiveMagnetMultiplier { get; private set; } = 1f;

        // --- Constellation (Sprint 11, merged with Upgrades in 21.6) ---
        public float TalentArmor { get; private set; }
        public float TalentCooldownReduction { get; private set; }
        public float TalentAreaPercent { get; private set; }
        public float TalentHpMultiplier { get; private set; } = 1f;
        public float TalentSpeedMultiplier { get; private set; } = 1f;
        public float TalentMagnetMultiplier { get; private set; } = 1f;
        public float TalentXpMultiplier { get; private set; } = 1f;
        public float TalentDamageMultiplier { get; private set; } = 1f;
        public float HealingMultiplier { get; private set; } = 1f;
        public float BossDamageMultiplier { get; private set; } = 1f;
        public float BonusIFrameSeconds { get; private set; }
        public float UltimateCooldownMultiplier { get; private set; } = 1f;
        public float SecretRewardMultiplier { get; private set; } = 1f;
        public bool HasSecretAndShrineTalent { get; private set; }
        public int BarrelRespawnBonus { get; private set; }
        public int FreeRerollBonus { get; private set; }
        /// <summary>Ability level cap from "Max level" stars (0 = none, base cap from <c>RunRulesConfig</c>).</summary>
        public int TalentAbilityLevelCap { get; private set; }
        public bool HasSecondWind { get; private set; }
        public int CrystalCoinBonus { get; private set; }
        /// <summary>HP restored per second by the Regeneration star (before <see cref="HealingMultiplier"/>).</summary>
        public float TalentRegenPerSecond { get; private set; }
        /// <summary>Non-boss enemies at or below this % of max HP die on any hit (0 = off).</summary>
        public float ExecuteThresholdPercent { get; private set; }
        public int MiniBossBonusShards { get; private set; }
        public int BanishCharges { get; private set; }
        /// <summary>Added to the heart drop chance (0.02 = +2 percentage points), star "Heart Chance".</summary>
        public float HeartDropChanceBonus { get; private set; }

        public float XpMultiplier => HeroPassiveXpMultiplier * TalentXpMultiplier * (1f + runXpBonusPercent / 100f);

        public float GlobalDamageMultiplier { get; private set; } = 1f;

        private float runXpBonusPercent;
        private float runArmor;
        private float runBossDamageReduction;
        private readonly float[] elementResistanceBonus = new float[7];
        private float runCooldownReduction;
        private float runAreaPercent;
        private float appliedTalentCrit;
        private float appliedTalentCoin;
        private float appliedTalentCritDamage;

        /// <summary>Total flat armor: run cards/passives + hero passive + Constellation stars.</summary>
        public float Armor => Mathf.Max(0f, runArmor + TalentArmor);

        /// <summary>Percentage reduction for incoming hits from bosses and mini-bosses (0..1).</summary>
        public float BossDamageReduction => Mathf.Clamp01(runBossDamageReduction);

        /// <summary>
        /// Global radius/area multiplier for AoE abilities, weapon splash and ultimates
        /// (Area Tome passive, Constellation stars). 1.0 = no bonus.
        /// </summary>
        public float GlobalAreaMultiplier => Mathf.Max(0.25f, 1f + (runAreaPercent + TalentAreaPercent) / 100f);
        public float MoveSpeedFlatBonus { get; private set; } = 0f;
        public float MagnetRadiusFlatBonus { get; private set; } = 0f;
        public int MaxHpFlatBonus { get; private set; } = 0;

        public float CooldownReduction => Mathf.Clamp(runCooldownReduction + TalentCooldownReduction, 0f, MAX_COOLDOWN_REDUCTION);
        public float CooldownReductionMultiplier => Mathf.Clamp(1f - CooldownReduction, 0.5f, 1f);
        public float CritChance { get; private set; } = 0f;
        public float CritMultiplier { get; private set; } = BASE_CRIT_MULTIPLIER;
        public float CoinMultiplier { get; private set; } = 1.0f;

        /// <summary>Итоговый множитель урона базового оружия: пассивка героя * Созвездие * забеговый GlobalDamage.</summary>
        public float WeaponDamageMultiplier => HeroPassiveDamageMultiplier * TalentDamageMultiplier * GlobalDamageMultiplier;

        /// <summary>Итоговый множитель урона способностей: пассивка героя * Созвездие * забеговый GlobalDamage.</summary>
        public float AbilityDamageMultiplier => HeroPassiveDamageMultiplier * TalentDamageMultiplier * GlobalDamageMultiplier;

        /// <summary>
        /// Multiplier of the hero's element power — puddles, statuses and reactions (22.4a, ElementPower). 1 for now:
        /// cards and Constellation stars that raise it come later.
        /// </summary>
        public float ElementalDamageMultiplier { get; private set; } = 1f;

        /// <summary>
        /// "Elemental Protection": the share of element damage on the hero — Burning, Poisoned, current, Explosion —
        /// and of the Freeze / Stun slow time it takes away. 0 = no protection; the Constellation star
        /// <c>def_elements</c> (5 × 10 %, 22.4g) sets it in <see cref="ApplyTalentBonuses"/>. Armour does not work
        /// against elements.
        /// </summary>
        public float ElementalProtection { get; private set; }

        /// <summary>Share of element damage and control time the hero still takes: 1 − protection.</summary>
        public float ElementalDamageTakenMultiplier => Mathf.Max(0f, 1f - ElementalProtection);

        /// <summary>Sets the elemental protection share (non-negative; may exceed 1.0).</summary>
        public void SetElementalProtection(float share) => ElementalProtection = Mathf.Max(0f, share);

        /// <summary>Total resistance share for <paramref name="element"/>: shared Elemental Protection + per-element bonus.</summary>
        public float GetElementResistance(Element element)
        {
            if (element == Element.None) return 0f;
            int idx = (int)element;
            float bonus = idx > 0 && idx < elementResistanceBonus.Length ? elementResistanceBonus[idx] : 0f;
            return ElementalProtection + bonus;
        }

        /// <summary>
        /// Damage multiplier for <paramref name="element"/>: positive = damage taken, 0 = immune,
        /// negative = heals hero for <c>|multiplier|</c> of the raw element damage (21.20d).
        /// </summary>
        public float GetElementDamageMultiplier(Element element) => 1f - GetElementResistance(element);

        /// <summary>Multiplier for Freeze/Stun slow durations (0..1, never negative).</summary>
        public float GetElementControlDurationMultiplier(Element element) => Mathf.Clamp01(1f - GetElementResistance(element));

        public event Action OnStatsChanged;

        public HeroRuntimeStats(
            SelectedHeroService selectedHeroService = null,
            TalentTreeManager talentTree = null,
            RunLaunchContext launchContext = null)
        {
            bool isAttract = launchContext != null && launchContext.IsAttract;
            if (isAttract)
            {
                ApplyHeroPassive(launchContext.ResolveHero(selectedHeroService), notify: false);
                return;
            }

            if (selectedHeroService != null)
            {
                ApplyHeroPassive(selectedHeroService.GetSelectedHero(), notify: false);
            }

            if (talentTree != null)
            {
                ApplyTalentBonuses(talentTree, notify: false);
            }
        }

        /// <summary>
        /// Applies permanent Constellation star effects for the run.
        /// Idempotent: calling again replaces previously applied values instead of stacking them
        /// (crit chance, crit damage and coins share fields with run cards, so only the delta is applied).
        /// </summary>
        public void ApplyTalentBonuses(TalentTreeManager talentTree, bool notify = true)
        {
            float crit = talentTree != null ? talentTree.GetTotalEffect(TalentEffectType.CritChancePercent) / 100f : 0f;
            float coin = talentTree != null ? talentTree.GetTotalEffect(TalentEffectType.CoinGainPercent) / 100f : 0f;
            float critDamage = talentTree != null ? talentTree.GetTotalEffect(TalentEffectType.CritDamagePercent) / 100f : 0f;

            CritChance = Mathf.Clamp01(CritChance - appliedTalentCrit + crit);
            CoinMultiplier = Mathf.Max(1f, CoinMultiplier - appliedTalentCoin + coin);
            CritMultiplier = Mathf.Max(1f, CritMultiplier - appliedTalentCritDamage + critDamage);
            appliedTalentCrit = crit;
            appliedTalentCoin = coin;
            appliedTalentCritDamage = critDamage;

            if (talentTree == null)
            {
                TalentArmor = 0f;
                TalentCooldownReduction = 0f;
                TalentAreaPercent = 0f;
                TalentHpMultiplier = TalentSpeedMultiplier = TalentMagnetMultiplier = TalentXpMultiplier = TalentDamageMultiplier = 1f;
                HealingMultiplier = BossDamageMultiplier = UltimateCooldownMultiplier = SecretRewardMultiplier = 1f;
                HasSecretAndShrineTalent = false;
                BonusIFrameSeconds = 0f;
                BarrelRespawnBonus = FreeRerollBonus = CrystalCoinBonus = 0;
                TalentAbilityLevelCap = 0;
                HasSecondWind = false;
                StartingBonusLevels = 0;
                TalentRegenPerSecond = 0f;
                ExecuteThresholdPercent = 0f;
                MiniBossBonusShards = 0;
                BanishCharges = 0;
                HeartDropChanceBonus = 0f;
                SetElementalProtection(0f);
            }
            else
            {
                TalentArmor = Mathf.Max(0f, talentTree.GetTotalEffect(TalentEffectType.ArmorFlat));
                TalentCooldownReduction = Mathf.Max(0f, talentTree.GetTotalEffect(TalentEffectType.CooldownReductionPercent) / 100f);
                TalentAreaPercent = talentTree.GetTotalEffect(TalentEffectType.GlobalAreaPercent);
                TalentHpMultiplier = 1f + talentTree.GetTotalEffect(TalentEffectType.MaxHpPercent) / 100f;
                TalentSpeedMultiplier = 1f + talentTree.GetTotalEffect(TalentEffectType.MoveSpeedPercent) / 100f;
                TalentMagnetMultiplier = 1f + talentTree.GetTotalEffect(TalentEffectType.MagnetPercent) / 100f;
                TalentXpMultiplier = 1f + talentTree.GetTotalEffect(TalentEffectType.XpGainPercent) / 100f;
                TalentDamageMultiplier = 1f + talentTree.GetTotalEffect(TalentEffectType.GlobalDamagePercent) / 100f;
                HealingMultiplier = 1f + talentTree.GetTotalEffect(TalentEffectType.HealingPercent) / 100f;
                BossDamageMultiplier = 1f + talentTree.GetTotalEffect(TalentEffectType.BossDamagePercent) / 100f;
                BonusIFrameSeconds = Mathf.Max(0f, talentTree.GetTotalEffect(TalentEffectType.IFrameSeconds));
                UltimateCooldownMultiplier = Mathf.Clamp(1f - talentTree.GetTotalEffect(TalentEffectType.UltimateCooldownPercent) / 100f, 0.4f, 1f);
                SecretRewardMultiplier = 1f + talentTree.GetTotalEffect(TalentEffectType.SecretAndShrineRewardPercent) / 100f;
                HasSecretAndShrineTalent = talentTree.HasEffect(TalentEffectType.SecretAndShrineRewardPercent);
                BarrelRespawnBonus = Mathf.Max(0, Mathf.RoundToInt(talentTree.GetTotalEffect(TalentEffectType.BarrelRespawnBonus)));
                FreeRerollBonus = Mathf.Max(0, Mathf.RoundToInt(talentTree.GetTotalEffect(TalentEffectType.FreeRerolls)));
                CrystalCoinBonus = Mathf.Max(0, Mathf.RoundToInt(talentTree.GetTotalEffect(TalentEffectType.CrystalCoinBonus)));
                HasSecondWind = talentTree.GetTotalEffect(TalentEffectType.SecondWind) > 0f;
                TalentAbilityLevelCap = talentTree.GetAbilityLevelCapBonus();
                StartingBonusLevels = Mathf.Max(0, Mathf.RoundToInt(talentTree.GetTotalEffect(TalentEffectType.StartLevel)));
                TalentRegenPerSecond = Mathf.Max(0f, talentTree.GetTotalEffect(TalentEffectType.RegenPerSecond));
                ExecuteThresholdPercent = Mathf.Clamp(talentTree.GetTotalEffect(TalentEffectType.ExecuteThresholdPercent), 0f, 50f);
                MiniBossBonusShards = Mathf.Max(0, Mathf.RoundToInt(talentTree.GetTotalEffect(TalentEffectType.MiniBossBonusShards)));
                BanishCharges = Mathf.Max(0, Mathf.RoundToInt(talentTree.GetTotalEffect(TalentEffectType.BanishCharges)));
                HeartDropChanceBonus = Mathf.Max(0f, talentTree.GetTotalEffect(TalentEffectType.HeartDropChancePercent) / 100f);
                SetElementalProtection(talentTree.GetTotalEffect(TalentEffectType.ElementProtectionPercent) / 100f);
            }

            if (notify)
            {
                OnStatsChanged?.Invoke();
            }
        }

        public int ApplySecretRewardMultiplier(int baseReward)
        {
            if (baseReward <= 0) return 0;
            return Mathf.Max(1, Mathf.RoundToInt(baseReward * SecretRewardMultiplier));
        }

        public int GetHealAmount(int baseAmount)
        {
            if (baseAmount <= 0) return 0;
            return Mathf.Max(1, Mathf.RoundToInt(baseAmount * HealingMultiplier));
        }

        /// <summary>Scales an authored radius by <see cref="GlobalAreaMultiplier"/>.</summary>
        public float GetScaledArea(float baseRadius)
        {
            return baseRadius * GlobalAreaMultiplier;
        }

        public void ApplyHeroPassive(HeroData heroData, bool notify = true)
        {
            HeroPassiveHpMultiplier = 1f;
            HeroPassiveDamageMultiplier = 1f;
            HeroPassiveSpeedMultiplier = 1f;
            HeroPassiveXpMultiplier = 1f;
            HeroPassiveMagnetMultiplier = 1f;

            if (heroData != null && heroData.passiveValue > 0f)
            {
                switch (heroData.passiveType)
                {
                    case HeroPassiveType.MaxHpPercent:
                        HeroPassiveHpMultiplier = 1f + heroData.passiveValue / 100f;
                        break;
                    case HeroPassiveType.GlobalDamagePercent:
                        HeroPassiveDamageMultiplier = 1f + heroData.passiveValue / 100f;
                        break;
                    case HeroPassiveType.MoveSpeedPercent:
                        HeroPassiveSpeedMultiplier = 1f + heroData.passiveValue / 100f;
                        break;
                    case HeroPassiveType.XpAndMagnetPercent:
                        float factor = 1f + heroData.passiveValue / 100f;
                        HeroPassiveXpMultiplier = factor;
                        HeroPassiveMagnetMultiplier = factor;
                        break;
                    case HeroPassiveType.None:
                    default:
                        break;
                }
            }

            if (notify)
            {
                OnStatsChanged?.Invoke();
            }
        }

        public void AddGlobalDamagePercent(float percent)
        {
            if (Mathf.Approximately(percent, 0f)) return;
            GlobalDamageMultiplier = Mathf.Max(0.1f, GlobalDamageMultiplier + percent / 100f);
            OnStatsChanged?.Invoke();
        }

        public void AddXpBonusPercent(float percent)
        {
            if (Mathf.Approximately(percent, 0f)) return;
            runXpBonusPercent = Mathf.Max(-90f, runXpBonusPercent + percent);
            OnStatsChanged?.Invoke();
        }

        public void AddArmor(float amount)
        {
            if (Mathf.Approximately(amount, 0f)) return;
            runArmor += amount;
            OnStatsChanged?.Invoke();
        }

        public void AddBossDamageReductionPercent(float percent)
        {
            if (Mathf.Approximately(percent, 0f)) return;
            runBossDamageReduction = Mathf.Max(0f, runBossDamageReduction + percent / 100f);
            OnStatsChanged?.Invoke();
        }

        public void AddElementResistance(Element element, float share)
        {
            int idx = (int)element;
            if (idx <= 0 || idx >= elementResistanceBonus.Length || Mathf.Approximately(share, 0f)) return;
            elementResistanceBonus[idx] += share;
            OnStatsChanged?.Invoke();
        }

        public void AddElementResistancePercent(Element element, float percent) => AddElementResistance(element, percent / 100f);

        public void AddMoveSpeed(float flatAmount)
        {
            if (Mathf.Approximately(flatAmount, 0f)) return;
            MoveSpeedFlatBonus += flatAmount;
            OnStatsChanged?.Invoke();
        }

        public void AddMagnetRadius(float flatAmount)
        {
            if (Mathf.Approximately(flatAmount, 0f)) return;
            MagnetRadiusFlatBonus += flatAmount;
            OnStatsChanged?.Invoke();
        }

        public void AddMaxHp(int flatAmount)
        {
            if (flatAmount == 0) return;
            MaxHpFlatBonus += flatAmount;
            OnStatsChanged?.Invoke();
        }

        public void AddCooldownReductionPercent(float percent)
        {
            if (Mathf.Approximately(percent, 0f)) return;
            runCooldownReduction = Mathf.Clamp(runCooldownReduction + percent / 100f, 0f, MAX_COOLDOWN_REDUCTION);
            OnStatsChanged?.Invoke();
        }

        public void AddAreaPercent(float percent)
        {
            if (Mathf.Approximately(percent, 0f)) return;
            runAreaPercent += percent;
            OnStatsChanged?.Invoke();
        }

        public void AddCritChancePercent(float percent)
        {
            if (Mathf.Approximately(percent, 0f)) return;
            CritChance = Mathf.Clamp01(CritChance + percent / 100f);
            OnStatsChanged?.Invoke();
        }

        public void AddCritMultiplier(float bonusMultiplier)
        {
            if (Mathf.Approximately(bonusMultiplier, 0f)) return;
            CritMultiplier = Mathf.Max(1.0f, CritMultiplier + bonusMultiplier);
            OnStatsChanged?.Invoke();
        }

        public void AddCoinBonusPercent(float percent)
        {
            if (Mathf.Approximately(percent, 0f)) return;
            CoinMultiplier = Mathf.Max(1f, CoinMultiplier + percent / 100f);
            OnStatsChanged?.Invoke();
        }

        public float GetEffectiveCooldown(float baseCooldown, float minCooldown = 0.1f)
        {
            return Mathf.Max(minCooldown, baseCooldown * CooldownReductionMultiplier);
        }

        public int RollDamage(float rawDamage, out bool isCrit)
        {
            if (rawDamage <= 0f)
            {
                isCrit = false;
                return 0;
            }

            isCrit = CritChance > 0f && (CritChance >= 1f || UnityEngine.Random.value < CritChance);
            float finalDamage = isCrit ? rawDamage * CritMultiplier : rawDamage;
            return Mathf.Max(1, Mathf.RoundToInt(finalDamage));
        }

        public int ApplyCoinMultiplier(int baseCoins)
        {
            if (baseCoins <= 0) return 0;
            return Mathf.Max(1, Mathf.RoundToInt(baseCoins * CoinMultiplier));
        }

        public int GetMaxHp(int baseMaxHp)
        {
            return Mathf.Max(1, Mathf.RoundToInt(baseMaxHp * HeroPassiveHpMultiplier * TalentHpMultiplier) + MaxHpFlatBonus);
        }

        public float GetMoveSpeed(float baseSpeed)
        {
            return Mathf.Max(0.1f, baseSpeed * HeroPassiveSpeedMultiplier * TalentSpeedMultiplier + MoveSpeedFlatBonus);
        }

        public float GetMagnetRadius(float baseRadius)
        {
            return Mathf.Max(0f, baseRadius * HeroPassiveMagnetMultiplier * TalentMagnetMultiplier + MagnetRadiusFlatBonus);
        }

        /// <summary>
        /// Incoming hit mitigation (21.20d): percentage reductions first (boss/mini-boss damage reduction),
        /// then flat armor subtraction (-1 damage per armor), minimum 1 damage on any positive hit.
        /// Elemental damage does not go through this method (Decision 26).
        /// </summary>
        public int CalculateMitigatedDamage(int incomingDamage, bool fromBoss = false)
        {
            if (incomingDamage <= 0) return 0;

            float reduced = incomingDamage;
            if (fromBoss && BossDamageReduction > 0f)
            {
                reduced *= 1f - BossDamageReduction;
            }

            if (Armor > 0f)
            {
                reduced -= Armor;
            }

            return Mathf.Max(1, Mathf.RoundToInt(reduced));
        }
    }
}
