using System.Collections.Generic;
using Crashverse.Destruction;
using UnityEngine;
using UnityEngine.Rendering;

namespace Crashverse.Visuals
{
    /// <summary>
    /// L1 AI models (Tools/Blender/tide/ai/prep_ai.py): textured meshes generated from crops of the goal image with TRELLIS (MIT)
    /// replace the procedural look of the main tower, both archer towers and the player cannon. Each tower mesh is fitted to the
    /// bounds of its procedural dressing (same layout, camera and colliders) and cut per physics block: every triangle goes to the
    /// block whose dressing it falls in, so the pieces stand together as the intact tower and leave with their block when it breaks
    /// or collapses. Visual only; when a bundle is missing the procedural dressing stays.
    /// </summary>
    public static class TideAiModels
    {
        public static bool Enabled = true;
        static readonly Dictionary<string, Material> _mats = new Dictionary<string, Material>();

        static Material Mat(string name)
        {
            if (_mats.TryGetValue(name, out var m) && m != null) return m;
            m = KingdomMaterials.Make("AI_" + name, "T_AI_" + name, Color.white, 0f, 0.85f, Vector2.one);
            var t = m.GetTexture("_BaseMap"); if (t != null) t.wrapMode = TextureWrapMode.Clamp;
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

        /// <summary>Called by TideWatchtower.Apply after the procedural dressing is built. Returns the number of blocks given AI pieces.</summary>
        public static int ApplyTower(Dictionary<string, DestructibleBlock> by)
        {
            if (!Enabled || by == null) return 0;
            int n = 0;
            n += Group(by, "MainTower", IsMain);
            n += Group(by, "LeftTower", IsLeft);
            n += Group(by, "RightTower", IsRight);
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

        static int Group(Dictionary<string, DestructibleBlock> by, string name, System.Func<string, bool> member)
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
            var world = new Vector3[src.Length]; var wn = new Vector3[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                var p = rv[i] - mn; world[i] = all.min + Vector3.Scale(p, scale);
                var q = rot * nrm[i]; wn[i] = new Vector3(q.x / scale.x, q.y / scale.y, q.z / scale.z).normalized;
            }
            // cut: each triangle to the block whose dressing bounds contain (or are nearest to) its centroid; ties -> smaller block
            var owner = new int[tri.Length / 3];
            for (int t = 0; t < owner.Length; t++)
            {
                var c = (world[tri[3 * t]] + world[tri[3 * t + 1]] + world[tri[3 * t + 2]]) / 3f;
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
                // the procedural dressing of a block in the group is replaced (even when no AI triangle landed on it)
                var root = b.transform.Find("Tide_" + b.blockId);
                if (root != null) foreach (var r in root.GetComponentsInChildren<Renderer>(true)) if (!(r is ParticleSystemRenderer)) r.enabled = false;
                if (pi.Count == 0) continue;
                var m = new Mesh { name = "AI_" + name + "_" + b.blockId, indexFormat = pv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(pv); m.SetNormals(pn); m.SetUVs(0, pu); m.SetColors(new Color32[pv.Count]); m.SetTriangles(pi, 0);
                m.RecalculateBounds(); m.UploadMeshData(false);
                var go = new GameObject("TideAI_" + b.blockId);
                go.transform.SetPositionAndRotation(origin, Quaternion.identity);
                go.transform.SetParent(b.transform, true);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.On;
                b.Broken += _ => { if (go != null) go.SetActive(false); };
                b.WentOutOfBounds += _ => { if (go != null) go.SetActive(false); };
                made++;
            }
            Debug.Log("[Tide] AI " + name + " fitted to " + blocks.Count + " blocks (" + made + " pieces, " + owner.Length + " tris), size " + all.size);
            return made;
        }

        /// <summary>Replaces the hero cannon's look with the AI cannon, in barrel space (pitches with the barrel). The breech end and the
        /// underside line up with the hero mesh; uniform scale (the smaller of the height and width fits) so it never looks stretched.</summary>
        public static bool ApplyCannon(Transform barrel, Transform carriage)
        {
            if (!Enabled || barrel == null) return false;
            var mesh = Load("Cannon"); if (mesh == null) { Debug.Log("[Tide] AI Cannon missing"); return false; }
            Bounds tb = default; bool any = false; var hide = new List<Renderer>();
            foreach (var parent in new[] { barrel, carriage })
            {
                if (parent == null) continue;
                foreach (var r in parent.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!r.name.StartsWith("Tw")) continue;
                    hide.Add(r);
                    foreach (var c in Corners(r.bounds))
                    {
                        var p = barrel.InverseTransformPoint(c);
                        if (!any) { tb = new Bounds(p, Vector3.zero); any = true; } else tb.Encapsulate(p);
                    }
                }
            }
            if (!any) return false;
            var src = mesh.vertices; var b = mesh.bounds;
            float s = Mathf.Min(tb.size.y / Mathf.Max(1e-4f, b.size.y), tb.size.z / Mathf.Max(1e-4f, b.size.z));
            var go = new GameObject("TideAI_Cannon"); go.transform.SetParent(barrel, false);
            go.transform.localScale = Vector3.one * s;
            go.transform.localPosition = new Vector3(tb.min.x - b.min.x * s, tb.min.y - b.min.y * s, tb.center.z - b.center.z * s);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = Mat("Cannon"); mr.shadowCastingMode = ShadowCastingMode.On;
            foreach (var r in hide) r.enabled = false;
            Debug.Log("[Tide] AI cannon fitted x" + s + " target " + tb.size);
            return true;
        }

        static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int i = 0; i < 8; i++) yield return new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
        }
    }
}
