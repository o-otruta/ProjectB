using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Elements;
using ProjectB.Meta;

namespace ProjectB.UI
{
    /// <summary>
    /// Sprint 21.7e: the "Reactions" button that opens <see cref="ReactionCodexUI"/>. It is a copy of a neighbouring
    /// Secondary button of the same screen (pause: Settings; abilities: Back), so size token, face, label style, letter
    /// case and focus ring stay those of the screen. Persistent listeners of the template are switched off on the copy.
    /// </summary>
    public static class ReactionCodexButton
    {
        public const string LABEL_KEY = "ui.reaction.codex_button";

        public static ThemedButton Create(Component template, Transform parent, int siblingIndex, UnityAction onClick)
        {
            if (template == null || parent == null) return null;
            GameObject go = Object.Instantiate(template.gameObject, parent, false);
            go.name = "ReactionsButton";
            go.SetActive(true);
            go.transform.SetSiblingIndex(Mathf.Clamp(siblingIndex, 0, parent.childCount - 1));

            var button = go.GetComponent<Button>();
            if (button != null)
            {
                for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                    button.onClick.SetPersistentListenerState(i, UnityEventCallState.Off);
                button.onClick.AddListener(onClick);
            }

            var themed = go.GetComponent<ThemedButton>();
            if (themed != null)
            {
                themed.SetStyle(ButtonStyle.Secondary);
                if (themed.Icon != null)
                {
                    themed.Icon.sprite = UiTheme.Current.iconCodex;
                    themed.Icon.enabled = themed.Icon.sprite != null;
                }
                if (themed.Label != null) SetLabel(themed.Label);
            }
            else
            {
                var label = go.GetComponentInChildren<TMPro.TMP_Text>(true);
                if (label != null) SetLabel(label);
            }

            if (button != null && template.TryGetComponent(out Selectable source)) LinkNavigation(source, button);
            return themed;
        }

        /// <summary>Whether the save has seen a reaction (codex rows and collection chips).</summary>
        public static bool IsDiscovered(SaveManager save, ReactionId reaction) =>
            save != null && save.IsReactionDiscovered(ReactionIds.Id(reaction));

        /// <summary>
        /// Rebinds the copied label to the Reactions key. A stack written in capitals (pause: RESUME / SETTINGS) gets
        /// "REACTIONS", a mixed-case one (abilities: Back) keeps "Reactions".
        /// </summary>
        private static void SetLabel(TMPro.TMP_Text label)
        {
            bool capitals = IsCapitals(label.text);
            if (!label.TryGetComponent(out LocalizedText localized))
                localized = label.gameObject.AddComponent<LocalizedText>();
            else capitals |= localized.Uppercase;
            localized.Uppercase = capitals;
            localized.SetKey(LABEL_KEY);
            if (string.IsNullOrEmpty(label.text))
            {
                string text = Loc.Get(LABEL_KEY, "Reactions");
                label.text = capitals ? text.ToUpperInvariant() : text;
            }
        }

        /// <summary>True when the text has letters and none of them is lower-case ("SETTINGS", "НАЛАШТУВАННЯ").</summary>
        public static bool IsCapitals(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            bool letters = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (!char.IsLetter(c)) continue;
                if (char.IsLower(c)) return false;
                letters = true;
            }
            return letters;
        }

        /// <summary>Keeps an explicit up / down chain intact: template → copy → template's old "down".</summary>
        private static void LinkNavigation(Selectable template, Selectable copy)
        {
            Navigation nav = template.navigation;
            if (nav.mode != Navigation.Mode.Explicit) return;
            Selectable below = nav.selectOnDown;

            Navigation copyNav = copy.navigation;
            copyNav.mode = Navigation.Mode.Explicit;
            copyNav.selectOnUp = template;
            copyNav.selectOnDown = below;
            copy.navigation = copyNav;

            nav.selectOnDown = copy;
            template.navigation = nav;

            if (below != null)
            {
                Navigation belowNav = below.navigation;
                if (belowNav.mode == Navigation.Mode.Explicit && belowNav.selectOnUp == template)
                {
                    belowNav.selectOnUp = copy;
                    below.navigation = belowNav;
                }
            }
        }
    }
}
