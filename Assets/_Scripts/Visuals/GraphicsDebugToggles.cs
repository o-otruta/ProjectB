#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using ProjectB.Arena;
using ProjectB.Meta;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectB.Visuals
{
    /// <summary>
    /// DEV graphics switches for bisecting GPU cost on a real device (mobile Web first): canvas pixel ratio, URP render
    /// scale, floor shader mode and draw order, sun shadows (on/off, map size, distance), grass + props,
    /// post-processing, Bloom settings, HDR, outline and hero silhouette passes, the local light cap, renderers by
    /// shader and the HUD canvases. Used by the DEV menu (cycle / toggle) and the device probe (setters). Every change
    /// is undone by <see cref="RestoreAll"/>, so shared URP assets, the volume profile and FloorMat are never left
    /// modified (important in the Editor).
    /// </summary>
    public sealed class GraphicsDebugToggles
    {
        public enum FloorMode { Full, Grooves, NoRelief, Flat }

        private const string ShaderName = "ProjectB/ArenaGround";
        private const string ReliefKeyword = "_GROUND_RELIEF";
        private const string FlatKeyword = "_GROUND_FLAT";
        private const string GroovesKeyword = "_GROUND_GROOVES";
        private const string BakedKeyword = "_GROUND_BAKED";
        // Last opaque before AlphaTest (2450): everything already drawn rejects floor pixels by early-Z.
        private const int FloorLastQueue = 2400;

        /// <summary>0 = the loader's own ratio.</summary>
        private static readonly float[] PixelRatios = { 0f, 1.5f, 1f, 0.75f };
        private static readonly float[] RenderScales = { 1f, 0.75f, 0.6f, 0.5f };

        private int pixelRatioIndex;
        private float pixelRatio;
        private int renderScaleIndex;
        private FloorMode floorMode;
        private bool floorLast;
        private bool shadowsOn = true;
        private bool decorOn = true;
        private bool postOn = true;
        private bool hdrOn = true;

        private UniversalRenderPipelineAsset scaledAsset;
        private float originalRenderScale = 1f;
        private UniversalRenderPipelineAsset shadowAsset;
        private int originalShadowResolution;
        private float originalShadowDistance;

        private Renderer floorRenderer;
        private Material floorOriginal;
        private Material floorClone;

        private Light sun;
        private LightShadows sunOriginalShadows;

        private Camera camera;
        private bool cameraOriginalPost = true;
        private bool cameraOriginalHdr = true;
        private bool cameraCaptured;

        private Bloom bloom;
        private bool bloomCaptured;
        private bool bloomOriginalActive;
        private BloomDownscaleMode bloomOriginalDownscale;
        private int bloomOriginalIterations;
        private bool bloomOriginalHighQuality;

        private readonly List<Renderer> hiddenRenderers = new List<Renderer>();
        private readonly List<Renderer> meshHiddenRenderers = new List<Renderer>();
        private readonly List<Canvas> hiddenCanvases = new List<Canvas>();

        // --- Labels -------------------------------------------------------------------------------------------

        public string PixelRatioLabel
        {
            get
            {
                if (!WebBrowserBridge.SupportsDevicePixelRatio) return "DPR: Web only";
                return pixelRatio > 0f ? $"DPR: {pixelRatio:0.##}" : "DPR: Default";
            }
        }

        public string RenderScaleLabel => $"Scale: {CurrentRenderScale():0.##}";
        public string FloorModeLabel => "Floor: " + floorMode;
        public string FloorQueueLabel => floorLast ? "Floor: Last" : "Floor: Queue def";
        public string ShadowsLabel => shadowsOn ? "Shadows: ON" : "Shadows: OFF";
        public string DecorLabel => decorOn ? "Grass+props: ON" : "Grass+props: OFF";
        public string PostLabel => postOn ? "Post: ON" : "Post: OFF";
        public string HdrLabel => hdrOn ? "HDR: ON" : "HDR: OFF";
        public string OutlineLabel => VoxelOutlineFeature.DebugDisabled ? "Outline: OFF" : "Outline: ON";
        public string SilhouetteLabel => HeroSilhouetteFeature.DebugDisabled ? "Silhouette: OFF" : "Silhouette: ON";

        /// <summary>Backbuffer size and pixel ratios, e.g. "720x1480 | DPR 2 (win 3.5)".</summary>
        public string StatusLine
        {
            get
            {
                string status = $"{Screen.width}x{Screen.height}";
                if (WebBrowserBridge.SupportsDevicePixelRatio)
                {
                    status += $" | DPR {WebBrowserBridge.GetDevicePixelRatio():0.##} (win {WebBrowserBridge.GetWindowDevicePixelRatio():0.##})";
                }
                var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                if (asset != null) status += $" | RS {asset.renderScale:0.##}";
                return status;
            }
        }

        // --- Menu switches (cycle / toggle) -------------------------------------------------------------------

        public void CyclePixelRatio()
        {
            pixelRatioIndex = (pixelRatioIndex + 1) % PixelRatios.Length;
            SetPixelRatio(PixelRatios[pixelRatioIndex]);
        }

        public void CycleRenderScale()
        {
            renderScaleIndex = (renderScaleIndex + 1) % RenderScales.Length;
            SetRenderScale(RenderScales[renderScaleIndex]);
        }

        public void CycleFloorMode() => SetFloorMode((FloorMode)(((int)floorMode + 1) % 4));
        public void ToggleFloorQueue() => SetFloorLast(!floorLast);
        public void ToggleShadows() => SetShadows(!shadowsOn);
        public void ToggleDecor() => SetDecor(!decorOn);
        public void TogglePost() => SetPost(!postOn);
        public void ToggleHdr() => SetHdr(!hdrOn);
        public void ToggleOutline() => VoxelOutlineFeature.DebugDisabled = !VoxelOutlineFeature.DebugDisabled;
        public void ToggleSilhouette() => HeroSilhouetteFeature.DebugDisabled = !HeroSilhouetteFeature.DebugDisabled;

        // --- Setters (device probe) ---------------------------------------------------------------------------

        /// <summary>Canvas pixel ratio; 0 restores the loader's own value. Web player only.</summary>
        public void SetPixelRatio(float ratio)
        {
            if (!WebBrowserBridge.SupportsDevicePixelRatio) return;
            pixelRatio = Mathf.Max(0f, ratio);
            WebBrowserBridge.SetDevicePixelRatio(pixelRatio);
        }

        /// <summary>URP render scale of the 3D camera (the overlay UI keeps the canvas resolution).</summary>
        public void SetRenderScale(float scale)
        {
            var asset = CaptureRenderScaleAsset();
            if (asset != null) asset.renderScale = Mathf.Clamp(scale, 0.1f, 2f);
        }

        public void SetFloorMode(FloorMode mode)
        {
            if (!EnsureFloorClone()) return;
            floorMode = mode;
            // The floor may already be the quality service's copy with the grooves path on: the toggle property, not
            // the keyword, says whether the floor has relief.
            bool originalRelief = floorOriginal.HasProperty("_GroundRelief")
                ? floorOriginal.GetFloat("_GroundRelief") > 0.5f
                : floorOriginal.IsKeywordEnabled(ReliefKeyword);
            SetKeyword(floorClone, ReliefKeyword, floorMode == FloorMode.Full && originalRelief);
            SetKeyword(floorClone, GroovesKeyword, floorMode == FloorMode.Grooves && originalRelief);
            SetKeyword(floorClone, FlatKeyword, floorMode == FloorMode.Flat);
            // The copy may come from the baked floor: these modes draw it per pixel.
            SetKeyword(floorClone, BakedKeyword, false);
        }

        /// <summary>One local keyword of the floor material copy: shader experiment variants for measurements.</summary>
        public void SetFloorKeyword(string keyword, bool on)
        {
            if (string.IsNullOrEmpty(keyword) || !EnsureFloorClone()) return;
            SetKeyword(floorClone, keyword, on);
        }

        public void SetFloorLast(bool last)
        {
            if (!EnsureFloorClone()) return;
            floorLast = last;
            floorClone.renderQueue = floorLast ? FloorLastQueue : floorOriginal.renderQueue;
        }

        public void SetShadows(bool on)
        {
            Light light = ResolveSun();
            if (light == null) return;
            shadowsOn = on;
            light.shadows = shadowsOn ? sunOriginalShadows : LightShadows.None;
        }

        /// <summary>Sun shadow map size (256..4096) of the active URP asset.</summary>
        public void SetShadowResolution(int size)
        {
            var asset = CaptureShadowAsset();
            if (asset != null) asset.mainLightShadowmapResolution = Mathf.Clamp(Mathf.ClosestPowerOfTwo(size), 256, 4096);
        }

        /// <summary>Sun shadow distance in metres of the active URP asset.</summary>
        public void SetShadowDistance(float metres)
        {
            var asset = CaptureShadowAsset();
            if (asset != null) asset.shadowDistance = Mathf.Max(1f, metres);
        }

        public void SetDecor(bool on)
        {
            decorOn = on;
            var decor = Object.FindAnyObjectByType<ArenaDecorationRenderer>();
            if (decor != null) decor.enabled = decorOn;
        }

        public void SetPost(bool on)
        {
            if (!CaptureCamera()) return;
            postOn = on;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = postOn && cameraOriginalPost;
        }

        public void SetHdr(bool on)
        {
            if (!CaptureCamera()) return;
            hdrOn = on;
            camera.allowHDR = hdrOn && cameraOriginalHdr;
        }

        public void SetOutline(bool on) => VoxelOutlineFeature.DebugDisabled = !on;
        public void SetSilhouette(bool on) => HeroSilhouetteFeature.DebugDisabled = !on;

        /// <summary>Most local lights the shaders loop over (hero, boss, effects, lanterns).</summary>
        public void SetLightCap(int count) => LocalLightService.LightCap = count;

        public void SetBloom(bool on)
        {
            if (CaptureBloom()) bloom.active = on && bloomOriginalActive;
        }

        public void SetBloomQuarter(bool quarter)
        {
            if (!CaptureBloom()) return;
            bloom.downscale.overrideState = true;
            bloom.downscale.value = quarter ? BloomDownscaleMode.Quarter : BloomDownscaleMode.Half;
        }

        public void SetBloomIterations(int iterations)
        {
            if (!CaptureBloom()) return;
            bloom.maxIterations.overrideState = true;
            bloom.maxIterations.value = Mathf.Clamp(iterations, 2, 8);
        }

        public void SetBloomHighQuality(bool on)
        {
            if (!CaptureBloom()) return;
            bloom.highQualityFiltering.overrideState = true;
            bloom.highQualityFiltering.value = on;
        }

        /// <summary>Bloom settings now, or null without a Bloom override in the scene volumes.</summary>
        public string BloomStatus => CaptureBloom()
            ? $"{(bloom.active ? "on" : "off")} {bloom.downscale.value} it{bloom.maxIterations.value} hq{(bloom.highQualityFiltering.value ? 1 : 0)} thr{bloom.threshold.value:0.##}"
            : null;

        /// <summary>
        /// Hides (forceRenderingOff) every renderer whose material uses a shader with this name, or shows them again.
        /// Renderers that appear later are not affected: freeze the scene first. Returns how many changed.
        /// </summary>
        public int SetShaderHidden(string shaderName, bool hidden)
        {
            if (string.IsNullOrEmpty(shaderName)) return 0;
            int changed = 0;
            if (!hidden)
            {
                for (int i = hiddenRenderers.Count - 1; i >= 0; i--)
                {
                    Renderer r = hiddenRenderers[i];
                    if (r == null) { hiddenRenderers.RemoveAt(i); continue; }
                    if (!UsesShader(r, shaderName)) continue;
                    r.forceRenderingOff = false;
                    hiddenRenderers.RemoveAt(i);
                    changed++;
                }
                return changed;
            }

            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r.forceRenderingOff || !UsesShader(r, shaderName)) continue;
                r.forceRenderingOff = true;
                hiddenRenderers.Add(r);
                changed++;
            }
            return changed;
        }

        /// <summary>Visible renderers grouped by shader name: "name=count;..." (what covers the screen now).</summary>
        public string VisibleShaderCounts()
        {
            var counts = new Dictionary<string, int>();
            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (!r.isVisible || r.forceRenderingOff) continue;
                Material m = r.sharedMaterial;
                string name = m != null && m.shader != null ? m.shader.name : "(none)";
                counts.TryGetValue(name, out int n);
                counts[name] = n + 1;
            }
            var sb = new System.Text.StringBuilder();
            foreach (var pair in counts) sb.Append(pair.Key).Append('=').Append(pair.Value).Append(';');
            return sb.ToString();
        }

        /// <summary>
        /// Visible renderers whose shader name contains <paramref name="shaderFilter"/> (empty = all), grouped by mesh
        /// name, the most frequent first: "total visible: mesh=count;...". Tells what a shader's renderers are.
        /// </summary>
        public string VisibleMeshCounts(string shaderFilter, int top)
        {
            var counts = new Dictionary<string, int>();
            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            int total = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (!r.enabled || !r.isVisible || r.forceRenderingOff) continue;
                Material m = r.sharedMaterial;
                string shader = m != null && m.shader != null ? m.shader.name : "(none)";
                if (!string.IsNullOrEmpty(shaderFilter) &&
                    shader.IndexOf(shaderFilter, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                string key = MeshName(r);
                counts.TryGetValue(key, out int n);
                counts[key] = n + 1;
                total++;
            }
            var list = new List<KeyValuePair<string, int>>(counts);
            list.Sort((x, y) => y.Value.CompareTo(x.Value));
            var sb = new System.Text.StringBuilder();
            sb.Append(total).Append(" visible: ");
            for (int i = 0; i < list.Count && i < top; i++) sb.Append(list[i].Key).Append('=').Append(list[i].Value).Append(';');
            return sb.ToString();
        }

        /// <summary>
        /// Hides every renderer whose mesh or object name contains <paramref name="filter"/> (<c>hidden = false</c>
        /// brings back everything hidden this way). Renderers spawned later are not affected: use on a frozen scene.
        /// </summary>
        public int SetMeshHidden(string filter, bool hidden)
        {
            int changed = 0;
            if (!hidden)
            {
                for (int i = 0; i < meshHiddenRenderers.Count; i++)
                {
                    if (meshHiddenRenderers[i] == null) continue;
                    meshHiddenRenderers[i].forceRenderingOff = false;
                    changed++;
                }
                meshHiddenRenderers.Clear();
                return changed;
            }
            if (string.IsNullOrEmpty(filter)) return 0;
            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r.forceRenderingOff || MeshName(r).IndexOf(filter, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                r.forceRenderingOff = true;
                meshHiddenRenderers.Add(r);
                changed++;
            }
            return changed;
        }

        /// <summary>"mesh@object" without "(Clone)": the mesh says what is drawn, the object whose pool it came from.</summary>
        private static string MeshName(Renderer r)
        {
            Mesh mesh = null;
            if (r is SkinnedMeshRenderer skinned) mesh = skinned.sharedMesh;
            else if (r.TryGetComponent(out MeshFilter filter)) mesh = filter.sharedMesh;
            Transform owner = r.transform.parent != null && r.transform.parent.parent != null ? r.transform.parent : r.transform;
            string ownerName = owner.name.Replace("(Clone)", string.Empty).Trim();
            return (mesh != null ? mesh.name : r.GetType().Name) + "@" + ownerName;
        }

        /// <summary>Turns the screen-space overlay canvases (HUD, modals) off or back on, except <paramref name="keep"/>.</summary>
        public void SetHud(bool on, Canvas keep = null)
        {
            if (on)
            {
                for (int i = 0; i < hiddenCanvases.Count; i++) if (hiddenCanvases[i] != null) hiddenCanvases[i].enabled = true;
                hiddenCanvases.Clear();
                return;
            }
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            for (int i = 0; i < canvases.Length; i++)
            {
                Canvas c = canvases[i];
                if (c == keep || !c.isRootCanvas || !c.enabled || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                c.enabled = false;
                hiddenCanvases.Add(c);
            }
        }

        /// <summary>Undoes every switch: call when the menu goes away (scene unload).</summary>
        public void RestoreAll()
        {
            // Back to the ratio the quality service settled on (it may have capped the loader's), else the loader's.
            if (pixelRatio > 0f) WebBrowserBridge.SetDevicePixelRatio(GraphicsQualityService.Current != null
                ? GraphicsQualityService.Current.PixelRatio : 0f);
            pixelRatioIndex = 0;
            pixelRatio = 0f;

            if (scaledAsset != null) scaledAsset.renderScale = originalRenderScale;
            scaledAsset = null;
            renderScaleIndex = 0;

            if (shadowAsset != null)
            {
                shadowAsset.mainLightShadowmapResolution = originalShadowResolution;
                shadowAsset.shadowDistance = originalShadowDistance;
            }
            shadowAsset = null;

            if (floorRenderer != null && floorOriginal != null) floorRenderer.sharedMaterial = floorOriginal;
            if (floorClone != null) Object.Destroy(floorClone);
            floorRenderer = null;
            floorOriginal = null;
            floorClone = null;
            floorMode = FloorMode.Full;
            floorLast = false;

            if (sun != null) sun.shadows = sunOriginalShadows;
            sun = null;
            shadowsOn = true;

            if (!decorOn)
            {
                var decor = Object.FindAnyObjectByType<ArenaDecorationRenderer>();
                if (decor != null) decor.enabled = true;
            }
            decorOn = true;

            if (cameraCaptured && camera != null)
            {
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = cameraOriginalPost;
                camera.allowHDR = cameraOriginalHdr;
            }
            cameraCaptured = false;
            camera = null;
            postOn = true;
            hdrOn = true;

            if (bloomCaptured && bloom != null)
            {
                bloom.active = bloomOriginalActive;
                bloom.downscale.value = bloomOriginalDownscale;
                bloom.maxIterations.value = bloomOriginalIterations;
                bloom.highQualityFiltering.value = bloomOriginalHighQuality;
            }
            bloomCaptured = false;
            bloom = null;

            for (int i = 0; i < hiddenRenderers.Count; i++) if (hiddenRenderers[i] != null) hiddenRenderers[i].forceRenderingOff = false;
            hiddenRenderers.Clear();
            SetMeshHidden(null, false);
            SetHud(true);

            LocalLightService.LightCap = LocalLightService.MaxLights;
            VoxelOutlineFeature.DebugDisabled = false;
            HeroSilhouetteFeature.DebugDisabled = false;
        }

        // --- Helpers ------------------------------------------------------------------------------------------

        private float CurrentRenderScale()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            return asset != null ? asset.renderScale : 1f;
        }

        private UniversalRenderPipelineAsset CaptureRenderScaleAsset()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null) return null;
            if (scaledAsset != asset)
            {
                if (scaledAsset != null) scaledAsset.renderScale = originalRenderScale;
                scaledAsset = asset;
                originalRenderScale = asset.renderScale;
            }
            return asset;
        }

        private UniversalRenderPipelineAsset CaptureShadowAsset()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null) return null;
            if (shadowAsset != asset)
            {
                if (shadowAsset != null)
                {
                    shadowAsset.mainLightShadowmapResolution = originalShadowResolution;
                    shadowAsset.shadowDistance = originalShadowDistance;
                }
                shadowAsset = asset;
                originalShadowResolution = asset.mainLightShadowmapResolution;
                originalShadowDistance = asset.shadowDistance;
            }
            return asset;
        }

        private bool CaptureBloom()
        {
            if (bloomCaptured && bloom != null) return true;
            var volumes = Object.FindObjectsByType<Volume>(FindObjectsSortMode.None);
            for (int i = 0; i < volumes.Length; i++)
            {
                if (!volumes[i].isActiveAndEnabled || volumes[i].sharedProfile == null) continue;
                // .profile is a per-volume runtime copy, so the asset stays untouched.
                if (!volumes[i].profile.TryGet(out Bloom found)) continue;
                bloom = found;
                bloomOriginalActive = found.active;
                bloomOriginalDownscale = found.downscale.value;
                bloomOriginalIterations = found.maxIterations.value;
                bloomOriginalHighQuality = found.highQualityFiltering.value;
                bloomCaptured = true;
                return true;
            }
            return false;
        }

        private static bool UsesShader(Renderer renderer, string shaderName)
        {
            Material m = renderer.sharedMaterial;
            return m != null && m.shader != null && m.shader.name == shaderName;
        }

        private bool EnsureFloorClone()
        {
            if (floorClone != null && floorRenderer != null) return true;

            var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material material = renderers[i].sharedMaterial;
                if (material == null || material.shader == null || material.shader.name != ShaderName) continue;
                floorRenderer = renderers[i];
                floorOriginal = material;
                floorClone = new Material(material) { name = material.name + "_DebugToggles" };
                floorRenderer.sharedMaterial = floorClone;
                return true;
            }
            return false;
        }

        private Light ResolveSun()
        {
            if (sun != null) return sun;
            sun = RenderSettings.sun;
            if (sun == null)
            {
                var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i].type == LightType.Directional && lights[i].isActiveAndEnabled)
                    {
                        sun = lights[i];
                        break;
                    }
                }
            }
            if (sun != null) sunOriginalShadows = sun.shadows;
            return sun;
        }

        private bool CaptureCamera()
        {
            if (cameraCaptured && camera != null) return true;
            camera = Camera.main;
            if (camera == null) return false;
            cameraOriginalPost = camera.GetUniversalAdditionalCameraData().renderPostProcessing;
            cameraOriginalHdr = camera.allowHDR;
            cameraCaptured = true;
            return true;
        }

        private static void SetKeyword(Material material, string keyword, bool enabled)
        {
            if (enabled) material.EnableKeyword(keyword);
            else material.DisableKeyword(keyword);
        }
    }
}
#endif
