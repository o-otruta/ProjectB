using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VContainer;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.UI
{
    /// <summary>
    /// Constellation star map (Sprint 21.6: coin Upgrades merged in). Built once from <see cref="TalentTreeData"/>:
    /// round leveled stars (<c>kit_circle</c>, coins), rounded-square key stars (<c>kit_squircle</c>, Boss Shards),
    /// lines that light up in the branch colour once the parent has a level, branch titles inside the map content,
    /// a detail sheet with a single buy button and a "Bonuses" sheet listing every effect bought so far.
    /// Fog of war (<see cref="TalentTreeManager.GetVisibility"/>): only open / bought stars are drawn in full and take clicks,
    /// their locked neighbours glimmer as bright little stars (no frame, name or price, not clickable), everything else is a
    /// faint dot in the sky; links, branch titles, zoom-out and pan limits follow the revealed part, and a purchase plays a
    /// reveal wave from the bought star.
    /// Refreshes only colours and texts; no per-frame allocations. Navigation — <see cref="ConstellationPanZoom"/>.
    /// </summary>
    public class ConstellationTreeUI : MonoBehaviour
    {
        public const float NODE_SIZE = 76f;
        public const float KEY_NODE_SIZE = 78f;
        public const float ORIGIN_SIZE = 116f;
        /// <summary>Star caption size in canvas units: ≥ 12 px at 907×510 (canvas scale 0.472) and the default zoom 1.0.</summary>
        public const float LABEL_FONT_SIZE = 26f;
        public const float BADGE_FONT_SIZE = 24f;
        public const float BRANCH_TITLE_FONT_SIZE = 44f;
        public const float BRANCH_PROGRESS_FONT_SIZE = 28f;
        public const float DEFAULT_ZOOM = 1f;
        public const float MAX_ZOOM = 2f;
        /// <summary>Extra room around the outermost stars (labels) when computing the "whole map" minimum zoom.</summary>
        public const float FIT_MARGIN = 150f;
        private const float RING_WIDTH = 6f;

        // The kit faces have a 3D lip and a drop shadow below, so the visible top face sits above the sprite centre
        // (UiKitGenerator.ButtonKitSpec): kit_circle 128 px — face centre 9.1 px up; kit_squircle 88×96 — face 20..94, centre 9 px up.
        private const float CIRCLE_FACE_LIFT = 0.071f;
        private const float SQUIRCLE_FACE_LIFT = 0.094f;
        private const float DETAIL_GLYPH_INSET = 0.22f;
        private const float DETAIL_GLYPH_INSET_PIXEL = 0.18f;

        /// <summary>Vertical offset that centres an icon on the visible top face of a star of the given height.</summary>
        public static float FaceLift(bool keyShaped, float height) => height * (keyShaped ? SQUIRCLE_FACE_LIFT : CIRCLE_FACE_LIFT);
        private const float LINE_THICKNESS = 6f;
        /// <summary>Clear space between the star's text and the faded edge of its plate.</summary>
        private const float LABEL_PLATE_MARGIN = 4f;
        private const int STAR_COUNT = 160;
        /// <summary>Faint sky dot that marks a hidden star.</summary>
        private const float HIDDEN_DOT_SIZE = 12f;
        private const float HIDDEN_DOT_ALPHA = 0.5f;
        /// <summary>
        /// Glimpsed star — a distant star burning in the sky, not an icon: a small white core, a tight bright bloom
        /// and a wide faint halo, so the light falls off like a real star's (the halo takes a hint of the branch
        /// colour). Now and then one of them twinkles.
        /// </summary>
        private const float FOG_CORE_SIZE = 20f;
        private const float FOG_BLOOM_SIZE = 52f;
        private const float FOG_BLOOM_ALPHA = 0.55f;
        private const float FOG_BLOOM_TINT = 0.16f;
        private const float FOG_HALO_SIZE = 124f;
        private const float FOG_HALO_ALPHA = 0.3f;
        private const float FOG_HALO_TINT = 0.45f;
        private const float TWINKLE_MIN_INTERVAL = 0.6f;
        private const float TWINKLE_MAX_INTERVAL = 1.6f;
        private const float TWINKLE_STRENGTH = 0.45f;
        private const float TWINKLE_DURATION = 1.1f;
        /// <summary>Canvas units per second the reveal wave travels from the bought star.</summary>
        private const float REVEAL_WAVE_SPEED = 1400f;
        private const float REVEAL_MAX_DELAY = 0.8f;

        [Header("Panel")]
        [SerializeField] private GameObject panel;
        [SerializeField] private ConstellationPanZoom panZoom;
        [SerializeField] private RectTransform content;
        [SerializeField] private RectTransform starsRoot;
        [SerializeField] private RectTransform linesRoot;
        [SerializeField] private RectTransform nodesRoot;

        [Header("Sprites & Font")]
        [SerializeField] private Sprite nodeSprite;
        [SerializeField] private Sprite haloSprite;
        [SerializeField] private Sprite lineSprite;
        [SerializeField] private TMP_FontAsset font;

        [Header("Header")]
        [SerializeField] private TextMeshProUGUI shardsText;
        [SerializeField] private TextMeshProUGUI progressText;
        [SerializeField] private CurrencyLabel headerCoinsLabel;
        [SerializeField] private CurrencyLabel headerShardsLabel;
        [SerializeField] private Button bonusesButton;

        [Header("Detail Sheet")]
        [SerializeField] private GameObject detailSheet;
        [Tooltip("Star-shaped frame of the detail icon (kit_circle / kit_squircle).")]
        [SerializeField] private Image detailIcon;
        [Tooltip("White line icon inside the frame, tinted per state.")]
        [SerializeField] private Image detailGlyph;
        [SerializeField] private TextMeshProUGUI detailTitle;
        [SerializeField] private TextMeshProUGUI detailType;
        [SerializeField] private ScrollRect descriptionScrollRect;
        [SerializeField] private TextMeshProUGUI detailDescription;
        [SerializeField] private TextMeshProUGUI detailStatus;
        [SerializeField] private Button unlockButton;
        [SerializeField] private TextMeshProUGUI unlockButtonText;
        [SerializeField] private Button closeDetailButton;

        [Header("Bonuses Sheet")]
        [SerializeField] private GameObject bonusesSheet;
        [SerializeField] private Button bonusesBlocker;
        [SerializeField] private Button bonusesCloseButton;
        [SerializeField] private RectTransform bonusesContent;
        [SerializeField] private TextMeshProUGUI bonusesEmptyText;

        [Header("Controls")]
        [SerializeField] private Button zoomInButton;
        [SerializeField] private Button zoomOutButton;
        [SerializeField] private Button centerButton;
        [SerializeField] private Button backButton;

        private class NodeView
        {
            public TalentNodeData data;
            public RectTransform rect;
            public Image glow;
            public Image ring;
            public Image face;
            public Image icon;
            public TextMeshProUGUI badge;
            public TextMeshProUGUI label;
            /// <summary>Soft plate in the map colour under the badge and name: links pass behind the text, not through it.</summary>
            public Image labelPlate;
            public Image dot;
            /// <summary>Glimpsed-star group (halo + bloom + core), toggled as a whole and scaled by the twinkle.</summary>
            public RectTransform fogStar;
            public Image fogHalo;
            public Image fogBloom;
            public Image fogCore;
            public Button button;
            public TalentNodeVisibility visibility;
            public bool hasVisibility;
        }

        private class LineView
        {
            public Image image;
            public RectTransform rect;
            public TalentNodeData from;
            public TalentNodeData to;
            public NodeView fromView;
            public NodeView toView;
            public bool visible;
            public bool hasVisibility;
        }

        private class BranchLabelView
        {
            public TalentBranch branch;
            public Vector2 position;
            /// <summary>Star of the branch nearest to the title: the title shows once that star is at least glimpsed.</summary>
            public NodeView anchor;
            public TextMeshProUGUI title;
            public TextMeshProUGUI progress;
        }

        private class BonusRow
        {
            public GameObject root;
            public Image dot;
            public TextMeshProUGUI name;
            public TextMeshProUGUI value;
        }

        private readonly Dictionary<string, NodeView> nodeViews = new Dictionary<string, NodeView>();
        private readonly List<LineView> lineViews = new List<LineView>();
        private readonly List<BranchLabelView> branchLabelViews = new List<BranchLabelView>();
        private readonly List<BonusRow> bonusRows = new List<BonusRow>();
        private readonly StringBuilder textBuilder = new StringBuilder(256);
        private readonly List<NodeView> glimpseViews = new List<NodeView>();
        private float nextTwinkleTime;

        private TalentTreeManager talentTree;
        private SaveManager saveManager;
        private AudioManager audioManager;
        private MainMenuUI mainMenu;
        private bool built;
        private TalentNodeData selectedNode;
        private Action cachedLanguageChanged;
        private LayoutModeBinding layoutBinding;
        private ConstellationDetailSheetLayout detailSheetLayout;
        private bool descriptionLayoutDirty;
        private bool zoomRangeDirty = true;
        private Action cachedScreenChanged;
        private float mapExtentX = 1000f;
        private float mapExtentY = 1000f;

        public bool IsBuilt => built;
        public int NodeViewCount => nodeViews.Count;
        public int LineViewCount => lineViews.Count;
        public int BranchLabelCount => branchLabelViews.Count;
        public TalentNodeData SelectedNode => selectedNode;
        public ConstellationPanZoom PanZoom => panZoom;
        public ScrollRect DescriptionScrollRect => descriptionScrollRect;
        public bool IsOpen => panel != null && panel.activeSelf;
        public bool IsDetailOpen => detailSheet != null && detailSheet.activeSelf;
        private bool ColoredIcons => talentTree != null && talentTree.TreeData != null && talentTree.TreeData.coloredIcons;

        /// <summary>Half-extents (content units, around Origin) of the revealed part of the map.</summary>
        public Vector2 RevealedExtent => new Vector2(mapExtentX, mapExtentY);

        public TalentNodeVisibility GetDrawnVisibility(string nodeId)
        {
            return nodeViews.TryGetValue(nodeId, out NodeView view) && view.hasVisibility ? view.visibility : TalentNodeVisibility.Revealed;
        }

        public int CountDrawn(TalentNodeVisibility visibility)
        {
            int n = 0;
            foreach (var kv in nodeViews) if (kv.Value.hasVisibility && kv.Value.visibility == visibility) n++;
            return n;
        }

        public int VisibleLineCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < lineViews.Count; i++) if (lineViews[i].image.enabled) n++;
                return n;
            }
        }

        public int VisibleBranchLabelCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < branchLabelViews.Count; i++) if (branchLabelViews[i].title.enabled) n++;
                return n;
            }
        }

        public bool IsBonusesOpen => bonusesSheet != null && bonusesSheet.activeSelf;
        /// <summary>The single buy button of the detail sheet (menu FTUE points at it).</summary>
        public Button BuyButton => unlockButton;
        public TMP_Text BuyButtonLabel => unlockButtonText;
        public TMP_Text DetailTypeText => detailType;
        public TMP_Text DetailStatusText => detailStatus;
        public TMP_Text DetailDescriptionText => detailDescription;
        public TMP_Text ProgressText => progressText;
        public int ActiveBonusRowCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < bonusRows.Count; i++) if (bonusRows[i].root.activeSelf) n++;
                return n;
            }
        }

        [Inject]
        public void Construct(TalentTreeManager talentTree, SaveManager saveManager, AudioManager audioManager = null)
        {
            Unsubscribe();
            this.talentTree = talentTree;
            this.saveManager = saveManager;
            this.audioManager = audioManager;

            if (this.talentTree != null) this.talentTree.OnTreeChanged += RefreshAll;
            if (this.saveManager != null) this.saveManager.OnDataChanged += HandleDataChanged;
        }

        public void SetMainMenu(MainMenuUI menu) => mainMenu = menu;

        private void Awake()
        {
            if (detailSheet != null) detailSheet.TryGetComponent(out detailSheetLayout);
            if (descriptionScrollRect == null && detailDescription != null)
            {
                descriptionScrollRect = detailDescription.GetComponentInParent<ScrollRect>(true);
            }
            if (panZoom != null && panZoom.PointerBlocker == null && detailSheet != null)
            {
                panZoom.SetPointerBlocker(detailSheet.transform as RectTransform);
            }
            if (zoomInButton != null) zoomInButton.onClick.AddListener(() => panZoom?.ZoomIn());
            if (zoomOutButton != null) zoomOutButton.onClick.AddListener(() => panZoom?.ZoomOut());
            if (centerButton != null) centerButton.onClick.AddListener(() => panZoom?.CenterOnOrigin());
            if (closeDetailButton != null) closeDetailButton.onClick.AddListener(CloseDetail);
            if (unlockButton != null)
            {
                unlockButton.onClick.AddListener(() => TryBuySelected());
                if (unlockButton.TryGetComponent(out ThemedButton unlockThemed)) unlockThemed.SetSound(ButtonSound.None);
            }
            if (bonusesButton != null) bonusesButton.onClick.AddListener(ToggleBonuses);
            if (bonusesBlocker != null) bonusesBlocker.onClick.AddListener(HideBonuses);
            if (bonusesCloseButton != null) bonusesCloseButton.onClick.AddListener(HideBonuses);
            if (backButton != null) backButton.onClick.AddListener(HandleBack);
        }

        private void OnEnable()
        {
            cachedLanguageChanged ??= RefreshAll;
            LocalizationService.Current.LanguageChanged -= cachedLanguageChanged;
            LocalizationService.Current.LanguageChanged += cachedLanguageChanged;

            cachedScreenChanged ??= HandleScreenChanged;
            layoutBinding ??= new LayoutModeBinding(null, cachedScreenChanged);
            if (layoutBinding.Enable())
            {
                HandleScreenChanged();
            }
        }

        private void OnDisable()
        {
            if (cachedLanguageChanged != null)
            {
                LocalizationService.Current.LanguageChanged -= cachedLanguageChanged;
            }
            layoutBinding?.Disable();
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }

        private void Unsubscribe()
        {
            if (talentTree != null) talentTree.OnTreeChanged -= RefreshAll;
            if (saveManager != null) saveManager.OnDataChanged -= HandleDataChanged;
        }

        private void HandleDataChanged()
        {
            RefreshHeader();
            // Coins / shards changed: affordability of the selected star may have changed too.
            if (selectedNode != null) RefreshDetail();
        }

        public void Show()
        {
            if (panel != null) panel.SetActive(true);
            EnsureBuilt();
            CloseDetail();
            HideBonuses();
            UpdateZoomRange();
            RefreshAll();
            panZoom?.ResetView();
            if (mainMenu == null)
            {
                UiFocusHelper.SetFirstSelected(backButton != null ? (Selectable)backButton : centerButton);
            }
        }

        public void Hide()
        {
            HideBonuses();
            if (panel != null) panel.SetActive(false);
        }

        public Selectable GetFirstSelectable()
        {
            if (centerButton != null && centerButton.gameObject.activeInHierarchy && centerButton.interactable)
            {
                return centerButton;
            }
            return UiFocusHelper.FindFirstInteractable(panel != null ? panel.transform : transform);
        }

        /// <summary>Back / Esc: closes the Bonuses sheet, then the detail sheet, then the screen.</summary>
        public void HandleBack()
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            if (IsBonusesOpen)
            {
                HideBonuses();
                return;
            }
            if (mainMenu != null) mainMenu.OnPlayClicked();
            else Hide();
        }

        public void EnsureBuilt()
        {
            if (built || talentTree == null || talentTree.TreeData == null || nodesRoot == null) return;
            built = true;

            float size = talentTree.TreeData.canvasSize;
            if (content != null) content.sizeDelta = new Vector2(size, size);

            BuildStars(size);

            IReadOnlyList<TalentNodeData> ordered = talentTree.OrderedNodes;
            for (int i = 0; i < ordered.Count; i++)
            {
                TalentNodeData node = ordered[i];
                if (node.prerequisiteIds == null) continue;
                for (int p = 0; p < node.prerequisiteIds.Count; p++)
                {
                    TalentNodeData parent = talentTree.GetNode(node.prerequisiteIds[p]);
                    if (parent != null) CreateLine(parent, node);
                }
            }

            BuildBranchLabels();

            for (int i = 0; i < ordered.Count; i++)
            {
                CreateNode(ordered[i]);
            }

            for (int i = 0; i < lineViews.Count; i++)
            {
                LineView line = lineViews[i];
                nodeViews.TryGetValue(line.from.id, out line.fromView);
                nodeViews.TryGetValue(line.to.id, out line.toView);
            }
            for (int i = 0; i < branchLabelViews.Count; i++)
            {
                BranchLabelView label = branchLabelViews[i];
                float best = float.MaxValue;
                foreach (var kv in nodeViews)
                {
                    TalentNodeData node = kv.Value.data;
                    if (node.IsOrigin || node.branch != label.branch) continue;
                    float d = (node.position - label.position).sqrMagnitude;
                    if (d < best) { best = d; label.anchor = kv.Value; }
                }
            }
            zoomRangeDirty = true;
        }

        private void BuildStars(float size)
        {
            if (starsRoot == null) return;
            var rng = new System.Random(1337);
            float half = size * 0.5f;
            Color starColor = UiTheme.Current.textPrimary;
            for (int i = 0; i < STAR_COUNT; i++)
            {
                var go = new GameObject("Star", typeof(RectTransform), typeof(Image));
                var rt = (RectTransform)go.transform;
                rt.SetParent(starsRoot, false);
                float s = 3f + (float)rng.NextDouble() * 6f;
                rt.sizeDelta = new Vector2(s, s);
                rt.anchoredPosition = new Vector2((float)(rng.NextDouble() * 2 - 1) * half, (float)(rng.NextDouble() * 2 - 1) * half);
                var img = go.GetComponent<Image>();
                img.sprite = haloSprite != null ? haloSprite : nodeSprite;
                img.raycastTarget = false;
                img.color = UiTheme.WithAlpha(starColor, 0.2f + (float)rng.NextDouble() * 0.5f);
            }
        }

        private void CreateLine(TalentNodeData from, TalentNodeData to)
        {
            if (linesRoot == null) return;
            var go = new GameObject($"Line_{from.id}_{to.id}", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(linesRoot, false);
            Vector2 a = from.position;
            Vector2 b = to.position;
            Vector2 d = b - a;
            // Pivot on an end so the reveal can grow the link out of the star it starts from.
            rt.pivot = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(d.magnitude, LINE_THICKNESS);
            rt.anchoredPosition = a;
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            var img = go.GetComponent<Image>();
            img.sprite = lineSprite;
            img.raycastTarget = false;
            lineViews.Add(new LineView { image = img, rect = rt, from = from, to = to });
        }

        private void BuildBranchLabels()
        {
            List<TalentBranchLabel> labels = talentTree.TreeData.branchLabels;
            if (labels == null || nodesRoot == null) return;
            RectTransform parent = linesRoot != null ? linesRoot : nodesRoot;
            for (int i = 0; i < labels.Count; i++)
            {
                TalentBranchLabel label = labels[i];
                var go = new GameObject($"Branch_{label.branch}", typeof(RectTransform));
                var rt = (RectTransform)go.transform;
                rt.SetParent(parent, false);
                rt.anchoredPosition = label.position;
                rt.sizeDelta = new Vector2(520f, 100f);

                var view = new BranchLabelView { branch = label.branch, position = label.position };
                view.title = CreateText("Title", rt, new Vector2(0f, 20f), new Vector2(520f, 56f),
                    UiTextStyle.H1, BRANCH_TITLE_FONT_SIZE, TextAlignmentOptions.Center);
                view.title.color = UiTheme.Current.GetBranchColor(label.branch);
                view.progress = CreateText("Progress", rt, new Vector2(0f, -26f), new Vector2(520f, 36f),
                    UiTextStyle.Caption, BRANCH_PROGRESS_FONT_SIZE, TextAlignmentOptions.Center);
                view.progress.color = UiTheme.Current.textSecondary;
                branchLabelViews.Add(view);
            }
        }

        private void CreateNode(TalentNodeData node)
        {
            UiTheme theme = UiTheme.Current;
            float size = node.IsOrigin ? ORIGIN_SIZE : (node.IsKeyShaped ? KEY_NODE_SIZE : NODE_SIZE);
            Sprite shape = node.IsKeyShaped ? theme.squircleSprite : theme.circleSprite;
            if (shape == null) shape = nodeSprite;

            var root = new GameObject($"Node_{node.id}", typeof(RectTransform));
            var rt = (RectTransform)root.transform;
            rt.SetParent(nodesRoot, false);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = node.position;

            var view = new NodeView { data = node, rect = rt };

            if (theme.softPlateSprite != null)
            {
                view.labelPlate = CreateImage("LabelPlate", rt, 0f, theme.softPlateSprite, false);
                view.labelPlate.type = Image.Type.Sliced;
                view.labelPlate.color = MapBackgroundColor(theme);
                view.labelPlate.enabled = false;
            }

            view.dot = CreateImage("HiddenDot", rt, HIDDEN_DOT_SIZE, haloSprite != null ? haloSprite : nodeSprite, false);
            view.dot.color = UiTheme.WithAlpha(theme.textPrimary, HIDDEN_DOT_ALPHA);
            view.dot.enabled = false;
            var fog = new GameObject("FogStar", typeof(RectTransform));
            view.fogStar = (RectTransform)fog.transform;
            view.fogStar.SetParent(rt, false);
            view.fogStar.sizeDelta = new Vector2(FOG_HALO_SIZE, FOG_HALO_SIZE);
            Sprite fogLight = haloSprite != null ? haloSprite : theme.glowSprite;
            view.fogHalo = CreateImage("Halo", view.fogStar, FOG_HALO_SIZE, theme.glowSprite != null ? theme.glowSprite : haloSprite, false);
            view.fogBloom = CreateImage("Bloom", view.fogStar, FOG_BLOOM_SIZE, fogLight, false);
            view.fogCore = CreateImage("Core", view.fogStar, FOG_CORE_SIZE, fogLight, false);
            fog.SetActive(false);
            view.glow = CreateImage("Glow", rt, size * 2f, theme.glowSprite != null ? theme.glowSprite : haloSprite, false);
            view.ring = CreateImage("Ring", rt, size + RING_WIDTH * 2f, shape, true);
            view.face = CreateImage("Face", rt, size, shape, false);
            view.face.material = theme.GetSurfaceMaterial(shape);

            // Pixel icons carry their own outline and read smaller than stroke icons at the same box size.
            float iconScale = ColoredIcons ? 0.64f : (node.IsOrigin ? 0.56f : 0.54f);
            view.icon = CreateImage("Icon", rt, size * iconScale, node.icon, false);
            view.icon.preserveAspect = true;
            view.icon.rectTransform.anchoredPosition = new Vector2(0f, FaceLift(node.IsKeyShaped, size));
            view.icon.enabled = node.icon != null;

            float below = -size * 0.5f - RING_WIDTH;
            if (!node.IsOrigin)
            {
                view.badge = CreateText("Badge", rt, new Vector2(0f, below - 16f), new Vector2(200f, 32f),
                    UiTextStyle.Number, BADGE_FONT_SIZE, TextAlignmentOptions.Center);
                below -= 32f;
            }
            view.label = CreateText("Label", rt, new Vector2(0f, below - 2f), new Vector2(node.IsOrigin ? 260f : 196f, 70f),
                UiTextStyle.Caption, node.IsOrigin ? LABEL_FONT_SIZE + 6f : LABEL_FONT_SIZE, TextAlignmentOptions.Top);
            view.label.rectTransform.pivot = new Vector2(0.5f, 1f);
            view.label.textWrappingMode = TextWrappingModes.Normal;
            view.label.overflowMode = TextOverflowModes.Overflow;
            view.label.lineSpacing = -12f;

            var button = root.AddComponent<Button>();
            button.targetGraphic = view.ring;
            button.transition = Selectable.Transition.None;
            TalentNodeData captured = node;
            button.onClick.AddListener(() => SelectNode(captured));
            view.button = button;

            nodeViews[node.id] = view;
        }

        /// <summary>Colour of the map viewport behind the stars, so label plates blend into it.</summary>
        private Color MapBackgroundColor(UiTheme theme)
        {
            Graphic viewport = content != null && content.parent != null ? content.parent.GetComponent<Graphic>() : null;
            Color color = viewport != null ? viewport.color : theme.background;
            color.a = 1f;
            return color;
        }

        /// <summary>
        /// Fits the plate around the badge and the (wrapped) name below the star. The plate's fade
        /// (<see cref="UiTheme.softPlateSprite"/>) starts past the text, so links stop short of the glyphs.
        /// </summary>
        private static void FitLabelPlate(NodeView view)
        {
            if (view.labelPlate == null) return;
            RectTransform labelRect = view.label.rectTransform;
            Vector2 labelSize = view.label.GetPreferredValues(view.label.text, labelRect.sizeDelta.x, 0f);
            float width = Mathf.Min(labelSize.x, labelRect.sizeDelta.x);
            float top = labelRect.anchoredPosition.y;
            if (view.badge != null)
            {
                RectTransform badgeRect = view.badge.rectTransform;
                width = Mathf.Max(width, Mathf.Min(view.badge.GetPreferredValues(view.badge.text).x, badgeRect.sizeDelta.x));
                top = badgeRect.anchoredPosition.y + view.badge.fontSize * 0.5f;
            }
            float bottom = labelRect.anchoredPosition.y - labelSize.y;
            Sprite sprite = view.labelPlate.sprite;
            float fade = sprite != null ? sprite.border.x : 0f;
            float pad = fade + LABEL_PLATE_MARGIN;
            RectTransform plate = view.labelPlate.rectTransform;
            plate.anchoredPosition = new Vector2(0f, (top + bottom) * 0.5f);
            plate.sizeDelta = new Vector2(width + pad * 2f, top - bottom + pad * 2f);
        }

        private static Image CreateImage(string name, RectTransform parent, float size, Sprite sprite, bool raycast)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = new Vector2(size, size);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = raycast;
            return img;
        }

        private TextMeshProUGUI CreateText(string name, RectTransform parent, Vector2 pos, Vector2 size,
            UiTextStyle style, float fontSize, TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            UiTheme theme = UiTheme.Current;
            TMP_FontAsset styleFont = theme.GetFont(style);
            tmp.font = styleFont != null ? styleFont : font;
            // Text on the map is flat (no outlines anywhere — AGENTS.md §4); titles keep the hard Title shadow.
            Material mat = style == UiTextStyle.H1 ? theme.GetMaterial(style) : null;
            if (mat != null && styleFont != null) tmp.fontSharedMaterial = mat;
            tmp.fontSize = fontSize;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            if (theme.iconSpriteAsset != null) tmp.spriteAsset = theme.iconSpriteAsset;
            return tmp;
        }

        public void RefreshAll()
        {
            RefreshHeader();
            if (!built || talentTree == null) return;

            UiTheme theme = UiTheme.Current;
            // Reveal wave only while the map is on screen; changes made while it is closed just update the snapshot.
            bool animate = Application.isPlaying && IsOpen && isActiveAndEnabled;
            Vector2 waveOrigin = selectedNode != null ? selectedNode.position : Vector2.zero;
            glimpseViews.Clear();
            foreach (var kv in nodeViews)
            {
                NodeView view = kv.Value;
                TalentNodeVisibility visibility = talentTree.GetVisibility(view.data);
                if (animate && view.hasVisibility && visibility > view.visibility)
                {
                    PlayNodeReveal(view, view.visibility, waveOrigin);
                }
                view.visibility = visibility;
                view.hasVisibility = true;
                if (visibility == TalentNodeVisibility.Glimpse) glimpseViews.Add(view);
                RefreshNode(view, theme);
            }

            Color dimLine = UiTheme.WithAlpha(theme.outline, 0.35f);
            Color fogLine = UiTheme.WithAlpha(theme.outline, 0.2f);
            for (int i = 0; i < lineViews.Count; i++)
            {
                LineView line = lineViews[i];
                TalentNodeVisibility a = line.fromView != null ? line.fromView.visibility : TalentNodeVisibility.Revealed;
                TalentNodeVisibility b = line.toView != null ? line.toView.visibility : TalentNodeVisibility.Revealed;
                bool visible = TalentTreeManager.IsLinkVisible(a, b);
                if (line.image.enabled != visible) line.image.enabled = visible;
                if (visible)
                {
                    bool lit = line.from.IsOrigin || talentTree.GetLevel(line.from) > 0;
                    bool fog = a != TalentNodeVisibility.Revealed || b != TalentNodeVisibility.Revealed;
                    line.image.color = lit ? UiTheme.WithAlpha(theme.GetBranchColor(line.to.branch), 0.9f) : fog ? fogLine : dimLine;
                    if (animate && line.hasVisibility && !line.visible) PlayLineReveal(line, waveOrigin);
                }
                line.visible = visible;
                line.hasVisibility = true;
            }

            for (int i = 0; i < branchLabelViews.Count; i++)
            {
                BranchLabelView view = branchLabelViews[i];
                bool shown = view.anchor == null || view.anchor.visibility != TalentNodeVisibility.Hidden;
                if (view.title.enabled != shown) view.title.enabled = shown;
                if (view.progress.enabled != shown) view.progress.enabled = shown;
                if (!shown) continue;
                talentTree.GetBranchProgress(view.branch, out int bought, out _);
                view.title.text = Loc.Get(BranchKey(view.branch), view.branch.ToString());
                // No totals: the size of the map is part of what the player discovers.
                view.progress.text = Loc.Format("ui.constellation.branch_progress", bought);
            }

            UpdateRevealedExtents();

            if (selectedNode != null) RefreshDetail();
            if (IsBonusesOpen) RefreshBonuses();
        }

        private void RefreshNode(NodeView view, UiTheme theme)
        {
            TalentNodeData node = view.data;
            bool selected = selectedNode == node;
            TalentNodeVisibility visibility = view.hasVisibility ? view.visibility : TalentNodeVisibility.Revealed;
            bool hidden = visibility == TalentNodeVisibility.Hidden;
            bool glimpse = visibility == TalentNodeVisibility.Glimpse;
            bool revealed = visibility == TalentNodeVisibility.Revealed;

            view.dot.enabled = hidden;
            if (view.fogStar.gameObject.activeSelf != glimpse) view.fogStar.gameObject.SetActive(glimpse);
            view.ring.enabled = revealed;
            view.face.enabled = revealed;
            view.glow.enabled = revealed;
            view.label.enabled = revealed;
            if (view.badge != null) view.badge.enabled = revealed;
            if (view.labelPlate != null) view.labelPlate.enabled = revealed;
            // Only revealed stars take clicks: the ring is the star's only raycast target and is off otherwise.
            if (view.button != null) view.button.interactable = revealed;
            if (!revealed)
            {
                view.icon.enabled = false;
                if (hidden)
                {
                    view.dot.color = UiTheme.WithAlpha(theme.textPrimary, HIDDEN_DOT_ALPHA);
                    view.dot.rectTransform.sizeDelta = Vector2.one * HIDDEN_DOT_SIZE;
                }
                else
                {
                    // A distant star at the edge of the fog: no frame, name, price or icon.
                    Color fogTint = theme.GetBranchColor(node.branch);
                    view.fogCore.color = theme.white;
                    view.fogBloom.color = UiTheme.WithAlpha(Color.Lerp(theme.white, fogTint, FOG_BLOOM_TINT), FOG_BLOOM_ALPHA);
                    view.fogHalo.color = UiTheme.WithAlpha(Color.Lerp(theme.white, fogTint, FOG_HALO_TINT), FOG_HALO_ALPHA);
                }
                return;
            }

            view.icon.sprite = node.icon;
            view.icon.enabled = node.icon != null;
            view.label.text = Loc.Name(node);

            if (node.IsOrigin)
            {
                view.ring.color = selected ? theme.focusRing : theme.white;
                view.face.color = theme.white;
                view.icon.color = ColoredIcons ? theme.white : theme.textDark;
                view.glow.color = UiTheme.WithAlpha(theme.white, 0.35f);
                view.label.color = theme.textPrimary;
                FitLabelPlate(view);
                return;
            }

            Color branch = theme.GetBranchColor(node.branch);
            TalentNodeState state = talentTree.GetState(node);
            int level = talentTree.GetLevel(node);
            bool locked = state == TalentNodeState.Locked;

            Color ring = locked ? UiTheme.WithAlpha(theme.outline, 0.6f) : branch;
            if (selected) ring = theme.white;
            view.ring.color = ring;

            switch (state)
            {
                case TalentNodeState.Maxed:
                    view.face.color = branch;
                    view.icon.color = theme.textDark;
                    view.glow.color = UiTheme.WithAlpha(branch, 0.45f);
                    break;
                case TalentNodeState.Partial:
                    view.face.color = UiTheme.Shade(branch, 0.42f);
                    view.icon.color = branch;
                    view.glow.color = UiTheme.WithAlpha(branch, 0.32f);
                    break;
                case TalentNodeState.Available:
                    view.face.color = theme.surfaceSunken;
                    view.icon.color = branch;
                    view.glow.color = UiTheme.WithAlpha(branch, 0f);
                    break;
                default:
                    view.face.color = theme.surfaceSunken;
                    view.icon.color = theme.textDisabled;
                    view.glow.color = UiTheme.WithAlpha(branch, 0f);
                    break;
            }

            // Full-colour pixel icons keep their own colours; the branch shows in the ring, face and badge.
            if (ColoredIcons) view.icon.color = locked ? theme.textDisabled : theme.white;

            // Locked stars at ~60 % opacity (mockup).
            float alpha = locked ? 0.6f : 1f;
            view.face.color = UiTheme.WithAlpha(view.face.color, alpha);
            view.ring.color = UiTheme.WithAlpha(view.ring.color, view.ring.color.a * alpha);
            view.icon.color = UiTheme.WithAlpha(view.icon.color, alpha);

            if (view.badge != null)
            {
                if (node.IsKeyShaped)
                {
                    view.badge.text = level > 0 ? "<sprite name=\"check\">" : BuildShardBadge(node.shardCost);
                    view.badge.color = level > 0 ? branch : theme.shard;
                }
                else
                {
                    view.badge.text = level >= node.MaxLevel
                        ? Loc.Get("ui.constellation.max", "MAX")
                        : BuildLevelBadge(level, node.MaxLevel);
                    view.badge.color = level > 0 ? branch : theme.textSecondary;
                }
                view.badge.alpha = alpha;
            }

            view.label.color = locked ? theme.textDisabled : theme.textPrimary;
            FitLabelPlate(view);
        }

        private string BuildShardBadge(int cost)
        {
            textBuilder.Clear();
            textBuilder.Append("<sprite name=\"shard\">").Append(cost);
            return textBuilder.ToString();
        }

        private string BuildLevelBadge(int level, int max)
        {
            textBuilder.Clear();
            textBuilder.Append(level).Append('/').Append(max);
            return textBuilder.ToString();
        }

        private void RefreshHeader()
        {
            if (shardsText != null) shardsText.text = string.Empty;
            if (progressText != null && talentTree != null)
            {
                progressText.text = Loc.Format("ui.constellation.levels_bought", talentTree.TotalLevelsBought);
            }
            if (headerCoinsLabel != null && saveManager?.Data != null)
            {
                headerCoinsLabel.SetValue(saveManager.Data.coins, animate: isActiveAndEnabled);
            }
            if (headerShardsLabel != null && talentTree != null)
            {
                headerShardsLabel.SetValue(talentTree.BossShards, animate: isActiveAndEnabled);
            }
        }

        private void LateUpdate()
        {
            if (zoomRangeDirty && IsOpen) UpdateZoomRange();
            UpdateBonusesButtonVisibility();
            UpdateTwinkle();
            if (!descriptionLayoutDirty) return;
            descriptionLayoutDirty = false;
            if (IsDetailOpen) RebuildDescriptionScrollLayout(resetToTop: false);
        }

        /// <summary>
        /// Every 0.6–1.6 s one random glimpsed star swells and fades back (a scale punch of its halo + core) — only while
        /// the map is open, so the canvas is not touched every frame when nothing twinkles.
        /// </summary>
        private void UpdateTwinkle()
        {
            if (glimpseViews.Count == 0 || !IsOpen || !Application.isPlaying) return;
            float now = Time.unscaledTime;
            if (now < nextTwinkleTime) return;
            nextTwinkleTime = now + UnityEngine.Random.Range(TWINKLE_MIN_INTERVAL, TWINKLE_MAX_INTERVAL);
            NodeView view = glimpseViews[UnityEngine.Random.Range(0, glimpseViews.Count)];
            UiTween.Punch(view.fogStar, TWINKLE_STRENGTH, TWINKLE_DURATION);
        }

        /// <summary>Portrait: the floating Bonuses button sits over the bottom detail sheet, so it hides while a star is open.</summary>
        private void UpdateBonusesButtonVisibility()
        {
            if (bonusesButton == null) return;
            LayoutModeService service = layoutBinding?.Service;
            bool portrait = service != null ? !service.IsLandscape : Screen.height > Screen.width;
            bool visible = !(portrait && IsDetailOpen);
            if (bonusesButton.gameObject.activeSelf != visible) bonusesButton.gameObject.SetActive(visible);
        }

        private void HandleScreenChanged()
        {
            zoomRangeDirty = true;
            if (IsDetailOpen) descriptionLayoutDirty = true;
        }

        /// <summary>Minimum zoom shows the whole map (around Origin); the default is <see cref="DEFAULT_ZOOM"/>.</summary>
        public void UpdateZoomRange()
        {
            if (panZoom == null || panZoom.Viewport == null || !built) return;
            Vector2 view = panZoom.Viewport.rect.size;
            if (view.x < 1f || view.y < 1f) return;
            zoomRangeDirty = false;
            float fit = ComputeFitZoom(view, mapExtentX, mapExtentY, FIT_MARGIN);
            panZoom.SetZoomRange(Mathf.Min(fit, DEFAULT_ZOOM), MAX_ZOOM, DEFAULT_ZOOM);
            panZoom.SetPanBounds(ComputePanBounds(view, mapExtentX, mapExtentY, FIT_MARGIN));
        }

        /// <summary>
        /// Pan limits of the revealed map: its extent plus the margin, plus one viewport so any revealed star can still be
        /// brought next to the detail sheet (portrait: upper part, landscape: left of the drawer).
        /// </summary>
        public static Vector2 ComputePanBounds(Vector2 viewportSize, float extentX, float extentY, float margin)
        {
            return new Vector2(2f * (extentX + margin) + viewportSize.x, 2f * (extentY + margin) + viewportSize.y);
        }

        /// <summary>Half-extents of every star that is at least glimpsed, and of the branch titles on show.</summary>
        private void UpdateRevealedExtents()
        {
            float ex = 0f;
            float ey = 0f;
            foreach (var kv in nodeViews)
            {
                NodeView view = kv.Value;
                if (view.visibility == TalentNodeVisibility.Hidden) continue;
                ex = Mathf.Max(ex, Mathf.Abs(view.data.position.x));
                ey = Mathf.Max(ey, Mathf.Abs(view.data.position.y));
            }
            for (int i = 0; i < branchLabelViews.Count; i++)
            {
                BranchLabelView label = branchLabelViews[i];
                if (!label.title.enabled) continue;
                ex = Mathf.Max(ex, Mathf.Abs(label.position.x));
                ey = Mathf.Max(ey, Mathf.Abs(label.position.y));
            }
            if (Mathf.Abs(ex - mapExtentX) < 0.5f && Mathf.Abs(ey - mapExtentY) < 0.5f) return;
            mapExtentX = ex;
            mapExtentY = ey;
            zoomRangeDirty = true;
        }

        private static float RevealDelay(Vector2 waveOrigin, Vector2 point)
        {
            return Mathf.Min(REVEAL_MAX_DELAY, Vector2.Distance(waveOrigin, point) / REVEAL_WAVE_SPEED);
        }

        /// <summary>Star pops in after the wave reaches it: from nothing out of the fog, from 70 % out of a glimpsed star.</summary>
        private static void PlayNodeReveal(NodeView view, TalentNodeVisibility previous, Vector2 waveOrigin)
        {
            Vector3 start = previous == TalentNodeVisibility.Hidden ? Vector3.zero : Vector3.one * 0.7f;
            UiTween.Scale(view.rect, start, Vector3.one, 0.42f, RevealDelay(waveOrigin, view.data.position) + 0.12f, UiEase.OutBack);
        }

        /// <summary>Link grows out of its end nearer to the bought star.</summary>
        private static void PlayLineReveal(LineView line, Vector2 waveOrigin)
        {
            Vector2 a = line.from.position;
            Vector2 b = line.to.position;
            bool fromStart = (a - waveOrigin).sqrMagnitude <= (b - waveOrigin).sqrMagnitude;
            line.rect.pivot = new Vector2(fromStart ? 0f : 1f, 0.5f);
            line.rect.anchoredPosition = fromStart ? a : b;
            UiTween.Scale(line.rect, new Vector3(0f, 1f, 1f), Vector3.one, 0.3f, RevealDelay(waveOrigin, fromStart ? a : b), UiEase.OutCubic);
        }

        /// <summary>Zoom at which a map with the given half-extents around the centre fits the viewport.</summary>
        public static float ComputeFitZoom(Vector2 viewportSize, float extentX, float extentY, float margin)
        {
            float zx = viewportSize.x * 0.5f / Mathf.Max(1f, extentX + margin);
            float zy = viewportSize.y * 0.5f / Mathf.Max(1f, extentY + margin);
            return Mathf.Min(zx, zy);
        }

        public void SelectNode(TalentNodeData node)
        {
            SelectNodeInternal(node, playSound: true);
        }

        public void FocusNode(string nodeId, bool playSound = false)
        {
            EnsureBuilt();
            TalentNodeData node = talentTree != null ? talentTree.GetNode(nodeId) : null;
            if (node != null)
            {
                SelectNodeInternal(node, playSound);
            }
        }

        private void SelectNodeInternal(TalentNodeData node, bool playSound)
        {
            // Stars in the fog have no card: nothing on the map or outside it opens them.
            if (node == null || talentTree == null || talentTree.GetVisibility(node) != TalentNodeVisibility.Revealed) return;
            if (playSound) audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            HideBonuses();
            bool wasOpen = IsDetailOpen;
            bool nodeChanged = selectedNode != node;
            selectedNode = node;
            if (detailSheet != null) detailSheet.SetActive(true);

            if (panZoom != null && panZoom.Viewport != null)
            {
                // Portrait: keep node above the bottom detail sheet. Landscape: shift left of the right-side drawer.
                Rect vr = panZoom.Viewport.rect;
                Vector2 offset = vr.width > vr.height
                    ? new Vector2(-vr.width * 0.16f, 0f)
                    : new Vector2(0f, vr.height * 0.2f);
                panZoom.FocusOn(node.position, offset);
            }

            RefreshAll();
            if (nodeChanged || !wasOpen) ResetDescriptionScroll();
        }

        public void CloseDetail()
        {
            TalentNodeData previous = selectedNode;
            selectedNode = null;
            if (detailSheet != null) detailSheet.SetActive(false);
            if (previous != null && nodeViews.TryGetValue(previous.id, out NodeView view) && talentTree != null)
            {
                RefreshNode(view, UiTheme.Current);
            }
        }

        private void RefreshDetail()
        {
            TalentNodeData node = selectedNode;
            if (node == null || talentTree == null) return;

            UiTheme theme = UiTheme.Current;
            Color branch = theme.GetBranchColor(node.branch);
            TalentNodeState state = talentTree.GetState(node);
            int level = talentTree.GetLevel(node);

            if (detailIcon != null)
            {
                Sprite shape = node.IsKeyShaped ? theme.squircleSprite : theme.circleSprite;
                if (shape != null) detailIcon.sprite = shape;
                detailIcon.enabled = true;
                detailIcon.color = state == TalentNodeState.Maxed || node.IsOrigin ? branch : UiTheme.Shade(branch, 0.42f);
            }
            if (detailGlyph != null)
            {
                detailGlyph.sprite = node.icon;
                detailGlyph.enabled = node.icon != null;
                detailGlyph.color = ColoredIcons ? theme.white
                    : state == TalentNodeState.Maxed || node.IsOrigin ? theme.textDark : branch;
                PlaceDetailGlyph(node.IsKeyShaped, ColoredIcons ? DETAIL_GLYPH_INSET_PIXEL : DETAIL_GLYPH_INSET);
            }
            if (detailTitle != null) detailTitle.text = Loc.Name(node);
            if (detailType != null) detailType.text = BuildTypeLine(node, level, branch);
            if (detailDescription != null)
            {
                detailDescription.text = BuildDescription(node, level, branch, theme);
                RebuildDescriptionScrollLayout(resetToTop: false);
            }
            if (detailStatus != null)
            {
                detailStatus.text = state == TalentNodeState.Locked ? BuildNeedParentLine(node) : string.Empty;
                detailStatus.color = theme.textSecondary;
            }

            RefreshBuyButton(node, state);
        }

        private void PlaceDetailGlyph(bool keyShaped, float inset)
        {
            float lift = keyShaped ? SQUIRCLE_FACE_LIFT : CIRCLE_FACE_LIFT;
            RectTransform glyphRect = detailGlyph.rectTransform;
            glyphRect.anchorMin = new Vector2(inset, inset + lift);
            glyphRect.anchorMax = new Vector2(1f - inset, 1f - inset + lift);
            glyphRect.anchoredPosition = Vector2.zero;
            glyphRect.sizeDelta = Vector2.zero;
        }

        private void RefreshBuyButton(TalentNodeData node, TalentNodeState state)
        {
            if (unlockButton == null) return;
            bool show = !node.IsOrigin;
            unlockButton.gameObject.SetActive(show);
            if (!show) return;

            ThemedButton themed = unlockButton.GetComponent<ThemedButton>();
            string text;
            bool interactable;
            ButtonStyle style;
            if (state == TalentNodeState.Maxed)
            {
                text = node.IsKeyShaped
                    ? Loc.Get("ui.constellation.opened", "Unlocked")
                    : Loc.Get("ui.constellation.max", "MAX");
                interactable = false;
                style = ButtonStyle.Secondary;
            }
            else
            {
                talentTree.GetNextCost(node.id, out TalentCurrency currency, out int amount);
                string sprite = currency == TalentCurrency.Shards ? "<sprite name=\"shard\">" : "<sprite name=\"coin\">";
                TalentUnlockResult can = talentTree.CanBuy(node.id);
                bool affordable = can == TalentUnlockResult.Success;
                bool short_ = can == TalentUnlockResult.NotEnoughCoins || can == TalentUnlockResult.NotEnoughShards;
                if (affordable)
                {
                    string key = node.IsKeyShaped ? "ui.constellation.open_for" : "ui.constellation.buy_for";
                    text = Loc.Format(key, sprite + amount);
                    interactable = true;
                    style = ButtonStyle.Success;
                }
                else
                {
                    text = short_ || state != TalentNodeState.Locked
                        ? Loc.Format("ui.constellation.need", sprite + amount)
                        : Loc.Format(node.IsKeyShaped ? "ui.constellation.open_for" : "ui.constellation.buy_for", sprite + amount);
                    interactable = false;
                    style = ButtonStyle.Secondary;
                }
            }

            if (themed != null && themed.Style != style) themed.SetStyle(style);
            unlockButton.interactable = interactable;
            if (unlockButtonText != null) unlockButtonText.text = text;
        }

        private string BuildTypeLine(TalentNodeData node, int level, Color branch)
        {
            if (node.IsOrigin) return Loc.Get("ui.constellation.type_origin", "Origin");
            textBuilder.Clear();
            textBuilder.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(branch)).Append('>')
                .Append(Loc.Get(BranchKey(node.branch), node.branch.ToString())).Append("</color>  ·  ");
            if (node.IsLeveled)
            {
                textBuilder.Append(Loc.Format("ui.constellation.type_leveled", level, node.MaxLevel));
            }
            else
            {
                textBuilder.Append(Loc.Get("ui.constellation.type_key", "Key upgrade · bought once"));
            }
            return textBuilder.ToString();
        }

        private string BuildDescription(TalentNodeData node, int level, Color branch, UiTheme theme)
        {
            if (node.IsOrigin) return Loc.Get("ui.constellation.origin_desc", "The centre of the map.");

            string desc = Loc.Desc(node);
            string secondary = ColorUtility.ToHtmlStringRGB(theme.textSecondary);
            string accent = ColorUtility.ToHtmlStringRGB(branch);
            textBuilder.Clear();
            textBuilder.Append(desc).Append("\n\n");

            if (node.IsLeveled)
            {
                textBuilder.Append("<color=#").Append(secondary).Append('>').Append(Loc.Get("ui.constellation.now", "Now")).Append(":</color>  ")
                    .Append(level > 0 ? FormatValue(node, level) : "—");
                if (level < node.MaxLevel)
                {
                    textBuilder.Append("\n<color=#").Append(accent).Append('>').Append(Loc.Get("ui.constellation.next", "Next level")).Append(":</color>  ")
                        .Append(FormatValue(node, level + 1));
                }
            }
            else
            {
                bool owned = level > 0;
                textBuilder.Append("<color=#").Append(secondary).Append('>').Append(Loc.Get("ui.constellation.now", "Now")).Append(":</color>  ")
                    .Append(owned ? Loc.Get("ui.constellation.opened", "Unlocked") : Loc.Get("ui.constellation.not_opened", "Locked"));
                if (!owned)
                {
                    textBuilder.Append("\n<color=#").Append(accent).Append('>').Append(Loc.Get("ui.constellation.after", "After purchase")).Append(":</color>  ")
                        .Append(Loc.Get("ui.constellation.opened", "Unlocked"));
                }
            }
            return textBuilder.ToString();
        }

        private string BuildNeedParentLine(TalentNodeData node)
        {
            textBuilder.Clear();
            string or = Loc.Get("ui.constellation.or", " or ");
            int count = 0;
            if (node.prerequisiteIds != null)
            {
                for (int i = 0; i < node.prerequisiteIds.Count; i++)
                {
                    TalentNodeData parent = talentTree.GetNode(node.prerequisiteIds[i]);
                    // Only stars the player can see are named.
                    if (parent == null || talentTree.GetVisibility(parent) != TalentNodeVisibility.Revealed) continue;
                    if (count++ > 0) textBuilder.Append(or);
                    textBuilder.Append(Loc.Format("ui.constellation.quoted", Loc.Name(parent)));
                }
            }
            return count > 0 ? Loc.Format("ui.constellation.need_parent", textBuilder.ToString()) : string.Empty;
        }

        /// <summary>
        /// "+20% damage"-style value line of a star at the given level (key <c>talent.&lt;id&gt;.value</c>). A star with a
        /// second effect fills {1} with it ("+2 h, +40% income").
        /// </summary>
        public static string FormatValue(TalentNodeData node, int level)
        {
            if (node == null || node.effects == null || node.effects.Count == 0) return string.Empty;
            int levels = Mathf.Max(0, level);
            float value = node.effects[0].value * levels;
            if (node.effects.Count > 1) return Loc.Format(node.ValueKey, FormatNumber(value), FormatNumber(node.effects[1].value * levels));
            return Loc.Format(node.ValueKey, FormatNumber(value));
        }

        /// <summary>Up to two decimals; comma as the decimal separator for Ukrainian / Russian.</summary>
        public static string FormatNumber(float value)
        {
            string s = Mathf.Approximately(value, Mathf.Round(value))
                ? Mathf.RoundToInt(value).ToString(CultureInfo.InvariantCulture)
                : value.ToString("0.##", CultureInfo.InvariantCulture);
            return LocalizationService.Current.CurrentLanguage == SystemLanguage.English ? s : s.Replace('.', ',');
        }

        public static string BranchKey(TalentBranch branch)
        {
            switch (branch)
            {
                case TalentBranch.Attack: return "talent.branch.attack";
                case TalentBranch.Defense: return "talent.branch.defense";
                case TalentBranch.Loot: return "talent.branch.loot";
                case TalentBranch.Abilities: return "talent.branch.abilities";
                default: return "talent.branch.core";
            }
        }

        // ---------------------------------------------------------------- Bonuses sheet

        public void ToggleBonuses()
        {
            if (IsBonusesOpen) HideBonuses();
            else ShowBonuses();
        }

        public void ShowBonuses()
        {
            if (bonusesSheet == null) return;
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            CloseDetail();
            bonusesSheet.SetActive(true);
            RefreshBonuses();
            if (bonusesCloseButton != null) UiFocusHelper.SetFirstSelected(bonusesCloseButton);
        }

        public void HideBonuses()
        {
            if (bonusesSheet != null && bonusesSheet.activeSelf) bonusesSheet.SetActive(false);
        }

        private void RefreshBonuses()
        {
            if (bonusesContent == null || talentTree == null) return;
            UiTheme theme = UiTheme.Current;
            IReadOnlyList<TalentNodeData> ordered = talentTree.OrderedNodes;
            int row = 0;
            for (int i = 0; i < ordered.Count; i++)
            {
                TalentNodeData node = ordered[i];
                if (node.IsOrigin) continue;
                int level = talentTree.GetLevel(node);
                if (level <= 0) continue;

                BonusRow r = GetBonusRow(row++);
                r.root.SetActive(true);
                r.dot.color = theme.GetBranchColor(node.branch);
                r.name.text = Loc.Name(node);
                r.name.color = theme.textPrimary;
                r.value.text = node.IsLeveled ? FormatValue(node, level) : Loc.Get("ui.constellation.yes", "yes");
                r.value.color = theme.GetBranchColor(node.branch);
            }
            for (int i = row; i < bonusRows.Count; i++) bonusRows[i].root.SetActive(false);
            if (bonusesEmptyText != null)
            {
                bonusesEmptyText.gameObject.SetActive(row == 0);
                bonusesEmptyText.text = Loc.Get("ui.constellation.bonuses_empty", "Buy stars to get bonuses in every run.");
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(bonusesContent);
        }

        private BonusRow GetBonusRow(int index)
        {
            while (bonusRows.Count <= index)
            {
                var go = new GameObject($"Bonus_{bonusRows.Count}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                var rt = (RectTransform)go.transform;
                rt.SetParent(bonusesContent, false);
                var hl = go.GetComponent<HorizontalLayoutGroup>();
                hl.spacing = 16f;
                hl.padding = new RectOffset(8, 8, 4, 4);
                hl.childAlignment = TextAnchor.MiddleLeft;
                hl.childControlWidth = true;
                hl.childControlHeight = true;
                hl.childForceExpandWidth = false;
                hl.childForceExpandHeight = false;
                // Keep one-line rows compact and let the wrapped label determine larger heights.
                go.GetComponent<LayoutElement>().minHeight = 52f;

                var r = new BonusRow { root = go };
                UiTheme theme = UiTheme.Current;
                r.dot = CreateImage("Dot", rt, 18f, theme.circleSprite != null ? theme.circleSprite : nodeSprite, false);
                var dotLe = r.dot.gameObject.AddComponent<LayoutElement>();
                dotLe.minWidth = 18f;
                dotLe.preferredWidth = 18f;
                dotLe.preferredHeight = 18f;
                dotLe.flexibleWidth = 0f;

                float textSize = theme.ReadableSize(30f);
                r.name = CreateText("Name", rt, Vector2.zero, new Vector2(300f, 44f), UiTextStyle.Body, textSize, TextAlignmentOptions.MidlineLeft);
                r.name.textWrappingMode = TextWrappingModes.Normal;
                r.name.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

                r.value = CreateText("Value", rt, Vector2.zero, new Vector2(260f, 44f), UiTextStyle.Body, textSize, TextAlignmentOptions.MidlineRight);
                r.value.gameObject.AddComponent<TextKeepsWidth>();
                bonusRows.Add(r);
            }
            return bonusRows[index];
        }

        // ---------------------------------------------------------------- Description scroll

        /// <summary>Stops inertial scrolling, rebuilds content bounds, and returns the description scroll to the top.</summary>
        public void ResetDescriptionScroll()
        {
            if (descriptionScrollRect == null) return;
            descriptionScrollRect.StopMovement();
            RebuildDescriptionScrollLayout(resetToTop: true);
        }

        private void RebuildDescriptionScrollLayout(bool resetToTop)
        {
            if (descriptionScrollRect == null) return;

            RectTransform contentRect = descriptionScrollRect.content;
            RectTransform viewportRect = descriptionScrollRect.viewport != null
                ? descriptionScrollRect.viewport
                : (RectTransform)descriptionScrollRect.transform;

            if (detailDescription != null && detailDescription.gameObject.activeInHierarchy)
            {
                detailDescription.ForceMeshUpdate(false, false);
            }
            if (contentRect != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
                detailSheetLayout?.FitDescription(contentRect, viewportRect);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)descriptionScrollRect.transform);

            if (resetToTop)
            {
                if (contentRect != null)
                {
                    contentRect.anchoredPosition = new Vector2(contentRect.anchoredPosition.x, 0f);
                }
                descriptionScrollRect.verticalNormalizedPosition = 1f;
            }

            Scrollbar bar = descriptionScrollRect.verticalScrollbar;
            if (bar != null && contentRect != null && viewportRect != null)
            {
                float contentHeight = contentRect.rect.height;
                float viewHeight = viewportRect.rect.height;
                bool overflows = viewHeight > 0.01f && contentHeight > viewHeight + 0.5f;
                if (bar.gameObject.activeSelf != overflows)
                {
                    bar.gameObject.SetActive(overflows);
                }
                if (overflows && contentHeight > 0.01f)
                {
                    bar.size = Mathf.Clamp(viewHeight / contentHeight, 0.15f, 1f);
                }
            }
        }

        /// <summary>Buys one level of the selected star (coins for round stars, Boss Shards for key stars).</summary>
        public TalentUnlockResult TryBuySelected()
        {
            if (selectedNode == null || talentTree == null) return TalentUnlockResult.UnknownNode;
            TalentUnlockResult result = talentTree.TryBuy(selectedNode.id);
            audioManager?.PlaySfx(result == TalentUnlockResult.Success ? SfxType.Fanfare : SfxType.UiClick, randomizePitch: false);
            if (result == TalentUnlockResult.Success && nodeViews.TryGetValue(selectedNode.id, out NodeView bought))
            {
                UiTween.Punch(bought.rect, 0.18f, 0.28f);
            }
            RefreshAll();
            return result;
        }
    }
}
