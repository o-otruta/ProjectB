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
    /// post-processing, Bloom settings, any volume override, the grading mode and LUT size, HDR, outline and hero silhouette passes, the local light cap, renderers by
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

        /// <summary>A volume override as the profile had it before the first switch (bloom parameters too).</summary>
        private sealed class VolumeOriginal
        {
            public VolumeComponent Component;
            public bool Active;
            public bool HasBloom;
            public bool DownscaleOverride, IterationsOverride, HighQualityOverride;
            public BloomDownscaleMode Downscale;
            public int Iterations;
            public bool HighQuality;

            public void Restore()
            {
                if (Component == null) return;
                Component.active = Active;
                if (!HasBloom || !(Component is Bloom b)) return;
                b.downscale.overrideState = DownscaleOverride;
                b.downscale.value = Downscale;
                b.maxIterations.overrideState = IterationsOverride;
                b.maxIterations.value = Iterations;
                b.highQualityFiltering.overrideState = HighQualityOverride;
                b.highQualityFiltering.value = HighQuality;
            }
        }

        private struct DepthOriginal
        {
            public UniversalRendererData Data;
            public DepthFormat Format;
        }

        // Above the lighting preset's grading volume (10) and anything an event adds.
        private const float ProbeVolumePriority = 1000f;

        private readonly List<VolumeOriginal> volumeOriginals = new List<VolumeOriginal>();
        private Volume probeVolume;
        private VolumeProfile probeProfile;
        private readonly List<DepthOriginal> depthOriginals = new List<DepthOriginal>();
        private UniversalRenderPipelineAsset gradingAsset;
        private ColorGradingMode originalGradingMode;
        private int originalLutSize;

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

        /// <summary>One float of the floor material copy (e.g. _HaloLight 0): what a shader term costs.</summary>
        public void SetFloorFloat(string property, float value)
        {
            if (string.IsNullOrEmpty(property) || !EnsureFloorClone()) return;
            floorClone.SetFloat(property, value);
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

        /// <summary>Bloom off (intensity 0 in the probe's top-priority volume) or back as the profiles have it.</summary>
        public void SetBloom(bool on) => SetEffectOff(nameof(Bloom), !on);

        public void SetBloomQuarter(bool quarter)
        {
            ForEachBloom(b =>
            {
                b.downscale.overrideState = true;
                b.downscale.value = quarter ? BloomDownscaleMode.Quarter : BloomDownscaleMode.Half;
            });
        }

        public void SetBloomIterations(int iterations)
        {
            ForEachBloom(b =>
            {
                b.maxIterations.overrideState = true;
                b.maxIterations.value = Mathf.Clamp(iterations, 2, 8);
            });
        }

        public void SetBloomHighQuality(bool on)
        {
            ForEachBloom(b =>
            {
                b.highQualityFiltering.overrideState = true;
                b.highQualityFiltering.value = on;
            });
        }

        /// <summary>
        /// Switches a post effect off (class name, case ignored: Bloom, Vignette, Tonemapping, ChromaticAberration…) by
        /// an override with zero strength (tonemapping: mode None) in a runtime volume above every other one, or back on
        /// by removing that override. Turning the scene's overrides inactive would not do: ProjectB_PostFX is also URP's
        /// default volume profile, and the stack falls back to the same values. Returns what happened.
        /// </summary>
        public string SetEffectOff(string typeName, bool off)
        {
            System.Type type = FindVolumeComponentType(typeName);
            if (type == null) return "unknown override " + typeName;
            VolumeProfile profile = EnsureProbeVolume();
            if (!off)
            {
                if (profile.Has(type)) profile.Remove(type);
                profile.isDirty = true;
                return typeName + " back";
            }

            VolumeComponent component = profile.Has(type) ? profile.components.Find(c => c.GetType() == type) : profile.Add(type);
            if (component is Tonemapping tonemapping)
            {
                tonemapping.mode.Override(TonemappingMode.None);
            }
            else
            {
                var intensity = type.GetField("intensity")?.GetValue(component) as VolumeParameter<float>;
                if (intensity == null)
                {
                    profile.Remove(type);
                    return "no intensity to zero in " + type.Name;
                }
                intensity.Override(0f);
            }
            profile.isDirty = true;
            return type.Name + " off";
        }

        /// <summary>Registered volumes and their overrides: "name p&lt;priority&gt; w&lt;weight&gt;: Type Type(off)...; ..."</summary>
        public string VolumeComponentsStatus()
        {
            var sb = new System.Text.StringBuilder();
            Volume[] volumes = VolumeManager.instance.GetVolumes(~0);
            for (int i = 0; i < volumes.Length; i++)
            {
                if (volumes[i] == null || volumes[i].sharedProfile == null) continue;
                sb.Append(volumes[i].name).Append(" p").Append(volumes[i].priority.ToString("0.##"))
                    .Append(" w").Append(volumes[i].weight.ToString("0.##"))
                    .Append(volumes[i].isActiveAndEnabled ? "" : " (off)").Append(':');
                List<VolumeComponent> components = volumes[i].HasInstantiatedProfile()
                    ? volumes[i].profile.components
                    : volumes[i].sharedProfile.components;
                for (int c = 0; c < components.Count; c++)
                {
                    if (components[c] == null) continue;
                    sb.Append(' ').Append(components[c].GetType().Name).Append(components[c].active ? "" : "(off)");
                }
                sb.Append("; ");
            }
            return sb.ToString();
        }

        /// <summary>URP colour-grading LUT size (16–65) of the active pipeline asset.</summary>
        public void SetLutSize(int size)
        {
            var asset = CaptureGradingAsset();
            if (asset != null) asset.colorGradingLutSize = size;
        }

        /// <summary>
        /// URP colour-grading mode of the active pipeline asset: HDR bakes tonemapping into the LUT (per pixel only the
        /// LogC lookup is left), LDR tonemaps every pixel in the uber pass. A build strips the HDR variant of the uber
        /// shader unless some URP asset of the build grades in HDR.
        /// </summary>
        public void SetGradingMode(bool hdr)
        {
            var asset = CaptureGradingAsset();
            if (asset != null) asset.colorGradingMode = hdr ? ColorGradingMode.HighDynamicRange : ColorGradingMode.LowDynamicRange;
        }

        public string GradingStatus
        {
            get
            {
                var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                return asset == null ? "no URP asset" : $"{asset.colorGradingMode} lut {asset.colorGradingLutSize}";
            }
        }

        /// <summary>
        /// Depth-stencil format of the camera's intermediate attachment in every renderer of the active URP asset:
        /// Default is D32 float + stencil on WebGL (8 bytes a pixel), Depth_24_Stencil_8 half of it.
        /// </summary>
        public string SetDepthAttachmentFormat(DepthFormat format)
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null) return "no URP asset";
            System.ReadOnlySpan<ScriptableRendererData> list = asset.rendererDataList;
            int changed = 0;
            for (int i = 0; i < list.Length; i++)
            {
                if (!(list[i] is UniversalRendererData data)) continue;
                bool known = false;
                for (int k = 0; k < depthOriginals.Count; k++) known |= depthOriginals[k].Data == data;
                if (!known) depthOriginals.Add(new DepthOriginal { Data = data, Format = data.depthAttachmentFormat });
                data.depthAttachmentFormat = format;
                changed++;
            }
            return $"{format} on {changed} renderer(s)";
        }

        /// <summary>Bloom as the camera's volume stack resolves it now (all volumes blended), or null without one.</summary>
        public string BloomStatus
        {
            get
            {
                Bloom b = VolumeManager.instance.stack?.GetComponent<Bloom>();
                if (b == null) return null;
                return $"{(b.IsActive() ? "on" : "off")} {b.downscale.value} it{b.maxIterations.value} " +
                       $"hq{(b.highQualityFiltering.value ? 1 : 0)} thr{b.threshold.value:0.##} int{b.intensity.value:0.##}";
            }
        }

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

            for (int i = 0; i < volumeOriginals.Count; i++) volumeOriginals[i].Restore();
            volumeOriginals.Clear();
            if (probeVolume != null) Object.Destroy(probeVolume.gameObject);
            if (probeProfile != null) Object.Destroy(probeProfile);
            probeVolume = null;
            probeProfile = null;

            for (int i = 0; i < depthOriginals.Count; i++)
                if (depthOriginals[i].Data != null) depthOriginals[i].Data.depthAttachmentFormat = depthOriginals[i].Format;
            depthOriginals.Clear();

            if (gradingAsset != null)
            {
                gradingAsset.colorGradingMode = originalGradingMode;
                gradingAsset.colorGradingLutSize = originalLutSize;
            }
            gradingAsset = null;

            for (int i = 0; i < hiddenRenderers.Count; i++) if (hiddenRenderers[i] != null) hiddenRenderers[i].forceRenderingOff = false;
            hiddenRenderers.Clear();
            SetMeshHidden(null, false);
            SetHud(true);

            LocalLightService.LightCap = LocalLightService.MaxLights;
            LocalLightService.CullToFrame = true;
            ArenaDecorationRenderer.GrassShare = GraphicsQualityService.Current != null
                ? GraphicsQualityService.Current.CurrentState.GrassShare : 1f;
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

        private VolumeProfile EnsureProbeVolume()
        {
            if (probeVolume != null) return probeProfile;
            probeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            probeProfile.name = "Probe Overrides";
            var go = new GameObject("Probe Volume Overrides") { hideFlags = HideFlags.DontSave };
            probeVolume = go.AddComponent<Volume>();
            probeVolume.isGlobal = true;
            probeVolume.priority = ProbeVolumePriority;
            probeVolume.sharedProfile = probeProfile;
            return probeProfile;
        }

        private static System.Type FindVolumeComponentType(string typeName)
        {
            System.Type[] types = VolumeManager.instance.baseComponentTypeArray;
            for (int i = 0; types != null && i < types.Length; i++)
                if (string.Equals(types[i].Name, typeName, System.StringComparison.OrdinalIgnoreCase)) return types[i];
            return null;
        }

        private UniversalRenderPipelineAsset CaptureGradingAsset()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null) return null;
            if (gradingAsset != asset)
            {
                if (gradingAsset != null)
                {
                    gradingAsset.colorGradingMode = originalGradingMode;
                    gradingAsset.colorGradingLutSize = originalLutSize;
                }
                gradingAsset = asset;
                originalGradingMode = asset.colorGradingMode;
                originalLutSize = asset.colorGradingLutSize;
            }
            return asset;
        }

        /// <summary>Remembers the profile's own state of an override the first time it is switched; returns it.</summary>
        private VolumeOriginal RememberVolumeComponent(VolumeComponent component)
        {
            for (int i = 0; i < volumeOriginals.Count; i++)
                if (volumeOriginals[i].Component == component) return volumeOriginals[i];
            var original = new VolumeOriginal { Component = component, Active = component.active };
            if (component is Bloom b)
            {
                original.HasBloom = true;
                original.DownscaleOverride = b.downscale.overrideState;
                original.Downscale = b.downscale.value;
                original.IterationsOverride = b.maxIterations.overrideState;
                original.Iterations = b.maxIterations.value;
                original.HighQualityOverride = b.highQualityFiltering.overrideState;
                original.HighQuality = b.highQualityFiltering.value;
            }
            volumeOriginals.Add(original);
            return original;
        }

        /// <summary>Every Bloom override of every registered volume (runtime copies), remembered for RestoreAll.</summary>
        private void ForEachBloom(System.Action<Bloom> change)
        {
            Volume[] volumes = VolumeManager.instance.GetVolumes(~0);
            for (int i = 0; i < volumes.Length; i++)
            {
                // Reading .profile instantiates a copy: the probe's own volume must keep using probeProfile.
                if (volumes[i] == null || volumes[i] == probeVolume || !volumes[i].isActiveAndEnabled ||
                    volumes[i].sharedProfile == null) continue;
                if (!volumes[i].profile.TryGet(out Bloom b)) continue;
                RememberVolumeComponent(b);
                change(b);
            }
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
