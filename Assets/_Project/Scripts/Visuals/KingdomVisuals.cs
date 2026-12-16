using Crashverse.Core;
using Crashverse.Perf;
using Crashverse.VFX;
using UnityEngine;

namespace Crashverse.Visuals
{
    /// <summary>
    /// Season 1 "Kingdom of Ironvale" look (Phase 1, design/Season1_KingStory_v1.md): wires the presentation layer into a run through
    /// two hooks — ArenaBuilder.PostBuild (lighting, sky, hide the greybox island renderers; colliders stay) and GameplayDirector.RunBuilt
    /// (ocean/island/deck/horizon, the navy-and-gold cannon, royal re-theme of the structure, pooled VFX director, hidden core).
    /// Presentation integration with one intentional gameplay feature: HiddenCore attaches a deterministic, seeded gameplay modifier to campaign structures. The simulation rules live in the Unity-free Meta layer; this class only binds the visual/runtime effects.
    /// </summary>
    public static class KingdomVisuals
    {
        public static bool Enabled = true;
        static VfxDirector _vfx;
        static bool _tideLit;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            if (!Enabled) return;
            ArenaBuilder.KingdomLook = true;
            ArenaBuilder.PostBuild -= OnArena; ArenaBuilder.PostBuild += OnArena;
            GameplayDirector.RunBuilt -= OnRun; GameplayDirector.RunBuilt += OnRun;
            HiddenCore.Vfx = () => _vfx;
        }

        static void OnArena(ArenaBuilder a)
        {
            foreach (var n in new[] { "FloatingIsland", "IslandRock", "WreckerPad" })
            {
                var t = a.transform.Find(n); if (t == null) continue;
                foreach (var r in t.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            }
            Lighting();
        }

        /// <summary>Warm late-morning sun from behind-left of the cannon, cool sky fill, deeper shade (concept art look).</summary>
        public static void Lighting()
        {
            var sun = RenderSettings.sun;
            if (sun != null)
            {
                sun.color = new Color(1f, 0.86f, 0.64f); sun.intensity = 2.0f; // PM b20 QA: warmer, sunnier
                sun.transform.rotation = Quaternion.Euler(40f, 65f, 0f); sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.85f; sun.shadowBias = 0.04f; sun.shadowNormalBias = 0.3f;
            }
            foreach (var l in Object.FindObjectsOfType<Light>()) if (l.name == "RimLight") { l.intensity = 0.25f; l.color = new Color(0.75f, 0.85f, 1f); }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.46f, 0.62f, 0.88f);
            RenderSettings.ambientEquatorColor = new Color(0.70f, 0.63f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.30f, 0.25f, 0.18f);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = KingdomMaterials.HorizonColor; RenderSettings.fogStartDistance = 55f; RenderSettings.fogEndDistance = 380f; // atmospheric haze over the far islands
            var sky = KingdomMaterials.Sky;
            // skybox does not depend on the camera existing yet (PostBuild can run before the run camera is created); the run hook
            // re-applies the clear flags on every camera (SkyOnCameras)
            if (sky != null) RenderSettings.skybox = sky;
            SkyOnCameras();
            var shSky = Shader.Find("Crashverse/SkyPano");
            Debug.Log($"[KingdomSky] sky={(sky != null ? sky.shader.name : "null")} shader={(shSky != null ? (shSky.isSupported ? "ok" : "unsupported") : "missing")} tex={(Resources.Load<Texture2D>("Kingdom/Textures/T_K_Sky") != null)} cam={(Camera.main != null ? Camera.main.name + ":" + Camera.main.clearFlags : "none")}");
            Mood(false);
        }

        /// <summary>Hard level / Daily Boss: stormy dusk over the King's palace (L10 concept) — darker sky and sea, navy fog.</summary>
        static void SkyOnCameras()
        {
            if (RenderSettings.skybox == null || KingdomMaterials.Sky == null) return;
            foreach (var c in Camera.allCameras) if (c != null && c.cameraType == CameraType.Game && c.targetTexture == null && c.clearFlags != CameraClearFlags.Depth && c.clearFlags != CameraClearFlags.Nothing) c.clearFlags = CameraClearFlags.Skybox;
        }

