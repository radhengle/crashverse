using System.Collections.Generic;
using Crashverse.Destruction;
using UnityEngine;
using UnityEngine.Rendering;

namespace Crashverse.Visuals
{
    /// <summary>
    /// L1 AI models (Tools/Blender/tide/ai/prep_ai.py + tex_grade.py): textured meshes generated from crops of the goal image with
    /// TRELLIS (MIT) replace the procedural look of the main tower, both archer towers, the player cannon and two deck props.
    /// Each tower mesh is fitted to the bounds of its procedural dressing (same layout, camera and colliders) and cut per physics
    /// block; when a block breaks, its chunks get the matching cut of the textured piece (DebrisPool.ChunkSpawned), so the smash
    /// shows textured fragments instead of plain boxes. The procedural glowing crystal and the painted skull stay in front.
    /// The cannon and props are placed in screen space once the camera settles (goal framing). Visual only.
    /// </summary>
    public static class TideAiModels
    {
        public static bool Enabled = true;
        static readonly Dictionary<string, Material> _mats = new Dictionary<string, Material>();
        // block -> its AI piece (for chunk skins)
        static readonly Dictionary<DestructibleBlock, MeshFilter> _pieces = new Dictionary<DestructibleBlock, MeshFilter>();

        internal static Material Mat(string name)
        {
            if (_mats.TryGetValue(name, out var m) && m != null) return m;
            m = KingdomMaterials.Make("AI_" + name, "T_AI_" + name, Color.white, 0f, 0.85f, Vector2.one);
            var t = m.GetTexture("_BaseMap"); if (t != null) t.wrapMode = TextureWrapMode.Clamp;
            if (m.HasProperty("_RimIntensity")) m.SetFloat("_RimIntensity", 0f); // PM b29 QA: no pale rim wash on the baked models
            return _mats[name] = m;
        }

        internal static Mesh Load(string name)
        {
            var b = CvMesh.Load("Kingdom/Meshes/Tide_AI_" + name);
            return b.TryGetValue("AI_" + name, out var mesh) ? mesh : null;
        }

        static bool IsMain(string id) =>
            !(id.StartsWith("rock") || id == "crystal" || id.StartsWith("brazier") || id == "fortBarrel" || id.StartsWith("L") || id.StartsWith("R"));
        static bool IsLeft(string id) => id.StartsWith("L");
        static bool IsRight(string id) => id.StartsWith("R");

        /// <summary>Called by TideWatchtower.Apply after the procedural dressing is built. Returns the number of AI pieces made.</summary>
        public static int ApplyTower(Dictionary<string, DestructibleBlock> by)
        {
            if (!Enabled || by == null) return 0;
            _pieces.Clear();
            DebrisPool.ChunkSpawned = OnChunk;
            // keep: the procedural crystal (whole block) and the painted horned skull on the lintel; AI triangles there are dropped
            var keep = new List<Bounds>();
            if (by.TryGetValue("crystal", out var cr) && DressBounds(cr, out var cb)) { cb.Expand(0.1f); keep.Add(cb); }
            var skullMats = new HashSet<Material> { TideWatchtower.Bone, TideWatchtower.BoneDark, TideWatchtower.Socket, TideWatchtower.EyeGlow };
            var keepR = new List<Renderer>();
            if (by.TryGetValue("lintel", out var li))
            {
                var root = li.transform.Find("Tide_lintel");
                if (root != null)
                {
                    bool any = false; Bounds sb = default;
                    foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                        if (skullMats.Contains(r.sharedMaterial)) { keepR.Add(r); if (!any) { sb = r.bounds; any = true; } else sb.Encapsulate(r.bounds); }
                    if (any) { sb.Expand(0.15f); keep.Add(sb); }
                }
            }
            Bounds mainB = default; GroupBounds(by, IsMain, out mainB);
            int n = 0;
            n += Group(by, "MainTower", IsMain, keep, 1f, 0f, mainB.center);
            // PM b29 QA (b30): archer towers ~20% wider and pulled ~0.6 m toward the main tower, like the goal
            n += Group(by, "LeftTower", IsLeft, keep, 1.2f, 0.6f, mainB.center);
            n += Group(by, "RightTower", IsRight, keep, 1.2f, 0.6f, mainB.center);
            foreach (var r in keepR) if (r != null) r.enabled = true;
            return n;
        }

