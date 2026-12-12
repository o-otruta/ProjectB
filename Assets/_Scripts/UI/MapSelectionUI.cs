using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VContainer;

namespace ProjectB.UI
{
    public sealed class MapSelectionUI : MonoBehaviour
    {
        [SerializeField] private Button previousButton;
        [SerializeField] private Button nextButton;
        [SerializeField] private TMP_Text mapName;
        [SerializeField] private TMP_Text status;
        [SerializeField] private Image bossIcon;
        [SerializeField] private Image elementIcon;
        [SerializeField] private Image accent;

        private MapSelectionService maps;
        private SaveManager save;
        private LocalizationService localization;
        private bool subscribed;

        public Button PreviousButton => previousButton;
        public Button NextButton => nextButton;

        [Inject]
        public void Construct(MapSelectionService maps, SaveManager save, LocalizationService localization)
        {
            Unsubscribe();
            this.maps = maps;
            this.save = save;
            this.localization = localization;
            if (isActiveAndEnabled) OnEnable();
        }

        private void Awake()
        {
            previousButton.onClick.AddListener(SelectPrevious);
            nextButton.onClick.AddListener(SelectNext);
        }

        private void OnEnable()
        {
            if (maps == null || subscribed) return;
            maps.SelectionChanged += HandleSelectionChanged;
            save.OnDataChanged += Refresh;
            localization.LanguageChanged += Refresh;
            subscribed = true;
            Refresh();
        }

        private void OnDisable() => Unsubscribe();

        private void Unsubscribe()
        {
            if (!subscribed) return;
            maps.SelectionChanged -= HandleSelectionChanged;
            save.OnDataChanged -= Refresh;
            localization.LanguageChanged -= Refresh;
            subscribed = false;
        }

        private void OnDestroy()
        {
            previousButton.onClick.RemoveListener(SelectPrevious);
            nextButton.onClick.RemoveListener(SelectNext);
            Unsubscribe();
        }

        public void SelectPrevious() => Step(-1);
        public void SelectNext() => Step(1);

        private void Step(int direction)
        {
            if (maps == null || maps.Maps.Count < 2) return;
            int index = 0;
            while (index < maps.Maps.Count && maps.Maps[index] != maps.SelectedMap) index++;
            int next = (index + direction + maps.Maps.Count) % maps.Maps.Count;
            maps.Select(maps.Maps[next]);
        }

        private void HandleSelectionChanged(MapData _) => Refresh();

        public void Refresh()
        {
            if (!isActiveAndEnabled) return;
            MapData map = maps?.SelectedMap;
            if (map == null) return;

            mapName.text = localization.Get(map.nameKey, map.name);
            status.text = maps.GetAvailability(map) switch
            {
                MapAvailability.Locked => localization.Get(map.unlockRequirementKey, "Locked"),
                MapAvailability.ComingSoon => localization.Get("ui.map.coming_soon", "Coming soon"),
                _ => maps.GetWins(map) > 0
                    ? localization.Get("ui.map.victory", "Victory")
                    : localization.Format("ui.map.record", PlayGoalCardUI.FormatClock(Mathf.FloorToInt(maps.GetBestTime(map))))
            };

            ElementConfig elements = ElementConfig.Default;
            bossIcon.sprite = map.boss != null ? map.boss.icon : null;
            bossIcon.enabled = bossIcon.sprite != null;
            elementIcon.sprite = elements.GetElementIcon(map.element);
            elementIcon.enabled = elementIcon.sprite != null;
            accent.color = elements.GetElementColor(map.element);
        }
    }
}