        static void Mood(bool dark)
        {
            var sky = KingdomMaterials.Sky; var w = KingdomMaterials.Water;
            var hz = dark ? new Color(0.30f, 0.33f, 0.42f) : KingdomMaterials.HorizonColor;
            if (sky != null) { sky.SetFloat("_Exposure", dark ? 0.6f : 1.12f); sky.SetColor("_HorizonColor", hz); }
            if (w != null)
            {
                w.SetColor("_HorizonColor", hz);
                w.SetColor("_ShallowColor", dark ? new Color(0.10f, 0.42f, 0.45f) : new Color(0.08f, 0.93f, 0.82f)); // PM b20 QA: more saturated lagoon
                w.SetColor("_MidColor", dark ? new Color(0.04f, 0.25f, 0.36f) : new Color(0.0f, 0.66f, 0.88f));
                w.SetColor("_DeepColor", dark ? new Color(0.02f, 0.10f, 0.22f) : new Color(0.0f, 0.33f, 0.74f));
                w.SetFloat("_WaveAmp", dark ? 0.22f : 0.12f);
            }
            if (dark) { RenderSettings.fogColor = hz; RenderSettings.fogStartDistance = 45f; RenderSettings.fogEndDistance = 300f; }
        }

        /// <summary>Crack decals + hit flash on every structure piece, including the dressed architecture meshes (DamageFeedback is
        /// otherwise only attached when CRASHVERSE_VFX_DAMAGE is defined). The crack mask is the shipped T_CrackMask_Wedge.</summary>
        static void WireDamage(System.Collections.Generic.IReadOnlyList<Crashverse.Destruction.DestructibleBlock> blocks)
        {
            var set = VfxAssetSet.Load(); var mask = set != null ? set.crackMask : null;
            foreach (var b in blocks)
            {
                if (b == null || b.indestructible || b.role == "island") continue;
                var fb = b.GetComponent<DamageFeedback>(); if (fb == null) fb = b.gameObject.AddComponent<DamageFeedback>();
                fb.renderers = b.GetComponentsInChildren<Renderer>(false); fb.crackMask = mask;
                int mk = b.material != null ? (int)b.material.kind : 0;
                fb.material = (VfxMaterial)Crashverse.Gameplay.PieceIds.VfxMaterialOf(mk, b.isSteelJoint, b.explosive);
                fb.Register(Crashverse.Gameplay.PieceIds.Of(b.blockId));
                fb.ResetFeedback();
            }
        }