        static bool DressBounds(DestructibleBlock b, out Bounds bb)
        {
            bb = default; bool any = false;
            var root = b.transform.Find("Tide_" + b.blockId);
            if (root == null) return false;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds);
            }
            return any;
        }

        static bool GroupBounds(Dictionary<string, DestructibleBlock> by, System.Func<string, bool> member, out Bounds all)
        {
            all = default; bool any = false;
            foreach (var kv in by)
            {
                if (kv.Value == null || !member(kv.Key) || !DressBounds(kv.Value, out var bb)) continue;
                if (!any) { all = bb; any = true; } else all.Encapsulate(bb);
            }
            return any;
        }

        static int Group(Dictionary<string, DestructibleBlock> by, string name, System.Func<string, bool> member, List<Bounds> keep,
                         float widen, float pull, Vector3 mainCenter)
        {
            var mesh = Load(name);
            if (mesh == null) { Debug.Log("[Tide] AI " + name + " missing"); return 0; }
            var blocks = new List<DestructibleBlock>(); var bounds = new List<Bounds>();
            Bounds all = default; bool any = false;
            foreach (var kv in by)
            {
                if (kv.Value == null || !member(kv.Key)) continue;
                if (!DressBounds(kv.Value, out var bb)) continue;
                blocks.Add(kv.Value); bounds.Add(bb);
                if (!any) { all = bb; any = true; } else all.Encapsulate(bb);
            }
            if (blocks.Count == 0) return 0;
            // the AI mesh faces -z (glTF front) with its viewer's right at +x; the layout faces -x (camera side) with right at -z
            var rot = Quaternion.Euler(0f, 90f, 0f);
            var src = mesh.vertices; var nrm = mesh.normals; var uv = mesh.uv; var tri = mesh.triangles;
            var rv = new Vector3[src.Length];
            Vector3 mn = Vector3.one * 1e9f, mx = -Vector3.one * 1e9f;
            for (int i = 0; i < src.Length; i++) { rv[i] = rot * src[i]; mn = Vector3.Min(mn, rv[i]); mx = Vector3.Max(mx, rv[i]); }
            var size = mx - mn;
            var scale = new Vector3(all.size.x / Mathf.Max(1e-4f, size.x), all.size.y / Mathf.Max(1e-4f, size.y), all.size.z / Mathf.Max(1e-4f, size.z));
            // widen about the group centre (x/z), and pull toward the main tower along z
            var c0 = all.center; float dz = Mathf.Sign(mainCenter.z - c0.z) * (Mathf.Abs(mainCenter.z - c0.z) > 0.5f ? pull : 0f);
            var world = new Vector3[src.Length]; var wn = new Vector3[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                var p = all.min + Vector3.Scale(rv[i] - mn, scale);
                p.x = c0.x + (p.x - c0.x) * widen; p.z = c0.z + (p.z - c0.z) * widen + dz;
                world[i] = p;
                var q = rot * nrm[i]; wn[i] = new Vector3(q.x / (scale.x * widen), q.y / scale.y, q.z / (scale.z * widen)).normalized;
            }
            // cut: each triangle to the block whose dressing bounds contain (or are nearest to) its centroid; ties -> smaller block.
            // Triangles inside a keep volume (crystal, skull) are dropped so the procedural glow / paint shows.
            var owner = new int[tri.Length / 3]; int dropped = 0;
            for (int t = 0; t < owner.Length; t++)
            {
                var c = (world[tri[3 * t]] + world[tri[3 * t + 1]] + world[tri[3 * t + 2]]) / 3f;
                bool kept = false; foreach (var kb in keep) if (kb.Contains(c)) { kept = true; break; }
                if (kept) { owner[t] = -1; dropped++; continue; }
                int best = 0; float bd = float.MaxValue, bv = float.MaxValue;
                for (int k = 0; k < bounds.Count; k++)
                {
                    float d = bounds[k].SqrDistance(c); var s = bounds[k].size; float v = s.x * s.y * s.z;
                    if (d < bd - 1e-6f || (Mathf.Abs(d - bd) <= 1e-6f && v < bv)) { bd = d; bv = v; best = k; }
                }
                owner[t] = best;
            }
            var mat = Mat(name); int made = 0;
            for (int k = 0; k < blocks.Count; k++)
            {
                var b = blocks[k]; var origin = b.transform.position;
                var map = new Dictionary<int, int>(); var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pu = new List<Vector2>(); var pi = new List<int>();
                for (int t = 0; t < owner.Length; t++)
                {
                    if (owner[t] != k) continue;
                    for (int j = 0; j < 3; j++)
                    {
                        int v = tri[3 * t + j];
                        if (!map.TryGetValue(v, out int nv)) { nv = pv.Count; map[v] = nv; pv.Add(world[v] - origin); pn.Add(wn[v]); pu.Add(uv[v]); }
                        pi.Add(nv);
                    }
                }
                var root = b.transform.Find("Tide_" + b.blockId);
                if (root != null) foreach (var r in root.GetComponentsInChildren<Renderer>(true)) if (!(r is ParticleSystemRenderer)) r.enabled = false;
                if (pi.Count == 0) continue;
                var m = MakeMesh("AI_" + name + "_" + b.blockId, pv, pn, pu, pi);
                var go = new GameObject("TideAI_" + b.blockId);
                go.transform.SetPositionAndRotation(origin, Quaternion.identity);
                go.transform.SetParent(b.transform, true);
                var mf = go.AddComponent<MeshFilter>(); mf.sharedMesh = m;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.On;
                _pieces[b] = mf;
                b.Broken += _ => { if (go != null) go.SetActive(false); };
                b.WentOutOfBounds += _ => { if (go != null) go.SetActive(false); };
                made++;
            }
            Debug.Log("[Tide] AI " + name + " fitted to " + blocks.Count + " blocks (" + made + " pieces, " + owner.Length + " tris, " + dropped + " under crystal/skull), size " + all.size + " widen " + widen);
            return made;
        }

        static Mesh MakeMesh(string name, List<Vector3> pv, List<Vector3> pn, List<Vector2> pu, List<int> pi)
        {
            var m = new Mesh { name = name, indexFormat = pv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(pv); m.SetNormals(pn); m.SetUVs(0, pu); m.SetColors(new Color32[pv.Count]); m.SetTriangles(pi, 0);
            m.RecalculateBounds(); m.UploadMeshData(false);
            return m;
        }

        // ---------------- chunk skins: a broken block's chunks show the matching cut of its textured AI piece ----------------
        static DestructibleBlock _cacheBlock; static int _cacheFrame = -1;
        static Vector3[] _cw, _cn, _cc; static Vector2[] _cu; static int[] _ct;

        static void OnChunk(DestructibleBlock src, DebrisPiece piece, Vector3 pos, Quaternion rot, Vector3 size)
        {
            if (src == null || piece == null || !_pieces.TryGetValue(src, out var mf) || mf == null || mf.sharedMesh == null) return;
            if (_cacheBlock != src || _cacheFrame != Time.frameCount)
            {
                var m = mf.sharedMesh; var tr = mf.transform;
                var v = m.vertices; var nr = m.normals; _cu = m.uv; _ct = m.triangles;
                _cw = new Vector3[v.Length]; _cn = new Vector3[v.Length];
                for (int i = 0; i < v.Length; i++) { _cw[i] = tr.TransformPoint(v[i]); _cn[i] = tr.TransformDirection(nr[i]); }
                _cc = new Vector3[_ct.Length / 3];
                for (int t = 0; t < _cc.Length; t++) _cc[t] = (_cw[_ct[3 * t]] + _cw[_ct[3 * t + 1]] + _cw[_ct[3 * t + 2]]) / 3f;
                _cacheBlock = src; _cacheFrame = Time.frameCount;
            }
            var inv = Quaternion.Inverse(rot); var half = size * 0.5f * 1.12f + Vector3.one * 0.05f;
            var map = new Dictionary<int, int>(); var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pu = new List<Vector2>(); var pi = new List<int>();
            for (int t = 0; t < _cc.Length; t++)
            {
                var l = inv * (_cc[t] - pos);
                if (Mathf.Abs(l.x) > half.x || Mathf.Abs(l.y) > half.y || Mathf.Abs(l.z) > half.z) continue;
                for (int j = 0; j < 3; j++)
                {
                    int vi = _ct[3 * t + j];
                    if (!map.TryGetValue(vi, out int nv)) { nv = pv.Count; map[vi] = nv; pv.Add(inv * (_cw[vi] - pos)); pn.Add(inv * _cn[vi]); pu.Add(_cu[vi]); }
                    pi.Add(nv);
                }
            }
            if (pi.Count < 9) return; // nothing textured here: keep the chunk's own look
            var skin = new GameObject("ChunkSkin");
            skin.transform.SetParent(piece.transform, false);
            skin.transform.localPosition = Vector3.zero; skin.transform.localRotation = Quaternion.identity;
            skin.transform.localScale = new Vector3(1f / Mathf.Max(1e-4f, size.x), 1f / Mathf.Max(1e-4f, size.y), 1f / Mathf.Max(1e-4f, size.z));
            skin.AddComponent<MeshFilter>().sharedMesh = MakeMesh("AIChunk", pv, pn, pu, pi);
            var mr = skin.AddComponent<MeshRenderer>(); mr.sharedMaterial = mf.GetComponent<MeshRenderer>().sharedMaterial; mr.shadowCastingMode = ShadowCastingMode.On;
            piece.HideOwnRenderer();
        }

        // ---------------- cannon + deck props: goal framing in screen space ----------------
        /// <summary>Replaces the hero cannon's look with the AI cannon (barrel + carriage), in barrel space so it follows the aim.
        /// A TideScreenFit then frames it like the goal once the camera settles.</summary>
        public static bool ApplyCannon(Transform barrel, Transform carriage)
        {
            if (!Enabled || barrel == null) return false;
            var mesh = Load("Cannon"); if (mesh == null) { Debug.Log("[Tide] AI Cannon missing"); return false; }
            var hide = new List<Renderer>();
            foreach (var parent in new[] { barrel, carriage })
                if (parent != null) foreach (var r in parent.GetComponentsInChildren<MeshRenderer>(true)) if (r.name.StartsWith("Tw")) hide.Add(r);
            // initial fit to the hero mesh bounds in barrel space (breech end and underside aligned, uniform scale); the screen
            // fit below then frames it like the goal once the camera has settled
            Bounds tb = default; bool any = false;
            foreach (var r in hide)
                foreach (var c in Corners(r.bounds))
                {
                    var p = barrel.InverseTransformPoint(c);
                    if (!any) { tb = new Bounds(p, Vector3.zero); any = true; } else tb.Encapsulate(p);
                }
            var go = new GameObject("TideAI_Cannon"); go.transform.SetParent(barrel, false);
            if (any)
            {
                var b = mesh.bounds;
                float s = Mathf.Min(tb.size.y / Mathf.Max(1e-4f, b.size.y), tb.size.z / Mathf.Max(1e-4f, b.size.z));
                go.transform.localScale = Vector3.one * s;
                go.transform.localPosition = new Vector3(tb.min.x - b.min.x * s, tb.min.y - b.min.y * s, tb.center.z - b.center.z * s);
            }
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = Mat("Cannon"); mr.shadowCastingMode = ShadowCastingMode.On;
            foreach (var r in hide) r.enabled = false;
            var fit = new GameObject("TideScreenFit").AddComponent<TideScreenFit>();
            fit.cannon = go.transform;
            Debug.Log("[Tide] AI cannon attached, " + hide.Count + " hero parts hidden");
            return true;
        }

        static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int i = 0; i < 8; i++) yield return new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
        }
    }
}
