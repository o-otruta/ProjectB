using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.UI;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.EditorScripts.UiKit;
using ProjectB.Player;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// HUD widgets that change every frame must not re-batch the whole HUD canvas: radial fills and tints go through
    /// the Channel shader from per-frame values (one shared material, so neighbours still batch), small moving widgets
    /// get nested canvases, the kill counter rewrites its text at most five times a second.
    /// </summary>
    public sealed class HudRebatchTests
    {
        private readonly List<Object> created = new List<Object>();
        private readonly List<int> channels = new List<int>();
        private readonly List<UiChannelImage> bound = new List<UiChannelImage>();

        [TearDown]
        public void TearDown()
        {
            foreach (UiChannelImage image in bound)
            {
                if (image != null) image.Unbind();
            }
            bound.Clear();
            foreach (int channel in channels) UiChannels.Release(channel);
            channels.Clear();
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        private GameObject Track(GameObject go)
        {
            created.Add(go);
            return go;
        }

        private UiChannelImage Channel(Image image)
        {
            UiChannelImage channelImage = UiChannelImage.For(image);
            bound.Add(channelImage);
            return channelImage;
        }

        private Canvas CreateCanvas()
        {
            return Track(new GameObject("Canvas", typeof(RectTransform), typeof(Canvas))).GetComponent<Canvas>();
        }

        private Image CreateImage(Transform parent, Vector2 size, string name = "Image")
        {
            var go = Track(new GameObject(name, typeof(RectTransform), typeof(Image)));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.rectTransform.sizeDelta = size;
            return image;
        }

        private Image CreateRadialImage(Transform parent, Vector2 size)
        {
            Image image = CreateImage(parent, size, "Fill");
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Radial360;
            image.fillOrigin = (int)Image.Origin360.Top;
            image.fillClockwise = true;
            return image;
        }

        private static List<UIVertex> BuildMesh(Image image, UiChannelImage effect)
        {
            var vh = new VertexHelper();
            var populate = typeof(Graphic).GetMethod("OnPopulateMesh", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(VertexHelper) }, null);
            populate.Invoke(image, new object[] { vh });
            effect.ModifyMesh(vh);
            var vertices = new List<UIVertex>();
            UIVertex vertex = default;
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref vertex, i);
                vertices.Add(vertex);
            }
            vh.Dispose();
            return vertices;
        }

        [Test]
        public void Channels_HandOutDistinctChannels_NeverZero_ClampFills_AndResetOnRelease()
        {
            int a = UiChannels.Acquire();
            int b = UiChannels.Acquire();
            channels.Add(a);
            channels.Add(b);
            Assert.Greater(a, 0, "channel 0 means \"no channel\" and is never handed out");
            Assert.Greater(b, 0);
            Assert.AreNotEqual(a, b);
            Assert.AreEqual(0f, UiChannels.GetFill(a), "a new channel starts empty");
            Assert.AreEqual(Color.white, UiChannels.GetTint(a), "a new channel starts untinted");

            UiChannels.SetFill(a, 0.25f);
            UiChannels.SetFill(b, 3f);
            UiChannels.SetTint(a, new Color(1f, 0.5f, 0.25f, 0.4f));
            Assert.AreEqual(0.25f, UiChannels.GetFill(a), 1e-6f);
            Assert.AreEqual(1f, UiChannels.GetFill(b), 1e-6f);
            Assert.AreEqual(new Color(1f, 0.5f, 0.25f, 0.4f), UiChannels.GetTint(a));
            UiChannels.SetFill(0, 0.5f);
            UiChannels.SetTint(0, Color.red);
            Assert.AreEqual(0f, UiChannels.GetFill(0), "writes to channel 0 are ignored");
            Assert.AreEqual(Color.white, UiChannels.GetTint(0));

            UiChannels.Release(a);
            channels.Remove(a);
            Assert.AreEqual(0f, UiChannels.GetFill(a), "a released channel is cleared for its next owner");
            Assert.AreEqual(Color.white, UiChannels.GetTint(a));
        }

        [Test]
        public void Channels_UploadTintsInTheProjectColourSpace_LikeCanvasVertexColours()
        {
            int channel = UiChannels.Acquire();
            channels.Add(channel);
            var tint = new Color(0.5f, 0.25f, 1f, 0.4f);
            UiChannels.SetTint(channel, tint);
            Assert.AreEqual(tint, UiChannels.GetTint(channel), "the owner reads back the sRGB value it wrote");

            typeof(UiChannels).GetMethod("Upload", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Vector4 uploaded = Shader.GetGlobalVectorArray("_ProjectBUiTint")[channel];
            Color expected = QualitySettings.activeColorSpace == ColorSpace.Linear ? tint.linear : tint;
            Assert.AreEqual(expected.r, uploaded.x, 1e-5f);
            Assert.AreEqual(expected.g, uploaded.y, 1e-5f);
            Assert.AreEqual(expected.b, uploaded.z, 1e-5f);
            Assert.AreEqual(0.4f, uploaded.w, 1e-6f, "alpha is never converted");
            Assert.AreEqual(1f, Shader.GetGlobalFloatArray("_ProjectBUiFill")[0], "channel 0 draws the whole image");
        }

        [Test]
        public void Channels_WhenExhausted_ReturnZero_SoOwnersFallBackToTheirOwnAnimation()
        {
            int taken = 0;
            for (int i = 0; i < UiChannels.Count; i++)
            {
                int channel = UiChannels.Acquire();
                if (channel == 0) break;
                channels.Add(channel);
                taken++;
            }
            Assert.LessOrEqual(taken, UiChannels.Count - 1);
            Assert.AreEqual(0, UiChannels.Acquire());

            Canvas canvas = CreateCanvas();
            Image image = CreateRadialImage(canvas.transform, new Vector2(80f, 80f));
            Material authored = image.material;
            Assert.IsFalse(Channel(image).Bind(), "no free channel: the image keeps its own radial fill");
            Assert.AreEqual(Image.Type.Filled, image.type);
            Assert.AreSame(authored, image.material);
        }

        [Test]
        public void ChannelImage_BindsRadialImage_WritesChannelPositionAndFlags_AndUnbindRestores()
        {
            Canvas canvas = CreateCanvas();
            Image image = CreateRadialImage(canvas.transform, new Vector2(80f, 40f));
            image.fillAmount = 0.3f;
            Material authored = image.material;

            UiChannelImage fill = Channel(image);
            Assert.AreSame(fill, UiChannelImage.For(image), "one channel component per image");
            Assert.IsTrue(fill.Bind());
            Assert.IsTrue(fill.Bind(), "binding twice keeps the same channel");
            Assert.IsTrue(fill.IsRadial);
            Assert.AreEqual(Image.Type.Simple, image.type, "the shader cuts the sector; the mesh is a plain quad");
            Assert.AreSame(UiChannelImage.SharedMaterial, image.material, "every channel image shares one material");
            Assert.AreEqual(0.3f, fill.Fraction, 1e-6f, "binding keeps the current fill, no flash");
            Assert.IsTrue((canvas.additionalShaderChannels & AdditionalCanvasShaderChannels.TexCoord1) != 0,
                "the radial cut needs uv1 from the canvas");

            fill.Fraction = 0.75f;
            Assert.AreEqual(0.75f, UiChannels.GetFill(fill.Channel), 1e-6f);

            List<UIVertex> vertices = BuildMesh(image, fill);
            Assert.AreEqual(4, vertices.Count);
            Rect rect = image.rectTransform.rect;
            foreach (UIVertex vertex in vertices)
            {
                Assert.AreEqual(fill.Channel, vertex.uv0.z, 1e-6f, "uv0.z carries the channel");
                Assert.AreEqual((vertex.position.x - rect.xMin) / rect.width, vertex.uv1.x, 1e-5f);
                Assert.AreEqual((vertex.position.y - rect.yMin) / rect.height, vertex.uv1.y, 1e-5f);
                Assert.That(vertex.uv1.x, Is.InRange(0f, 1f));
                Assert.That(vertex.uv1.y, Is.InRange(0f, 1f));
                Assert.AreEqual(1f, vertex.uv1.z, "radial fill mode");
                Assert.AreEqual((float)Image.Origin360.Top + 4f, vertex.uv1.w, "origin Top, clockwise");
            }

            int channel = fill.Channel;
            fill.Unbind();
            Assert.IsFalse(fill.IsBound);
            Assert.IsFalse(fill.IsRadial);
            Assert.AreEqual(0f, UiChannels.GetFill(channel));
            Assert.AreEqual(Image.Type.Filled, image.type);
            Assert.AreEqual(0.3f, image.fillAmount, 1e-6f);
            Assert.AreSame(authored, image.material);
        }

        [Test]
        public void ChannelImage_OriginAndDirectionTravelInVertices_SoAllFillsShareOneMaterial()
        {
            Canvas canvas = CreateCanvas();
            Image a = CreateRadialImage(canvas.transform, new Vector2(64f, 64f));
            Image b = CreateRadialImage(canvas.transform, new Vector2(64f, 64f));
            b.fillClockwise = false;
            b.fillOrigin = (int)Image.Origin360.Left;
            UiChannelImage fa = Channel(a), fb = Channel(b);
            Assert.IsTrue(fa.Bind() && fb.Bind());
            Assert.AreSame(a.material, b.material, "different origins and directions still batch together");
            Assert.AreNotEqual(fa.Channel, fb.Channel);
            Assert.AreEqual((float)Image.Origin360.Left, BuildMesh(b, fb)[0].uv1.w, "origin Left, counterclockwise");
        }

        [Test]
        public void ChannelImage_PlainImageGetsTintOnly_ShapeAndTypeUntouched()
        {
            Canvas canvas = CreateCanvas();
            Image image = CreateImage(canvas.transform, new Vector2(116f, 116f), "Glow");
            image.type = Image.Type.Sliced;

            UiChannelImage glow = Channel(image);
            Assert.IsTrue(glow.Bind());
            Assert.IsFalse(glow.IsRadial);
            Assert.AreEqual(Image.Type.Sliced, image.type);
            Assert.AreSame(UiChannelImage.SharedMaterial, image.material);
            Assert.AreEqual(Color.white, glow.Tint);

            glow.Tint = new Color(1f, 1f, 1f, 0.35f);
            Assert.AreEqual(0.35f, UiChannels.GetTint(glow.Channel).a, 1e-6f);

            foreach (UIVertex vertex in BuildMesh(image, glow))
            {
                Assert.AreEqual(glow.Channel, vertex.uv0.z, 1e-6f);
                Assert.AreEqual(Vector4.zero, vertex.uv1, "no fill mode: the shader draws the whole image");
            }
        }

        [Test]
        public void ShareMaterial_GivesDefaultImagesTheChannelMaterial_KeepsCustomOnes_IncludesInactive()
        {
            Canvas canvas = CreateCanvas();
            Image plain = CreateImage(canvas.transform, new Vector2(10f, 10f), "Plain");
            Image hidden = CreateImage(canvas.transform, new Vector2(10f, 10f), "Hidden");
            hidden.gameObject.SetActive(false);
            Image custom = CreateImage(canvas.transform, new Vector2(10f, 10f), "Custom");
            custom.material = UiTheme.Current.buttonMaterial;

            UiChannelImage.ShareMaterial(canvas.transform);
            Assert.AreSame(UiChannelImage.SharedMaterial, plain.material);
            Assert.AreSame(UiChannelImage.SharedMaterial, hidden.material);
            Assert.AreSame(UiTheme.Current.buttonMaterial, custom.material, "surface materials stay");
        }

        [Test]
        public void ChannelMaterial_IsThemedAndUsesTheChannelShader()
        {
            Material material = UiTheme.Current.channelMaterial;
            Assert.IsNotNull(material, "UiTheme.channelMaterial must be assigned");
            Assert.AreEqual("ProjectB/UI/Channel", material.shader.name);
            Assert.IsTrue(material.shader.isSupported);
        }

        [Test]
        public void CanvasIsolation_AddsNestedCanvasWithParentStreams_RaycasterOnlyWhenNeeded()
        {
            var root = Track(new GameObject("Root", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)));
            var rootCanvas = root.GetComponent<Canvas>();
            rootCanvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
            root.GetComponent<GraphicRaycaster>().ignoreReversedGraphics = false;

            var decor = Track(new GameObject("Glow", typeof(RectTransform), typeof(Image)));
            decor.transform.SetParent(root.transform, false);
            decor.GetComponent<Image>().raycastTarget = false;
            Assert.IsNull(UiCanvasIsolation.Isolate(decor), "edit mode never adds canvases to scene or prefab objects");

            Canvas nested = UiCanvasIsolation.IsolateNow(decor, false);
            Assert.IsNotNull(nested);
            Assert.AreEqual(rootCanvas.additionalShaderChannels, nested.additionalShaderChannels);
            Assert.IsNull(decor.GetComponent<GraphicRaycaster>(), "nothing to click: no raycaster");
            Assert.AreSame(nested, UiCanvasIsolation.IsolateNow(decor, false), "isolating twice keeps one canvas");

            var clickable = Track(new GameObject("Button", typeof(RectTransform), typeof(Image)));
            clickable.transform.SetParent(root.transform, false);
            Assert.IsTrue(clickable.GetComponent<Image>().raycastTarget);
            UiCanvasIsolation.IsolateNow(clickable, false);
            var raycaster = clickable.GetComponent<GraphicRaycaster>();
            Assert.IsNotNull(raycaster, "a raycast target inside keeps receiving clicks");
            Assert.IsFalse(raycaster.ignoreReversedGraphics, "raycaster settings follow the HUD's");

            var loose = Track(new GameObject("Loose", typeof(RectTransform), typeof(Image)));
            Assert.IsNull(UiCanvasIsolation.IsolateNow(loose, false), "outside any canvas there is nothing to isolate from");
        }

        [Test]
        public void CanvasIsolation_RowOfAWidgetIsItsLayoutGroupParent_NeverACanvas()
        {
            var root = Track(new GameObject("Root", typeof(RectTransform), typeof(Canvas)));
            var row = Track(new GameObject("Counters", typeof(RectTransform), typeof(HorizontalLayoutGroup)));
            row.transform.SetParent(root.transform, false);
            var kills = Track(new GameObject("KillsHud", typeof(RectTransform)));
            kills.transform.SetParent(row.transform, false);
            var coins = Track(new GameObject("CoinHud", typeof(RectTransform)));
            coins.transform.SetParent(row.transform, false);
            var loose = Track(new GameObject("Status", typeof(RectTransform)));
            loose.transform.SetParent(root.transform, false);

            Assert.AreSame(row, UiCanvasIsolation.RowOf(kills), "widgets side by side in a layout row share its canvas");
            Assert.AreSame(row, UiCanvasIsolation.RowOf(coins));
            Assert.AreSame(loose, UiCanvasIsolation.RowOf(loose), "directly under a canvas: the widget itself");
            Assert.IsNull(UiCanvasIsolation.IsolateRow(kills), "edit mode never adds canvases");

            Canvas rowCanvas = row.AddComponent<Canvas>();
            Assert.AreSame(row, UiCanvasIsolation.RowOf(kills), "a row that already is a nested canvas keeps its widgets");
            Assert.AreSame(rowCanvas, UiCanvasIsolation.IsolateNow(UiCanvasIsolation.RowOf(kills), false), "no second canvas");

            var screen = Track(new GameObject("Screen", typeof(RectTransform), typeof(Canvas), typeof(VerticalLayoutGroup)));
            var item = Track(new GameObject("Item", typeof(RectTransform)));
            item.transform.SetParent(screen.transform, false);
            Assert.AreSame(item, UiCanvasIsolation.RowOf(item), "a root canvas laid out as a group is a whole screen, not a row");
        }

        [Test]
        public void AbilityHud_RowsDrawTheirLastSocketFirst_ButKeepTheOnScreenOrder()
        {
            var heroGo = Track(new GameObject("TestHero"));
            var heroAbilities = heroGo.AddComponent<HeroAbilities>();
            heroAbilities.Construct(new HeroRuntimeStats(), new GameEventBus(), null, null);

            var prefabGo = Track(new GameObject("SlotPrefab", typeof(RectTransform), typeof(Image), typeof(AbilityHudSlotUI)));
            var slotPrefab = prefabGo.GetComponent<AbilityHudSlotUI>();
            SetField(slotPrefab, "borderImage", prefabGo.GetComponent<Image>());

            var hudGo = Track(new GameObject("AbilityHud", typeof(RectTransform), typeof(AbilityHudUI)));
            var activeRow = new GameObject("ActiveSlots", typeof(RectTransform), typeof(VerticalLayoutGroup));
            activeRow.transform.SetParent(hudGo.transform, false);
            var passiveRow = new GameObject("PassiveSlots", typeof(RectTransform));
            passiveRow.transform.SetParent(hudGo.transform, false);
            var hud = hudGo.GetComponent<AbilityHudUI>();
            SetField(hud, "activeSlotsContainer", activeRow.transform);
            SetField(hud, "passiveSlotsContainer", passiveRow.transform);
            SetField(hud, "slotPrefab", slotPrefab);
            hud.Construct(heroAbilities);
            hud.Refresh();

            Assert.IsTrue(activeRow.GetComponent<VerticalLayoutGroup>().reverseArrangement, "the row is laid out in reverse");
            int count = hud.ActiveSlots.Count;
            Assert.Greater(count, 1);
            for (int i = 0; i < count; i++)
            {
                Assert.AreEqual(count - 1 - i, hud.ActiveSlots[i].transform.GetSiblingIndex(),
                    $"socket {i} draws after socket {i + 1}, so its badge's overhang never pushes the next socket a batch layer deeper");
            }

            foreach (AbilityHudSlotUI slot in hud.ActiveSlots) slot.gameObject.SetActive(true);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)activeRow.transform);
            for (int i = 1; i < count; i++)
            {
                Assert.Greater(((RectTransform)hud.ActiveSlots[i - 1].transform).anchoredPosition.y,
                    ((RectTransform)hud.ActiveSlots[i].transform).anchoredPosition.y, "on screen the first socket is still on top");
            }
            for (int i = 0; i < hud.PassiveSlots.Count; i++)
            {
                Assert.AreEqual(i, hud.PassiveSlots[i].transform.GetSiblingIndex(), "a row without a layout group keeps plain order");
            }
        }

        [Test]
        public void AbilityHud_PassiveRowDrawsFirst_ButTheActiveRowStaysOnTop()
        {
            var heroGo = Track(new GameObject("TestHero"));
            var heroAbilities = heroGo.AddComponent<HeroAbilities>();
            heroAbilities.Construct(new HeroRuntimeStats(), new GameEventBus(), null, null);

            var prefabGo = Track(new GameObject("SlotPrefab", typeof(RectTransform), typeof(Image), typeof(AbilityHudSlotUI)));
            var slotPrefab = prefabGo.GetComponent<AbilityHudSlotUI>();
            SetField(slotPrefab, "borderImage", prefabGo.GetComponent<Image>());

            // As in Gameplay.unity: the portrait group over the rows stacks the authored first child (actives) on top.
            var hudGo = Track(new GameObject("AbilityHud", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(AbilityHudUI)));
            var group = hudGo.GetComponent<VerticalLayoutGroup>();
            group.childControlWidth = group.childControlHeight = false;
            group.childForceExpandWidth = group.childForceExpandHeight = false;
            var activeRow = new GameObject("ActiveSlots", typeof(RectTransform));
            activeRow.transform.SetParent(hudGo.transform, false);
            var passiveRow = new GameObject("PassiveSlots", typeof(RectTransform));
            passiveRow.transform.SetParent(hudGo.transform, false);
            ((RectTransform)activeRow.transform).sizeDelta = ((RectTransform)passiveRow.transform).sizeDelta = new Vector2(500f, 88f);
            var hud = hudGo.GetComponent<AbilityHudUI>();
            SetField(hud, "activeSlotsContainer", activeRow.transform);
            SetField(hud, "passiveSlotsContainer", passiveRow.transform);
            SetField(hud, "slotPrefab", slotPrefab);
            hud.Construct(heroAbilities);
            hud.Refresh();

            Assert.Less(passiveRow.transform.GetSiblingIndex(), activeRow.transform.GetSiblingIndex(),
                "active badges overhang the passive row: drawn first, the passive sockets share the active sockets' batch layers");
            Assert.IsTrue(group.reverseArrangement, "the rows are laid out in reverse");
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)hudGo.transform);
            Assert.Greater(((RectTransform)activeRow.transform).anchoredPosition.y, ((RectTransform)passiveRow.transform).anchoredPosition.y,
                "on screen the active row is still on top");

            hud.Refresh();
            Assert.Less(passiveRow.transform.GetSiblingIndex(), activeRow.transform.GetSiblingIndex(), "a second refresh keeps the order");
            Assert.IsTrue(group.reverseArrangement);
        }

        [Test]
        public void HudVisibility_FadedOutHudStopsDrawing_AndDrawsAgainWhenItFadesIn()
        {
            var rootGo = Track(new GameObject("Canvas", typeof(RectTransform), typeof(Canvas)));
            var hudGo = Track(new GameObject("SafeAreaHUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup)));
            hudGo.transform.SetParent(rootGo.transform, false);
            var joystickGo = Track(new GameObject("JoystickBg", typeof(RectTransform), typeof(CanvasGroup)));
            joystickGo.transform.SetParent(rootGo.transform, false);
            var hudCanvas = hudGo.GetComponent<Canvas>();
            var rootCanvas = rootGo.GetComponent<Canvas>();
            var controller = rootGo.AddComponent<HudVisibilityController>();
            controller.EditorSetup(new[] { hudGo.GetComponent<CanvasGroup>(), joystickGo.GetComponent<CanvasGroup>() });

            controller.ForceState(GameState.LevelUp);
            Assert.AreEqual(0f, hudGo.GetComponent<CanvasGroup>().alpha);
            Assert.IsFalse(hudCanvas.enabled, "a group at alpha 0 still draws every graphic: its own canvas switches off");
            Assert.IsTrue(rootCanvas.enabled, "the root canvas also holds toasts and panels");

            controller.ForceState(GameState.Playing);
            Assert.AreEqual(1f, hudGo.GetComponent<CanvasGroup>().alpha);
            Assert.IsTrue(hudCanvas.enabled, "the HUD draws again as soon as it fades in");
        }

        [Test]
        public void HudIcons_EveryAbilityAndUltimateIconIsInTheHudAtlas_WithTheLooseFilesLook()
        {
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(HudIconAtlasBuilder.ATLAS_PATH);
            Assert.IsNotNull(atlas, "run ProjectB/UI/Build HUD Icon Atlas");

            var missing = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:AbilityData"))
            {
                var data = AssetDatabase.LoadAssetAtPath<AbilityData>(AssetDatabase.GUIDToAssetPath(guid));
                if (data != null && data.icon != null && !atlas.CanBindTo(data.icon)) missing.Add(data.name);
            }
            foreach (string guid in AssetDatabase.FindAssets("t:HeroData"))
            {
                var hero = AssetDatabase.LoadAssetAtPath<HeroData>(AssetDatabase.GUIDToAssetPath(guid));
                if (hero != null && hero.ultimateIcon != null && !atlas.CanBindTo(hero.ultimateIcon)) missing.Add(hero.name + " ultimate");
            }
            CollectionAssert.IsEmpty(missing, "a loose HUD icon is a texture of its own, so it breaks the HUD batch");

            var importer = (SpriteAtlasImporter)AssetImporter.GetAtPath(HudIconAtlasBuilder.ATLAS_PATH);
            Assert.AreEqual(FilterMode.Point, importer.textureSettings.filterMode, "pixel icons stay crisp");
            Assert.IsFalse(importer.textureSettings.generateMipMaps);
            Assert.AreEqual(TextureImporterCompression.Uncompressed,
                importer.GetPlatformSettings("DefaultTexturePlatform").textureCompression, "the same pixels as the loose files");
            Assert.IsTrue(importer.includeInBuild);
        }

        private static void SetField(object target, string field, object value)
        {
            FieldInfo info = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(info, field);
            info.SetValue(target, value);
        }

        [Test]
        public void KillCounter_RunningCountWaitsForTheInterval_ResetShowsAtOnce()
        {
            var go = Track(new GameObject("Kills", typeof(RectTransform)));
            var text = go.AddComponent<TextMeshProUGUI>();
            var counter = go.AddComponent<KillCounterHudUI>();
            counter.EditorSetup(text);
            var stats = new RunStatistics();
            counter.Construct(stats);
            var lateUpdate = typeof(KillCounterHudUI).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic);

            stats.AddKill();
            lateUpdate.Invoke(counter, null);
            Assert.AreEqual("1", text.text, "the first value shows at once");

            stats.AddKill();
            stats.AddKill();
            lateUpdate.Invoke(counter, null);
            Assert.AreEqual("1", text.text, "a running count waits for the rewrite interval");

            stats.Reset();
            lateUpdate.Invoke(counter, null);
            Assert.AreEqual("0", text.text, "a new run's zero is not held back");
        }

        [Test]
        public void CoinCounter_RunningCountWaitsForTheInterval_ResetShowsAtOnce()
        {
            var go = Track(new GameObject("Coins", typeof(RectTransform)));
            var text = go.AddComponent<TextMeshProUGUI>();
            var counter = go.AddComponent<CoinHudUI>();
            counter.EditorSetup(text);
            var stats = new RunStatistics();
            counter.Construct(stats);
            var lateUpdate = typeof(CoinHudUI).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic);

            stats.AddCoin(3);
            lateUpdate.Invoke(counter, null);
            Assert.AreEqual("3", text.text, "the first value shows at once");
            stats.AddCoin(5);
            lateUpdate.Invoke(counter, null);
            Assert.AreEqual("3", text.text, "a magnet burst waits for the rewrite interval");
            stats.Reset();
            lateUpdate.Invoke(counter, null);
            Assert.AreEqual("0", text.text, "a new run's zero is not held back");
            Assert.AreEqual(KillCounterHudUI.MinRewriteInterval, CoinHudUI.MinRewriteInterval, "the counters row keeps one pace");
        }

        [Test]
        public void CountPacer_RisingValuesWaitForTheInterval_FirstAndDropsShowAtOnce()
        {
            var pacer = new UiCountPacer();
            Assert.IsFalse(pacer.HasShown);
            Assert.IsTrue(pacer.ShouldWrite(2, 10f, 0.1f), "the first value");
            Assert.IsFalse(pacer.ShouldWrite(2, 10.5f, 0.1f), "the same value is never rewritten");
            Assert.IsFalse(pacer.ShouldWrite(3, 10.05f, 0.1f), "a climb inside the interval waits");
            Assert.IsFalse(pacer.ShouldWrite(4, 10.09f, 0.1f));
            Assert.AreEqual(2, pacer.Shown);
            Assert.IsTrue(pacer.ShouldWrite(4, 10.1f, 0.1f), "the latest value once the interval passes");
            Assert.AreEqual(4, pacer.Shown);
            Assert.IsTrue(pacer.ShouldWrite(0, 10.11f, 0.1f), "a drop (new run, broken combo) shows at once");
            Assert.IsFalse(pacer.ShouldWrite(2, 10.15f, 0.1f), "and the climb after it is paced again");
            pacer.Clear();
            Assert.IsTrue(pacer.ShouldWrite(2, 10.15f, 0.1f), "a cleared pacer writes at once");
            Assert.That(ComboHudUI.MinComboRewriteInterval, Is.InRange(0.05f, 0.15f),
                "the combo still visibly counts up (a dense fight kills some 20 enemies a second)");
        }

        [Test]
        public void Fades_RunOnTheRendererAlpha_ColoursStayOpaque_SoNoTextIsLaidOutAgain()
        {
            Canvas canvas = CreateCanvas();

            // Text popup: fades over the last 45% of its life.
            var popupGo = Track(new GameObject("Popup", typeof(RectTransform), typeof(TextMeshProUGUI)));
            popupGo.transform.SetParent(canvas.transform, false);
            var popupText = popupGo.GetComponent<TextMeshProUGUI>();
            var popup = popupGo.AddComponent<ProjectB.Visuals.DamageNumberItem>();
            popup.SetTextMesh(popupText);
            popup.ShowText(Vector3.zero, "+100", Color.yellow, 1f, 1f, null, null);
            popup.Tick(0.8f);
            Assert.AreEqual(Color.yellow, popupText.color, "the fade leaves the text colour alone");
            Assert.AreEqual(1f - 0.25f / 0.45f, popupText.canvasRenderer.GetAlpha(), 1e-4f);
            popup.ShowText(Vector3.zero, "+200", Color.yellow, 1f, 1f, null, null);
            Assert.AreEqual(1f, popupText.canvasRenderer.GetAlpha(), "a reused popup starts opaque");

            // Reaction label: fades over the last 35% of its life.
            var area = (RectTransform)canvas.transform;
            var labels = new ProjectB.Visuals.ReactionLabelService(area, ProjectB.Elements.ReactionConfig.Default);
            try
            {
                Assert.IsTrue(labels.TrySpawn(ProjectB.Elements.ReactionId.Steam, false, Vector3.zero, null, null));
                var label = area.Find("ReactionLabel_0").GetComponent<TextMeshProUGUI>();
                Color look = label.color;
                float life = ProjectB.Elements.ReactionConfig.Default.labelLifetime;
                labels.Tick(life * 0.9f, null);
                Assert.AreEqual(look, label.color);
                Assert.AreEqual(1f - 0.25f / 0.35f, label.canvasRenderer.GetAlpha(), 1e-3f);
            }
            finally
            {
                labels.Dispose();
                for (int i = area.childCount - 1; i >= 0; i--) Object.DestroyImmediate(area.GetChild(i).gameObject);
            }

            // Pulsing glow: its colour turns opaque once, the pulse lives in the renderer alpha.
            Image glow = CreateImage(canvas.transform, new Vector2(64f, 64f), "Glow");
            glow.color = new Color(1f, 0.8f, 0.2f, 0.8f);
            var pulse = glow.gameObject.AddComponent<PulseUI>();
            pulse.EditorSetup(0.06f, 4f, glow);
            typeof(PulseUI).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(pulse, null);
            Assert.AreEqual(new Color(1f, 0.8f, 0.2f, 1f), glow.color);
            Assert.That(glow.canvasRenderer.GetAlpha(), Is.InRange(0.25f, 0.9f));
        }

        [Test]
        public void Fill_MovesTheEdgeInWholeScreenPixels()
        {
            Canvas canvas = CreateCanvas();
            Image bar = CreateImage(canvas.transform, new Vector2(200f, 20f), "Bar");
            bar.type = Image.Type.Filled;
            bar.fillMethod = Image.FillMethod.Horizontal;

            Assert.AreEqual(200f, UiFill.PixelSteps(bar));
            UiFill.SetPixelStep(bar, 0.5012f);
            Assert.AreEqual(0.5f, bar.fillAmount, "a fraction of a pixel does not move the edge");
            UiFill.SetPixelStep(bar, 0.503f);
            Assert.AreEqual(101f / 200f, bar.fillAmount, 1e-6f);
            UiFill.SetPixelStep(bar, 1.2f);
            Assert.AreEqual(1f, bar.fillAmount);
            UiFill.SetPixelStep(bar, 0f);
            Assert.AreEqual(0f, bar.fillAmount);

            canvas.scaleFactor = 2f;
            Assert.AreEqual(400f, UiFill.PixelSteps(bar), "the canvas scale counts: pixels, not canvas units");

            bar.fillMethod = Image.FillMethod.Radial360;
            bar.rectTransform.sizeDelta = new Vector2(100f, 100f);
            Assert.AreEqual(Mathf.Ceil(Mathf.PI * 100f * 2f), UiFill.PixelSteps(bar), "a radial edge sweeps the rim");

            bar.fillMethod = Image.FillMethod.Vertical;
            bar.rectTransform.sizeDelta = new Vector2(4f, 2f);
            Assert.AreEqual(16f, UiFill.PixelSteps(bar), "tiny bars still get smooth steps");
        }
    }
}