        /// <summary>L1 v2 scene: the sea sits at y -1 so the grey-box island floor (top y 0, colliders only) drops under it and debris
        /// leaving the rocks falls into the lagoon; the far cliffs, castle and waterfall stand ~400 m out, so the haze starts later and
        /// the far clip reaches past them.</summary>
        static void TideScene(bool tide, bool dark)
        {
            // the arena may outlive one run: always set the floor height and haze from scratch
            var arena = Object.FindObjectOfType<ArenaBuilder>();
            if (arena != null) { var fi = arena.transform.Find("FloatingIsland"); if (fi != null) fi.localPosition = new Vector3(fi.localPosition.x, tide ? -1.5f : 0f, fi.localPosition.z); }
            if (!tide) { if (!dark) { RenderSettings.fogStartDistance = 55f; RenderSettings.fogEndDistance = 380f; } return; }
            RenderSettings.fogStartDistance = 150f; RenderSettings.fogEndDistance = 1100f;
            _tideLit = true;
            // PM b22 QA: neutral bright daylight with contrast (the warm kingdom rig washed L1 out orange)
            var sun = RenderSettings.sun;
            if (sun != null) { sun.color = new Color(1f, 0.97f, 0.92f); sun.intensity = 1.45f; sun.transform.rotation = Quaternion.Euler(42f, 55f, 0f); sun.shadowStrength = 0.9f; }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.40f, 0.50f, 0.66f);
            RenderSettings.ambientEquatorColor = new Color(0.38f, 0.39f, 0.40f);
            RenderSettings.ambientGroundColor = new Color(0.16f, 0.15f, 0.14f);
            foreach (var l in Object.FindObjectsOfType<Light>()) if (l.name == "RimLight") { l.intensity = 0.15f; l.color = new Color(0.8f, 0.88f, 1f); }
            foreach (var c in Camera.allCameras) if (c != null && c.cameraType == CameraType.Game && c.targetTexture == null) c.farClipPlane = Mathf.Max(c.farClipPlane, 1300f);
            if (Camera.main != null) Camera.main.farClipPlane = Mathf.Max(Camera.main.farClipPlane, 1300f);
        }

        static void OnRun(GameObject root, GameSession s, Crashverse.Weapons.WreckerBuilder wb, RunContext ctx)
        {
            if (root == null || s == null) return;
            RuntimeMeshCleanup.Attach(root.transform);
            string levelId = ctx?.level != null ? ctx.level.id : (ctx != null && ctx.mode == RunMode.DailyBoss ? "dailyboss" : "");
            bool dark = ctx != null && (ctx.IsHard || ctx.mode == RunMode.DailyBoss);
            bool palace = levelId != null && levelId.Contains("l10");
            if (_tideLit) { _tideLit = false; Lighting(); } // the previous run was L1's neutral daylight: back to the kingdom rig
            Mood(dark || palace); SkyOnCameras();
            Debug.Log($"[KingdomSky] run: skybox={(RenderSettings.skybox != null ? RenderSettings.skybox.name : "null")} cam={(Camera.main != null ? Camera.main.name + ":" + Camera.main.clearFlags : "none")}");
            if (palace && !dark && RenderSettings.sun != null) { RenderSettings.sun.intensity = 1.2f; RenderSettings.sun.color = new Color(0.85f, 0.88f, 1f); }
            try
            {
                var region = ctx != null && ctx.mode == RunMode.DailyBoss ? KingdomRegion.Quarry :
                    ctx?.level == null || ctx.level.number <= 3 ? KingdomRegion.Harbour :
                    ctx.level.number <= 6 ? KingdomRegion.MillFields :
                    ctx.level.number == 7 ? KingdomRegion.Clocktower :
                    ctx.level.number == 8 ? KingdomRegion.RoyalMarket :
                    ctx.level.number == 9 ? KingdomRegion.SeaWallBeacon : KingdomRegion.CrownRock;
                bool tide = s.builder != null && TideWatchtower.Matches(s.builder.Blocks); // L1 v2 (design/L01_v2_spec.md)
                TideScene(tide, dark || palace);
                KingdomFx.LightSmoke = tide; // b32: L1 smoke light grey, no dark soot puffs
                if (tide) { KingdomTheme.Mound = default; TideWatchtower.Apply(s.builder.Blocks); }
                else if (s.builder != null) KingdomTheme.Apply(s.builder.Blocks, levelId); // first: the environment plants foliage on KingdomTheme.Mound
                else KingdomTheme.Mound = default;
                KingdomEnvironment.Build(root.transform, wb != null ? wb.transform.position : new Vector3(-20f, 0f, 0f), s.structureBase, palace, dark, region, GameplayDirector.StructureBounds(s, s.structureBase), tide);
                var camRules = s.builder != null && wb != null ? Crashverse.Meta.CannonCameraRules.For(wb.transform.position, GameplayDirector.StructureBounds(s, s.structureBase)) : Crashverse.Meta.CannonCameraRules.Default;
                var visualMuzzle = tide || camRules.goalPose ? CannonDresser.DressGoal(wb) : CannonDresser.Dress(wb, camRules.cannonScale);
                if (visualMuzzle == null && (tide || camRules.goalPose)) visualMuzzle = CannonDresser.Dress(wb, camRules.cannonScale);

                var go = new GameObject("VfxDirector"); go.SetActive(false); go.transform.SetParent(root.transform, false);
                _vfx = go.AddComponent<VfxDirector>();
                // Honour the player's selected Low / Mid / High profile. Memory-based guessing silently ignored
                // the High tier and could spend a Mid-tier particle budget after the player selected Low.
                _vfx.tier = QualityController.FeelTier;
                _vfx.muzzleSocket = visualMuzzle != null ? visualMuzzle : (wb != null ? wb.projectileSpawn : null);
                go.SetActive(true);

                var fx = KingdomFx.Create(root.transform, _vfx.tier == Crashverse.Feel.QualityTier.Low);
                if (fx != null && s.builder != null) fx.Watch(s.builder.Blocks);
                if (s.builder != null) WireDamage(s.builder.Blocks);

                if (ctx != null && ctx.mode == RunMode.Campaign && s.builder != null && !tide) // L1's target is its visible crystal
                    HiddenCore.Attach(s.builder.Blocks, ctx.seed, levelId, root.transform);
            }
            catch (System.Exception e) { Debug.LogError("[Kingdom] run dressing failed: " + e); }
        }
    }
}
