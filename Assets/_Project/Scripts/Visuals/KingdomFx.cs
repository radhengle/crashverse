using System.Collections.Generic;
using Crashverse.Destruction;
using Crashverse.VFX;
using UnityEngine;
using UnityEngine.Rendering;

namespace Crashverse.Visuals
{
    /// <summary>
    /// Season 1 destruction dressing (concept art: flying planks, sparks, fire and smoke). Six pooled world-space particle systems on the
    /// shipped Crashverse/VfxParticle sheets: flying plank chunks (mesh particles, no rigidbodies so the sim never sees them), sparks,
    /// fire, smoke plumes, a fireball and a ground shockwave ring. Pieces breaking emit bursts; some wood breaks keep burning a few
    /// seconds. The hidden core uses Core(): fireball + shockwave + sparks + a plank storm + a smoke column. Presentation only.
    /// Budget: ≤ 850 live particles, 7 draw calls, Low tier halves every count.
    /// </summary>
    public class KingdomFx : MonoBehaviour
    {
        public static KingdomFx Instance { get; private set; }
        /// <summary>PM b31 QA (b32): on L1 the big dark soot puffs (KingdomFx "Smoke") read as black chunks over the smash in the
        /// late frames; L1 uses light grey smoke instead and skips the soot. Set per level by KingdomVisuals.</summary>
        public static bool LightSmoke;
        ParticleSystem _planks, _sparks, _fire, _smoke, _ball, _ring, _blast, _glow, _core;
        struct Burn { public Vector3 at; public float until, next; public bool column; }
        readonly List<Burn> _burns = new List<Burn>();
        readonly List<Material> _ownedMaterials = new List<Material>();
        readonly List<Texture2D> _ownedTextures = new List<Texture2D>();
        float _scale = 1f; System.Random _rng = new System.Random(7);

