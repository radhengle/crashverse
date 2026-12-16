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
        static readonly Dictionary<DestructibleBlock, Material> _pieceMat = new Dictionary<DestructibleBlock, Material>();
        static readonly List<Mesh> _owned = new List<Mesh>();
        static Material _rockSkin, _woodSkin;
        // every L1 block, so chunks of blocks without a piece still get a textured skin
        static readonly Dictionary<int, DestructibleBlock> _byPiece = new Dictionary<int, DestructibleBlock>();
        static bool _active;

        internal static Material Mat(string name)
        {
            if (_mats.TryGetValue(name, out var m) && m != null) return m;
            m = KingdomMaterials.Make("AI_" + name, "T_AI_" + name, Color.white, 0f, 0.85f, Vector2.one);
            var t = m.GetTexture("_BaseMap"); if (t != null) t.wrapMode = TextureWrapMode.Clamp;
            if (m.HasProperty("_RimIntensity")) m.SetFloat("_RimIntensity", 0f); // PM b29 QA: no pale rim wash on the baked models
            if (name == "Cannon")
            {   // PM b30 QA (b31): less glossy cannon, mild overall darken (whole material, no per-region edits)
                if (m.HasProperty("_Roughness")) m.SetFloat("_Roughness", 1f);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
                var tint = new Color(0.85f, 0.82f, 0.80f);
                m.SetColor("_BaseColor", tint); if (m.HasProperty("_Color")) m.SetColor("_Color", tint);
            }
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
            var skullMats = new HashSet<Material> { TideWatchtower.Bone, TideWatchtower.BoneDark, TideWatchtower.SkullBone, TideWatchtower.SkullHorn, TideWatchtower.Socket, TideWatchtower.EyeGlow };
            var keepR = new List<Renderer>();
            if (by.TryGetValue("lintel", out var li))
            {
                var root = li.transform.Find("Tide_lintel");
                if (root != null)
                {
                    bool any = false; Bounds sb = default;
                    foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                        if (skullMats.Contains(r.sharedMaterial)) { keepR.Add(r); if (!any) { sb = r.bounds; any = true; } else sb.Encapsulate(r.bounds); }
                    if (any)
                    {
                        sb.Expand(0.15f); keep.Add(sb);
                        // b34: the AI main tower carries its own pale skull, jaw and side horns on the arch, below and wider than the
                        // procedural dark skull; extend the drop volume down and sideways so only the procedural skull shows.
                        var ext = sb; var sz = sb.size;
                        ext.Encapsulate(new Bounds(sb.center + new Vector3(0f, -0.55f * sz.y, 0f), new Vector3(sz.x, sz.y * 0.9f, sz.z * 1.9f)));
                        keep.Add(ext);
                    }
                }
            }
            Bounds mainB = default; GroupBounds(by, IsMain, out mainB);
            int n = 0;
            n += Group(by, "MainTower", IsMain, keep, 1f, 0f, mainB.center);
            // PM b29 QA (b30): archer towers ~20% wider and pulled ~0.6 m toward the main tower, like the goal
            n += Group(by, "LeftTower", IsLeft, keep, 1.2f, 0.6f, mainB.center);
            n += Group(by, "RightTower", IsRight, keep, 1.2f, 0.6f, mainB.center);
            foreach (var r in keepR) if (r != null) r.enabled = true;
            // PM b30 QA (b31): blocks without an AI piece (rocks, braziers, fort barrel, crystal, blocks the cut left empty) skin
            // their chunks with their own textured Tide dressing
            _byPiece.Clear(); _active = true;
            foreach (var kv in by)
            {
                var b = kv.Value; if (b == null) continue;
                _byPiece[b.PieceId] = b;
                if (_pieces.ContainsKey(b)) continue;
                var mf = CombineDressing(b, out var dm);
                if (mf != null) { _pieces[b] = mf; _pieceMat[b] = dm; }
            }
            DebrisPool.BurstSpawned = OnBurst;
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
                _pieceMat[b] = mat;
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

        // ---------------- chunk skins: a broken block's chunks show the matching cut of its textured piece ----------------
        static DestructibleBlock _cacheBlock; static int _cacheFrame = -1;
        static Vector3[] _cw, _cn, _cc; static Vector2[] _cu; static int[] _ct;

        static void CacheSource(DestructibleBlock src)
        {
            if (_cacheBlock == src || !_pieces.TryGetValue(src, out var mf) || mf == null || mf.sharedMesh == null) return;
            var m = mf.sharedMesh; var tr = mf.transform;
            var v = m.vertices; var nr = m.normals; _cu = m.uv; _ct = m.triangles;
            if (nr == null || nr.Length != v.Length) nr = new Vector3[v.Length];
            if (_cu == null || _cu.Length != v.Length) _cu = new Vector2[v.Length];
            _cw = new Vector3[v.Length]; _cn = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) { _cw[i] = tr.TransformPoint(v[i]); _cn[i] = tr.TransformDirection(nr[i]); }
            _cc = new Vector3[_ct.Length / 3];
            for (int t = 0; t < _cc.Length; t++) _cc[t] = (_cw[_ct[3 * t]] + _cw[_ct[3 * t + 1]] + _cw[_ct[3 * t + 2]]) / 3f;
            _cacheBlock = src;
        }

        static Material PieceMaterial(DestructibleBlock b)
        {
            if (b != null && _pieceMat.TryGetValue(b, out var m) && m != null) return m;
            if (b != null && _pieces.TryGetValue(b, out var mf) && mf != null) { var r = mf.GetComponent<MeshRenderer>(); if (r != null && r.sharedMaterial != null) return r.sharedMaterial; }
            return null;
        }

        /// <summary>PM b30 QA (b31): every chunk gets a skin. 1) the cut of its own textured piece inside the chunk box; 2) else the
        /// nearest patch of its own piece, moved onto the chunk; 3) else the nearest patch of the nearest other textured piece;
        /// 4) else a textured rock / wood chunk. The plain box renderer is always hidden.</summary>
        static void OnChunk(DestructibleBlock src, DebrisPiece piece, Vector3 pos, Quaternion rot, Vector3 size)
        {
            if (!_active || piece == null) return;
            try { SkinChunk(src, piece, pos, rot, size); }
            catch (System.Exception e) { Debug.LogWarning("[Tide] chunk skin failed: " + e.Message); }
        }

        static void SkinChunk(DestructibleBlock src, DebrisPiece piece, Vector3 pos, Quaternion rot, Vector3 size)
        {
            var inv = Quaternion.Inverse(rot); var half = size * 0.5f * 1.12f + Vector3.one * 0.05f;
            Mesh skinMesh = null; Material mat = null;
            bool fallback = false;
            if (src != null && _pieces.ContainsKey(src))
            {
                CacheSource(src);
                if (_cacheBlock == src && _cc != null)
                {
                    skinMesh = CutInside(inv, pos, half);
                    if (skinMesh == null) skinMesh = NearestPatch(inv, pos, rot, size, pos);
                    mat = PieceMaterial(src);
                }
            }
            if (skinMesh == null)
            {
                // nearest other piece
                DestructibleBlock best = null; float bd = float.MaxValue;
                foreach (var kv in _pieces)
                {
                    if (kv.Key == null || kv.Value == null) continue;
                    float d = (kv.Key.transform.position - pos).sqrMagnitude;
                    if (d < bd) { bd = d; best = kv.Key; }
                }
                if (best != null)
                {
                    CacheSource(best);
                    if (_cacheBlock == best && _cc != null && _cc.Length > 0)
                    {
                        // centre the patch on the source point nearest the chunk
                        int bi = 0; float bdd = float.MaxValue;
                        for (int t = 0; t < _cc.Length; t++) { float d = (_cc[t] - pos).sqrMagnitude; if (d < bdd) { bdd = d; bi = t; } }
                        skinMesh = NearestPatch(inv, pos, rot, size, _cc[bi]);
                        mat = PieceMaterial(best);
                    }
                }
            }
            if (skinMesh == null)
            {
                bool stone = src == null || src.blockId.StartsWith("rock") || (src.blockId.StartsWith("t") || src.blockId == "lintel");
                skinMesh = FallbackChunk(size, stone);
                fallback = true;
                mat = FallbackMaterial(stone);
            }
            if (mat == null) mat = FallbackMaterial(true);
            var skin = new GameObject("ChunkSkin");
            skin.transform.SetParent(piece.transform, false);
            skin.transform.localPosition = Vector3.zero; skin.transform.localRotation = Quaternion.identity;
            // cut skins are in world units (undo the chunk scale); the unit fallback mesh is in chunk units, so it takes the chunk size
            skin.transform.localScale = fallback ? Vector3.one
                : new Vector3(1f / Mathf.Max(1e-4f, size.x), 1f / Mathf.Max(1e-4f, size.y), 1f / Mathf.Max(1e-4f, size.z));
            skin.AddComponent<MeshFilter>().sharedMesh = skinMesh;
            var mr = skin.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.On;
            piece.HideOwnRenderer();
        }

        static Mesh CutInside(Quaternion inv, Vector3 pos, Vector3 half)
        {
            var map = new Dictionary<int, int>(); var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pu = new List<Vector2>(); var pi = new List<int>();
            for (int t = 0; t < _cc.Length; t++)
            {
                var l = inv * (_cc[t] - pos);
                if (Mathf.Abs(l.x) > half.x || Mathf.Abs(l.y) > half.y || Mathf.Abs(l.z) > half.z) continue;
                AddTri(t, inv, pos, map, pv, pn, pu, pi);
            }
            return pi.Count < 9 ? null : MakeMesh("AIChunk", pv, pn, pu, pi);
        }

        /// <summary>The patch of the cached piece around <paramref name="around"/>, moved to the chunk and scaled to about the chunk size.</summary>
        static Mesh NearestPatch(Quaternion inv, Vector3 pos, Quaternion rot, Vector3 size, Vector3 around)
        {
            if (_cc == null || _cc.Length == 0) return null;
            float radius = Mathf.Max(0.15f, size.magnitude * 0.45f);
            var pick = new List<int>();
            for (int grow = 0; grow < 4 && pick.Count < 6; grow++)
            {
                pick.Clear(); float r2 = radius * radius;
                for (int t = 0; t < _cc.Length; t++) if ((_cc[t] - around).sqrMagnitude <= r2) pick.Add(t);
                radius *= 1.8f;
            }
            if (pick.Count == 0)
            {
                int bi = 0; float bdd = float.MaxValue;
                for (int t = 0; t < _cc.Length; t++) { float d = (_cc[t] - around).sqrMagnitude; if (d < bdd) { bdd = d; bi = t; } }
                pick.Add(bi);
            }
            if (pick.Count > 80) pick.RemoveRange(80, pick.Count - 80);
            var c = Vector3.zero; foreach (var t in pick) c += _cc[t]; c /= pick.Count;
            // extent of the patch, to scale it to the chunk
            float ext = 0f;
            var map = new Dictionary<int, int>(); var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pu = new List<Vector2>(); var pi = new List<int>();
            foreach (var t in pick) AddTri(t, Quaternion.identity, c, map, pv, pn, pu, pi);
            foreach (var p in pv) ext = Mathf.Max(ext, p.magnitude);
            float target = Mathf.Max(0.05f, Mathf.Max(size.x, Mathf.Max(size.y, size.z)) * 0.6f);
            float k = ext > 1e-4f ? Mathf.Min(3f, target / ext) : 1f;
            // patch points are world-axis offsets from c; express in chunk local axes
            for (int i = 0; i < pv.Count; i++) { pv[i] = inv * (pv[i] * k); pn[i] = (inv * pn[i]).normalized; }
            return MakeMesh("AIChunkPatch", pv, pn, pu, pi);
        }

        static void AddTri(int t, Quaternion inv, Vector3 pos, Dictionary<int, int> map, List<Vector3> pv, List<Vector3> pn, List<Vector2> pu, List<int> pi)
        {
            for (int j = 0; j < 3; j++)
            {
                int vi = _ct[3 * t + j];
                if (!map.TryGetValue(vi, out int nv)) { nv = pv.Count; map[vi] = nv; pv.Add(inv * (_cw[vi] - pos)); pn.Add(inv * _cn[vi]); pu.Add(_cu[vi]); }
                pi.Add(nv);
            }
        }

        // legacy greybox burst cubes (blocks without a chunk layout): skin them too when they come from an L1 block
        static void OnBurst(DebrisPiece piece, int pieceId)
        {
            if (!_active || piece == null || !_byPiece.TryGetValue(pieceId, out var src) || src == null) return;
            var t = piece.transform;
            OnChunk(src, piece, t.position, t.rotation, t.localScale);
        }

        static Mesh _fallbackRock, _fallbackWood;
        static Mesh FallbackChunk(Vector3 size, bool stone)
        {
            if (stone && _fallbackRock != null) return _fallbackRock;
            if (!stone && _fallbackWood != null) return _fallbackWood;
            // unit-sized (chunk local units: the skin child is scaled by 1/size) irregular chunk
            var tmp = GameObject.CreatePrimitive(stone ? PrimitiveType.Sphere : PrimitiveType.Cube);
            var src = tmp.GetComponent<MeshFilter>().sharedMesh;
            var m = Object.Instantiate(src); Object.Destroy(tmp.GetComponent<Collider>()); Object.Destroy(tmp);
            var v = m.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                var p = v[i];
                float n = Mathf.Sin(p.x * 12.9f + p.y * 78.2f + p.z * 37.7f) * 43758.5f; n -= Mathf.Floor(n);
                v[i] = stone ? p * (0.85f + 0.3f * n) : new Vector3(p.x * 1.0f, p.y * 0.7f, p.z * 0.9f);
            }
            m.vertices = v; m.RecalculateNormals(); m.RecalculateBounds();
            var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++) uv[i] = new Vector2(v[i].x + v[i].z, v[i].y + 0.5f * v[i].x) * 0.8f;
            m.uv = uv;
            if (stone) return _fallbackRock = m; return _fallbackWood = m;
        }

        static Material FallbackMaterial(bool stone)
        {
            if (stone && _rockSkin != null) return _rockSkin;
            if (!stone && _woodSkin != null) return _woodSkin;
            var m = KingdomMaterials.Make(stone ? "TwChunkRock" : "TwChunkWood", stone ? "T_TW_Rock" : "T_TW_Timber",
                                          stone ? new Color(0.62f, 0.58f, 0.52f) : new Color(0.62f, 0.45f, 0.30f), 0f, 0.9f, Vector2.one);
            if (stone) return _rockSkin = m; return _woodSkin = m;
        }

        /// <summary>Combines a block's Tide dressing meshes in the block's local space (so the source follows the block) for chunk skins.</summary>
        static MeshFilter CombineDressing(DestructibleBlock b, out Material mat)
        {
            mat = null;
            var root = b.transform.Find("Tide_" + b.blockId);
            if (root == null) return null;
            var ci = new List<CombineInstance>(); float bestV = -1f;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var r = mf.GetComponent<MeshRenderer>();
                if (r == null || r is ParticleSystemRenderer) continue;
                ci.Add(new CombineInstance { mesh = mf.sharedMesh, transform = b.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix });
                var s = r.bounds.size; float vol = s.x * s.y * s.z;
                if (vol > bestV && r.sharedMaterial != null) { bestV = vol; mat = r.sharedMaterial; }
            }
            if (ci.Count == 0) return null;
            var mesh = new Mesh { name = "TideDress_" + b.blockId, indexFormat = IndexFormat.UInt32 };
            try { mesh.CombineMeshes(ci.ToArray(), true, true); } catch (System.Exception) { return null; }
            var holder = new GameObject("TideSkinSrc_" + b.blockId);
            holder.transform.SetParent(b.transform, false);
            holder.transform.localPosition = Vector3.zero; holder.transform.localRotation = Quaternion.identity; holder.transform.localScale = Vector3.one;
            var f = holder.AddComponent<MeshFilter>(); f.sharedMesh = mesh;
            return f;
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
