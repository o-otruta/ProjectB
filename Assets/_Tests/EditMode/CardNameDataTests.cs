using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectB.Core;
using ProjectB.LevelUp;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Card names must agree with the card data (21.13): a number in a name ("Fireball: +4 Damage") is the card's value,
    /// in the asset's <c>cardName</c> and in every language, so a rebalance cannot leave stale numbers behind (12.8 did,
    /// on 13 cards). New-ability cards carry no leading "+": the card already says "New active / passive ability".
    /// </summary>
    public class CardNameDataTests
    {
        private static readonly string[] Languages = { "en", "uk", "ru" };

        /// <summary>A signed number in a name: "+4", "+3.5", "-0.6s", "+0.2x", "+7%".</summary>
        private static readonly Regex SignedNumber = new Regex(@"[+\-−](\d+(?:[.,]\d+)?)", RegexOptions.CultureInvariant);

        private static List<CardData> LoadCatalogCards()
        {
            CardCatalog catalog = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(catalog, "Resources/CardCatalog.asset");
            return catalog.cards;
        }

        private static Dictionary<string, string> LoadTable(string code)
        {
            TextAsset asset = Resources.Load<TextAsset>("Localization/" + code);
            Assert.IsNotNull(asset, $"Missing Resources/Localization/{code}.json");
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            LocalizationJsonParser.ParseInto(asset.text, map);
            return map;
        }

        private static bool TryGetValue(CardData card, out float value)
        {
            switch (card)
            {
                case AbilityModifierCardData modifier: value = modifier.value; return true;
                case StatUpgradeCardData stat: value = stat.value; return true;
                default: value = 0f; return false;
            }
        }

        /// <summary>Every name of a card: the asset's own and one per language.</summary>
        private static IEnumerable<(string where, string name)> Names(CardData card, Dictionary<string, string>[] tables)
        {
            yield return ("cardName", card.cardName);
            if (string.IsNullOrEmpty(card.nameKey)) yield break;
            for (int i = 0; i < Languages.Length; i++)
            {
                if (tables[i].TryGetValue(card.nameKey, out string localized)) yield return (Languages[i], localized);
            }
        }

        [Test]
        public void NumbersInCardNames_MatchCardValues_InAssetAndEveryLanguage()
        {
            var tables = new Dictionary<string, string>[Languages.Length];
            for (int i = 0; i < Languages.Length; i++) tables[i] = LoadTable(Languages[i]);

            var problems = new List<string>();
            int checkedNames = 0;
            foreach (CardData card in LoadCatalogCards())
            {
                if (card == null || !TryGetValue(card, out float value)) continue;
                foreach ((string where, string name) in Names(card, tables))
                {
                    if (string.IsNullOrEmpty(name)) continue;
                    MatchCollection numbers = SignedNumber.Matches(name);
                    if (numbers.Count == 0) continue;
                    checkedNames++;
                    if (numbers.Count > 1)
                    {
                        problems.Add($"{card.name} [{where}] '{name}': more than one number");
                        continue;
                    }

                    float named = float.Parse(numbers[0].Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
                    if (Mathf.Abs(named - Mathf.Abs(value)) > 0.0001f)
                        problems.Add($"{card.name} [{where}] '{name}': value is {value.ToString(CultureInfo.InvariantCulture)}");
                }
            }

            Assert.Greater(checkedNames, 100, "Cards with a number in the name are checked in the asset and three languages");
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void NewAbilityCardNames_HaveNoLeadingPlus()
        {
            var tables = new Dictionary<string, string>[Languages.Length];
            for (int i = 0; i < Languages.Length; i++) tables[i] = LoadTable(Languages[i]);

            var problems = new List<string>();
            foreach (CardData card in LoadCatalogCards())
            {
                if (!(card is AbilityCardData)) continue;
                foreach ((string where, string name) in Names(card, tables))
                {
                    if (!string.IsNullOrEmpty(name) && name.TrimStart().StartsWith("+", StringComparison.Ordinal))
                        problems.Add($"{card.name} [{where}] '{name}'");
                }
            }

            Assert.IsEmpty(problems, string.Join("\n", problems));
        }
    }
}