        public static KingdomFx Create(Transform parent, bool low)
        {
            var a = VfxAssetSet.Load(); if (a == null || a.assets == null || a.assets.particleShader == null) return null;
            var go = new GameObject("KingdomFx"); go.transform.SetParent(parent, false);
            var fx = go.AddComponent<KingdomFx>(); fx._scale = low ? 0.5f : 1f; fx.Build(a.assets);
            if (LightSmoke && fx._smoke != null)
            {
                var sm = fx._smoke.colorOverLifetime; sm.color = Grad(new Color(0.80f, 0.79f, 0.77f), new Color(0.88f, 0.88f, 0.88f), 0.35f, 0f); // b33: thinner (lower alpha)
                var mr = fx._smoke.GetComponent<ParticleSystemRenderer>();
                if (mr != null && mr.sharedMaterial != null) { var m = mr.sharedMaterial; if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.85f, 0.84f, 0.82f, 0.7f)); if (m.HasProperty("_Color")) m.SetColor("_Color", new Color(0.85f, 0.84f, 0.82f, 0.7f)); }
            }
            Instance = fx; return fx;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            // Each gameplay run creates its own particle materials. Destroy them with the run to avoid
            // native material accumulation when players retry levels or move between campaign stages.
            foreach (var m in _ownedMaterials) if (m != null) Destroy(m);
            _ownedMaterials.Clear();
            foreach (var tx in _ownedTextures) if (tx != null) Destroy(tx);
            _ownedTextures.Clear();
        }

        Material Mat(VfxAssets a, Texture2D tex, bool add, Color tint, float intensity)
        {
            var m = new Material(a.particleShader) { name = "MK_Fx_" + (tex != null ? tex.name : "none") };
            _ownedMaterials.Add(m); // one runtime material per layer; release it when this run's environment is destroyed
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", tint); m.SetFloat("_Intensity", intensity);
            m.SetFloat("_SrcBlend", add ? 1f : 5f); m.SetFloat("_DstBlend", add ? 1f : 10f); m.SetFloat("_AlphaClip", add ? 0.02f : 0.06f);
            return m;
        }

        ParticleSystem Sys(string name, Material m, int max, float gravity, ParticleSystemRenderMode mode, bool flipbook)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = false; main.playOnAwake = false; main.duration = 1f; main.maxParticles = Mathf.Max(8, (int)(max * _scale));
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.gravityModifier = gravity; main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var em = ps.emission; em.enabled = false; var sh = ps.shape; sh.enabled = false;
            if (flipbook) { var tsa = ps.textureSheetAnimation; tsa.enabled = true; tsa.numTilesX = 4; tsa.numTilesY = 4; }
            var r = go.GetComponent<ParticleSystemRenderer>(); r.renderMode = mode; r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return ps;
        }

        void Build(VfxAssets a)
        {
            // flying plank chunks: real planks texture on stretched cubes
            _planks = Sys("Planks", KingdomMaterials.Planks, 160, 1.4f, ParticleSystemRenderMode.Mesh, false);
            var pr = _planks.GetComponent<ParticleSystemRenderer>(); var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pr.mesh = cube.GetComponent<MeshFilter>().sharedMesh; Destroy(cube);
            pr.shadowCastingMode = ShadowCastingMode.On;
            var pm = _planks.main; pm.startSize3D = true; pm.startRotation3D = true;
            var rot = _planks.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-8f, 8f); rot.y = new ParticleSystem.MinMaxCurve(-6f, 6f); rot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);

            // PM 17 Nov (b16 QA): additive sparks summed to white on the bright sky. The streaks are alpha-blended hot yellow -> deep orange
            // (keeps its colour on any background); the additive glow comes from a soft halo layer (_glow) kept below white.
            _sparks = Sys("Sparks", Mat(a, a.sparkStreak, false, Color.white, 1.35f), 220, 0.9f, ParticleSystemRenderMode.Stretch, false);
            var sr = _sparks.GetComponent<ParticleSystemRenderer>(); sr.velocityScale = 0.06f; sr.lengthScale = 1.5f; sr.sortingOrder = 3;
            var spc = _sparks.colorOverLifetime; spc.enabled = true; spc.color = Grad(new Color(1f, 0.88f, 0.35f), new Color(1f, 0.38f, 0.04f), 1f, 0f);
            var glowTex = SoftDot(); _ownedTextures.Add(glowTex);
            _glow = Sys("FireballHalo", Mat(a, glowTex, true, new Color(1f, 0.42f, 0.08f), 0.55f), 40, 0f, ParticleSystemRenderMode.Billboard, false);
            var gc = _glow.colorOverLifetime; gc.enabled = true; gc.color = Grad(new Color(1f, 0.6f, 0.2f), new Color(1f, 0.3f, 0.05f), 1f, 0f);
            var gs = _glow.sizeOverLifetime; gs.enabled = true; gs.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.25f));
            _glow.GetComponent<ParticleSystemRenderer>().sortingOrder = 0;
            _core = Sys("FireballHotCore", Mat(a, glowTex, false, Color.white, 1.8f), 40, 0f, ParticleSystemRenderMode.Billboard, false);
            var cc = _core.colorOverLifetime; cc.enabled = true;
            var cg = new Gradient();
            cg.SetKeys(new[] { new GradientColorKey(new Color(1f, 1f, 0.94f), 0f), new GradientColorKey(new Color(1f, 0.95f, 0.6f), 0.4f), new GradientColorKey(new Color(1f, 0.7f, 0.2f), 0.75f), new GradientColorKey(new Color(1f, 0.45f, 0.08f), 1f) }, // PM b20 QA: white-yellow hot core
                       new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.5f), new GradientAlphaKey(0f, 1f) });
            cc.color = cg;
            var cs = _core.sizeOverLifetime; cs.enabled = true; cs.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.7f, 1f, 1.2f));
            _core.GetComponent<ParticleSystemRenderer>().sortingOrder = 2;
            _fire = Sys("Fire", Mat(a, a.puffFlipbook, true, new Color(1f, 0.55f, 0.15f), 2.2f), 140, -0.15f, ParticleSystemRenderMode.Billboard, true);
            var fc = _fire.colorOverLifetime; fc.enabled = true; fc.color = Grad(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.25f, 0.05f), 1f, 0f);
            var fs = _fire.sizeOverLifetime; fs.enabled = true; fs.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.3f));
            _smoke = Sys("Smoke", Mat(a, a.puffFlipbook, false, new Color(0.30f, 0.29f, 0.28f, 0.85f), 1f), 220, -0.05f, ParticleSystemRenderMode.Billboard, true);
            var sc = _smoke.colorOverLifetime; sc.enabled = true; sc.color = Grad(new Color(0.35f, 0.33f, 0.31f), new Color(0.55f, 0.55f, 0.56f), 0.8f, 0f);
            var ss = _smoke.sizeOverLifetime; ss.enabled = true; ss.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 2.6f));
            // PM QA 17 Nov: the additive fireball alone washed out to a white puff against the bright sky. Additive glow is now deep orange,
            // over an alpha-blended orange->soot core (_blast) that stays orange on any background.
            _ball = Sys("Fireball", Mat(a, a.puffFlipbook, true, new Color(1f, 0.45f, 0.1f), 2.6f), 100, -0.1f, ParticleSystemRenderMode.Billboard, true);
            var bc = _ball.colorOverLifetime; bc.enabled = true; bc.color = Grad(new Color(1f, 0.8f, 0.35f), new Color(0.8f, 0.15f, 0.02f), 1f, 0f);
            _blast = Sys("FireballCore", Mat(a, a.puffFlipbook, false, new Color(1f, 0.5f, 0.12f, 1f), 1.7f), 90, -0.12f, ParticleSystemRenderMode.Billboard, true);
            var xc = _blast.colorOverLifetime; xc.enabled = true;
            var xg = new Gradient();
            xg.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.85f, 0.4f), 0f), new GradientColorKey(new Color(1f, 0.42f, 0.06f), 0.3f), new GradientColorKey(new Color(0.22f, 0.17f, 0.14f), 1f) },
                       new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.95f, 0.5f), new GradientAlphaKey(0f, 1f) });
            xc.color = xg;
            _blast.GetComponent<ParticleSystemRenderer>().sortingOrder = 1;
            var xs = _blast.sizeOverLifetime; xs.enabled = true; xs.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.45f, 1f, 1.5f));
            var bs = _ball.sizeOverLifetime; bs.enabled = true; bs.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.4f, 1f, 1.6f));
            _ring = Sys("Shockwave", Mat(a, a.ring, true, new Color(1f, 0.85f, 0.6f), 2f), 4, 0f, ParticleSystemRenderMode.HorizontalBillboard, false);
            var rc = _ring.colorOverLifetime; rc.enabled = true; rc.color = Grad(Color.white, new Color(1f, 0.6f, 0.3f), 1f, 0f);
            var rs = _ring.sizeOverLifetime; rs.enabled = true; rs.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.05f, 1f, 1f));
            foreach (var p in new[] { _planks, _sparks, _fire, _smoke, _ball, _ring, _blast, _glow, _core }) p.Play();
        }

        /// <summary>64x64 soft radial dot (premultiplied-friendly: rgb = alpha = smooth falloff) for the fireball halo and hot core.</summary>
        static Texture2D SoftDot()
        {
            const int N = 64; var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "T_VFX_SoftDot", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f; float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float f = Mathf.Clamp01(1f - r); f = f * f * (3f - 2f * f); byte b = (byte)(f * 255f);
                    px[y * N + x] = new Color32(b, b, b, b);
                }
            tex.SetPixels32(px); tex.Apply(false, true); return tex;
        }

        static Gradient Grad(Color a, Color b, float a0, float a1)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 1f) }, new[] { new GradientAlphaKey(a0, 0f), new GradientAlphaKey(a0, 0.6f), new GradientAlphaKey(a1, 1f) });
            return g;
        }

        float R(float a, float b) => a + (float)_rng.NextDouble() * (b - a);
        Vector3 Dir(float up) { var d = new Vector3(R(-1f, 1f), R(0.2f, 1f) * up, R(-1f, 1f)); return d.normalized; }
        int N(int n) => Mathf.Max(1, Mathf.RoundToInt(n * _scale));

        void Emit(ParticleSystem ps, Vector3 at, int n, float spread, float speedMin, float speedMax, float sizeMin, float sizeMax, float lifeMin, float lifeMax, float up = 1f)
        {
            if (ps == null) return;
            bool thin = LightSmoke && ps == _smoke; // b33: thinner L1 smoke so the broken tower stays visible
            if (thin) { n = Mathf.Max(1, Mathf.RoundToInt(n * 0.45f)); sizeMin *= 0.7f; sizeMax *= 0.7f; lifeMin *= 0.6f; lifeMax *= 0.6f; }
            var e = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < n; i++)
            {
                e.position = at + new Vector3(R(-spread, spread), R(-spread, spread) * 0.6f, R(-spread, spread));
                e.velocity = Dir(up) * R(speedMin, speedMax);
                e.startSize = R(sizeMin, sizeMax); e.startLifetime = R(lifeMin, lifeMax); e.rotation = R(0f, 360f);
                ps.Emit(e, 1);
            }
        }

        void EmitPlanks(Vector3 at, int n, float speed, float big = 1f)
        {
            var e = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < n; i++)
            {
                e.position = at + new Vector3(R(-0.3f, 0.3f), R(-0.2f, 0.3f), R(-0.3f, 0.3f));
                e.velocity = Dir(1.2f) * R(speed * 0.4f, speed);
                e.startSize3D = new Vector3(R(0.35f, 0.8f) * big, R(0.05f, 0.09f) * Mathf.Sqrt(big), R(0.1f, 0.2f) * big);
                e.rotation3D = new Vector3(R(0f, 360f), R(0f, 360f), R(0f, 360f));
                e.startLifetime = R(1.6f, 2.6f); e.startColor = Color.Lerp(new Color(0.32f, 0.22f, 0.14f), new Color(0.62f, 0.47f, 0.32f), R(0f, 1f)); // PM b18 QA: dark weathered planks
                _planks.Emit(e, 1);
            }
        }

        /// <summary>A structure piece broke at <paramref name="at"/> (materialKind: 0 wood, 1 brick, 2 steel).</summary>
        public void Break(Vector3 at, int materialKind, float size)
        {
            float k = Mathf.Clamp(size, 0.6f, 2.5f);
            if (materialKind == 0)
            {
                EmitPlanks(at, N((int)(12 * k)), 8f, k > 1.5f ? 1.5f : 1.1f); // PM QA 17 Nov: big breaks throw many large planks
                if (_rng.NextDouble() < 0.35 && _burns.Count < 6) _burns.Add(new Burn { at = at, until = Time.time + R(2.5f, 4.5f) });
            }
            else Emit(_sparks, at, N(10), 0.2f, 4f, 9f, 0.06f, 0.12f, 0.3f, 0.7f);
            Emit(_smoke, at, N(3), 0.3f, 0.3f, 0.9f, 0.9f * k, 1.6f * k, 2f, 3.2f, 1.5f);
        }

        /// <summary>The hidden core: a huge fireball, a ground shockwave, sparks, a storm of planks and a smoke column.</summary>
        public void Core(Vector3 at)
        {
            Emit(_glow, at, N(6), 0.6f, 0.2f, 1f, 10f, 13f, 0.6f, 0.9f);
            Emit(_core, at, N(12), 0.5f, 0.3f, 2f, 2f, 3.2f, 0.3f, 0.55f);
            Emit(_ball, at, N(36), 0.9f, 1.5f, 5f, 2.2f, 4.2f, 0.55f, 1.0f);
            Emit(_sparks, at, N(80), 0.4f, 8f, 18f, 0.08f, 0.16f, 0.5f, 1.2f);
            EmitPlanks(at, N(40), 14f);
            Emit(_smoke, at, N(18), 1.2f, 0.8f, 2.4f, 2.5f, 4.5f, 3f, 5f, 2.5f);
            var e = new ParticleSystem.EmitParams { applyShapeToPosition = false, position = new Vector3(at.x, Mathf.Max(0.15f, at.y - 1.2f), at.z), velocity = Vector3.zero, startSize = 16f, startLifetime = 0.55f };
            _ring.Emit(e, 1);
            for (int i = 0; i < 3 && _burns.Count < 8; i++) _burns.Add(new Burn { at = at + new Vector3(R(-1.5f, 1.5f), R(-1f, 0.5f), R(-1.5f, 1.5f)), until = Time.time + R(3f, 5f) });
        }

        void OnEnable() { Crashverse.Weapons.Projectile.FirstImpact += OnShotImpact; }
        void OnDisable() { Crashverse.Weapons.Projectile.FirstImpact -= OnShotImpact; }
        void OnShotImpact(Crashverse.Weapons.Projectile p) { if (p != null) Impact(p.transform.position); }

        Light _flash; float _flashUntil;

        /// <summary>L1 QA 16 Nov (L01.jpg): every cannonball impact = a bright explosion flash, a burst of sparks, splintered planks flying
        /// out, a smoke puff and a short fire at the hit. Presentation only (no rigidbodies, never read by the sim).</summary>
        public void Impact(Vector3 at)
        {
            // PM QA 17 Nov (L01.jpg, 3-4x the b13 burst): orange fireball (opaque core + additive glow), a radial spark burst, 20-40 large
            // spinning plank chunks under gravity, a dust ring on the ground, a lingering smoke column and a short fire.
            // L1: the derived practice hint lands on the stilt post (the line that wins L1), so the burst is sized to engulf the deck and cabin base.
            bool onStructure = at.y > 0.4f;
            Debug.Log($"CVFX|IMPACT|{at.x:F2},{at.y:F2},{at.z:F2}|t={Time.time:F2}"); // emulator smoke: cuts the smash frames from this line
            Emit(_glow, at, N(5), 0.4f, 0.2f, 0.8f, 7f, 9.5f, 0.5f, 0.8f);      // soft bloom-like halo around the blast
            Emit(_core, at, N(18), 0.25f, 0.1f, 0.9f, 2.4f, 3.8f, 0.4f, 0.7f); // PM b18/b20 QA: a big bright white-yellow core that lingers
            Emit(_core, at, N(10), 0.6f, 1.0f, 3.0f, 1.2f, 2.0f, 0.3f, 0.5f);  // hot inner flame layer around the core
            Emit(_fire, at, N(16), 0.4f, 2.5f, 6.5f, 1.0f, 1.8f, 0.35f, 0.6f, 1.2f); // fast yellow flame tongues (middle layer)
            Emit(_fire, at, N(24), 0.9f, 1.2f, 4.5f, 1.5f, 2.8f, 0.6f, 1.1f, 1.6f); // layered flame tongues licking outward / up
            Emit(_blast, at, N(28), 0.7f, 1.5f, 5.5f, 2.4f, 4.2f, 0.7f, 1.2f);
            Emit(_ball, at, N(26), 0.6f, 2.0f, 6.5f, 2.0f, 3.8f, 0.45f, 0.85f);
            Emit(_sparks, at, N(150), 0.3f, 9f, 22f, 0.1f, 0.2f, 0.5f, 1.3f, 1.2f);
            if (onStructure) EmitPlanks(at, N(32), 15f, 1.7f);
            Emit(_smoke, at, N(14), 0.9f, 0.8f, 2.6f, 2.2f, 4.0f, 3f, 5f, 2f);
            var soot = new ParticleSystem.EmitParams { applyShapeToPosition = false }; // dark soot billowing up behind the flames
            for (int i = 0, n = LightSmoke ? 0 : N(12); i < n; i++)
            {
                soot.position = at + Dir(1f) * R(0.3f, 1.0f) + Vector3.up * 0.5f; soot.velocity = Dir(2.5f) * R(0.6f, 1.8f);
                soot.startSize = R(2.4f, 4.0f); soot.startLifetime = R(3.5f, 5.5f); soot.rotation = R(0f, 360f); soot.startColor = new Color(0.16f, 0.14f, 0.13f, 0.9f);
                _smoke.Emit(soot, 1);
            }
            float ground = Mathf.Max(0.15f, Crashverse.Visuals.KingdomTheme.MoundHeight(at.x, at.z));
            var ge = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            int dust = N(18);
            for (int i = 0; i < dust; i++)
            {
                float ang = i * Mathf.PI * 2f / dust + R(-0.15f, 0.15f); var d = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                ge.position = new Vector3(at.x, ground + 0.3f, at.z) + d * R(0.6f, 1.2f); ge.velocity = d * R(3f, 6f) + Vector3.up * R(0.3f, 1.0f);
                ge.startSize = R(1.6f, 2.8f); ge.startLifetime = R(1.6f, 2.6f); ge.rotation = R(0f, 360f); ge.startColor = new Color(0.95f, 0.85f, 0.7f, 0.8f);
                _smoke.Emit(ge, 1);
            }
            _ring.Emit(new ParticleSystem.EmitParams { applyShapeToPosition = false, position = new Vector3(at.x, ground + 0.1f, at.z), velocity = Vector3.zero, startSize = 9f, startLifetime = 0.5f }, 1);
            if (_burns.Count < 8) _burns.Add(new Burn { at = at, until = Time.time + R(5.5f, 7f), column = true });
            if (onStructure && _burns.Count < 8) _burns.Add(new Burn { at = at + Vector3.down * 0.3f, until = Time.time + R(3f, 4f) });
            if (_flash == null)
            {
                var go = new GameObject("ImpactFlash"); go.transform.SetParent(transform, false);
                _flash = go.AddComponent<Light>(); _flash.type = LightType.Point; _flash.color = new Color(1f, 0.62f, 0.25f);
                _flash.range = 9f; _flash.shadows = LightShadows.None;
            }
            _flash.transform.position = at + Vector3.up * 0.3f; _flash.range = 14f; _flash.intensity = 9f; _flash.enabled = true; _flashUntil = Time.time + 0.45f;
        }

        void Update()
        {
            float t = Time.time;
            if (_flash != null && _flash.enabled)
            {
                float left = _flashUntil - t;
                if (left <= 0f) _flash.enabled = false; else _flash.intensity = 9f * (left / 0.45f);
            }
            for (int i = _burns.Count - 1; i >= 0; i--)
            {
                var b = _burns[i];
                if (t > b.until) { _burns.RemoveAt(i); continue; }
                if (t < b.next) continue;
                if (b.column) // lingering smoke column rising from the impact (dark at the base, greyer as it climbs)
                {
                    b.next = t + 0.1f; _burns[i] = b;
                    Emit(_smoke, b.at + Vector3.up * 0.4f, 1, 0.35f, 1.4f, 2.4f, 1.4f, 2.4f, 3.5f, 5f, 6f);
                    continue;
                }
                b.next = t + 0.08f; _burns[i] = b;
                Emit(_fire, b.at, 1, 0.25f, 0.6f, 1.6f, 0.5f, 1.0f, 0.5f, 0.9f, 2.5f);
                if (_rng.NextDouble() < 0.35) Emit(_smoke, b.at + Vector3.up * 0.6f, 1, 0.2f, 0.6f, 1.2f, 0.8f, 1.4f, 2.5f, 3.5f, 3f);
            }
        }

        /// <summary>Wire every structure piece's Broken event to Break().</summary>
        public void Watch(IReadOnlyList<DestructibleBlock> blocks)
        {
            if (blocks == null) return;
            foreach (var b in blocks)
            {
                if (b == null || b.indestructible || b.role == "island") continue;
                b.Broken += x =>
                {
                    if (x == null) return;
                    var s = x.transform.localScale; int kind = x.material != null ? (int)x.material.kind : 0;
                    Break(x.transform.position, kind, (s.x + s.y + s.z) / 3f);
                };
            }
        }
    }
}
