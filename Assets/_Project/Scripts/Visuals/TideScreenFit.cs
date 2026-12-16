using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Crashverse.Visuals
{
    /// <summary>
    /// One-shot goal framing (PM b29 QA, goal L01_v2_goal.png at 1086x1448): once the camera has stopped moving, the AI cannon is
    /// scaled/placed so its carriage cheeks span ~20-78% of the width at the bottom edge and the muzzle top sits ~57% from the top;
    /// the AI lantern and barrel replace the procedural ones, and every deck prop is resized to its goal width/position.
    /// Render only: the barrel pivot, projectile spawn and colliders are untouched.
    /// </summary>
    public class TideScreenFit : MonoBehaviour
    {
        public Transform cannon;
        Vector3 _lp; Quaternion _lr; int _still, _frames; bool _done;

        void LateUpdate()
        {
            if (_done) return;
            var cam = Camera.main; if (cam == null) return;
            _frames++;
            var t = cam.transform;
            if ((t.position - _lp).sqrMagnitude < 1e-6f && Quaternion.Angle(t.rotation, _lr) < 0.01f) _still++; else _still = 0;
            _lp = t.position; _lr = t.rotation;
            if (_still < 8 && _frames < 600) return;
            _done = true;
            try { FitCannon(cam); } catch (System.Exception e) { Debug.LogWarning("[Tide] cannon fit failed: " + e.Message); }
            try { FitProps(cam); } catch (System.Exception e) { Debug.LogWarning("[Tide] prop fit failed: " + e.Message); }
            enabled = false;
        }

        static Vector3[] Sample(Mesh m, int n)
        {
            var v = m.vertices; int step = Mathf.Max(1, v.Length / n); var r = new List<Vector3>();
            for (int i = 0; i < v.Length; i += step) r.Add(v[i]);
            return r.ToArray();
        }

        void FitCannon(Camera cam)
        {
            if (cannon == null) return;
            var mf = cannon.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) return;
            var pts = Sample(mf.sharedMesh, 120);
            var rot = cannon.parent != null ? cannon.parent.rotation : Quaternion.identity;
            var ct = cam.transform; float best = float.MaxValue; Vector3 bestP = cannon.position; float bestS = 1f, bestD = 1f, bestU = 0f;
            // coarse grid over depth, height (camera space) and scale, then two finer passes around the best; lateral is
            // re-centred per candidate from the viewport offset at that depth
            float D0 = 1.0f, U0 = -4.0f, S0 = 1.0f, dD = 0.7f, dU = 0.4f, dS = 0.7f; int nD = 13, nU = 11, nS = 9;
            for (int pass = 0; pass < 3; pass++)
            {
                for (int id = 0; id < nD; id++)
                for (int iu = 0; iu < nU; iu++)
                for (int isc = 0; isc < nS; isc++)
                {
                    float D = D0 + id * dD, U = U0 + iu * dU, s = S0 + isc * dS;
                    if (D < 0.4f || s < 0.2f) continue;
                    var P = ct.position + ct.forward * D + ct.up * U;
                    Score(cam, pts, P, rot, s, out float cx);
                    float w = 2f * D * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * cam.aspect;
                    var P2 = P + ct.right * (0.49f - cx) * w;
                    float e = Score(cam, pts, P2, rot, s, out cx);
                    if (e < best) { best = e; bestP = P2; bestS = s; bestD = D; bestU = U; }
                }
                dD *= 0.3f; dU *= 0.3f; dS *= 0.3f; nD = nU = nS = 7;
                D0 = bestD - 3 * dD; U0 = bestU - 3 * dU; S0 = bestS - 3 * dS;
            }
            cannon.position = bestP;
            var ps = cannon.parent != null ? cannon.parent.lossyScale.x : 1f;
            cannon.localScale = Vector3.one * (bestS / Mathf.Max(1e-4f, ps));
            Score(cam, pts, bestP, rot, bestS, out float fcx, true);
            Debug.Log("[Tide] AI cannon screen-fit: depth " + Vector3.Dot(bestP - cam.transform.position, cam.transform.forward).ToString("F2") + " m, scale " + bestS.ToString("F2") + ", err " + best.ToString("F4"));
        }

        static float Score(Camera cam, Vector3[] pts, Vector3 P, Quaternion rot, float s, out float cx, bool log = false)
        {
            float top = -9f, minY = 9f, bx0 = 9f, bx1 = -9f, ax0 = 9f, ax1 = -9f; int behind = 0;
            foreach (var p in pts)
            {
                var w = P + rot * (p * s);
                var v = cam.WorldToViewportPoint(w);
                if (v.z < cam.nearClipPlane + 0.05f) { behind++; continue; }
                top = Mathf.Max(top, v.y); minY = Mathf.Min(minY, v.y);
                ax0 = Mathf.Min(ax0, v.x); ax1 = Mathf.Max(ax1, v.x);
                if (v.y < 0.06f && v.y > -0.25f) { bx0 = Mathf.Min(bx0, v.x); bx1 = Mathf.Max(bx1, v.x); }
            }
            cx = (ax0 + ax1) * 0.5f;
            if (bx1 < bx0) { bx0 = ax0; bx1 = ax1; }
            float e = (top - 0.43f) * (top - 0.43f) * 2f + (bx0 - 0.2f) * (bx0 - 0.2f) + (bx1 - 0.78f) * (bx1 - 0.78f);
            if (minY > -0.02f) e += (minY + 0.02f) * (minY + 0.02f) * 4f;  // carriage runs off the bottom edge
            e += behind * 0.05f;
            if (log) Debug.Log("[Tide] cannon frame: top " + top.ToString("F2") + " bottom " + minY.ToString("F2") + " cheeks " + bx0.ToString("F2") + "-" + bx1.ToString("F2"));
            return e;
        }

        // goal targets: centre (cx, cy) and width w, as fractions of the screen WIDTH (the goal image is 1086x1448; the phone is
        // 1080x2340, so y fractions of the height are not comparable, width fractions are). Measured on L01_v2_goal.png.
        static readonly (string item, string ai, float cx, float cy, float w, float h)[] Props = {
            ("TwLantern", "Lantern", 0.058f, 0.500f, 0.112f, 0.193f),
            ("TwBarrelL", "Barrel", 0.090f, 0.371f, 0.125f, 0.157f),
            ("TwCrate", null, 0.185f, 0.348f, 0.170f, 0.129f),
            ("TwBarrelR", null, 0.915f, 0.394f, 0.140f, 0.221f) };

        void FitProps(Camera cam)
        {
            foreach (var (item, ai, cx, cy, w, h) in Props)
            {
                var go = GameObject.Find(item); if (go == null) { Debug.Log("[Tide] prop " + item + " not found"); continue; }
                Transform target = go.transform;
                if (ai != null)
                {
                    var mesh = TideAiModels.Load(ai);
                    if (mesh != null)
                    {
                        foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                        var a = new GameObject("TideAI_" + ai).transform; a.SetParent(go.transform.parent, true);
                        var f = cam.transform.forward; f.y = 0f; if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
                        a.SetPositionAndRotation(go.transform.position, Quaternion.LookRotation(f.normalized)); // its front (-z) toward the camera
                        a.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var mr = a.gameObject.AddComponent<MeshRenderer>(); mr.sharedMaterial = TideAiModels.Mat(ai); mr.shadowCastingMode = ShadowCastingMode.On;
                        target = a;
                    }
                }
                FitRect(cam, target, cx, cy, w, h);
            }
        }

        /// <summary>Projects the item's enabled mesh vertices (not renderer AABB corners, which bloat rotated meshes).</summary>
        static bool ViewRect(Camera cam, Transform t, out Rect r)
        {
            r = default; bool any = false; float a0 = 9f, a1 = -9f, b0 = 9f, b1 = -9f;
            foreach (var rd in t.GetComponentsInChildren<Renderer>(false))
            {
                if (!rd.enabled) continue;
                var mf = rd.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var v = mf.sharedMesh.vertices; int step = Mathf.Max(1, v.Length / 1500);
                for (int i = 0; i < v.Length; i += step)
                {
                    var p = cam.WorldToViewportPoint(mf.transform.TransformPoint(v[i])); if (p.z <= cam.nearClipPlane) continue;
                    a0 = Mathf.Min(a0, p.x); a1 = Mathf.Max(a1, p.x); b0 = Mathf.Min(b0, p.y); b1 = Mathf.Max(b1, p.y); any = true;
                }
            }
            if (any) r = Rect.MinMaxRect(a0, b0, a1, b1);
            return any;
        }

        static bool WorldCentre(Transform t, out Vector3 c)
        {
            c = Vector3.zero; bool any = false; Bounds b = default;
            foreach (var rd in t.GetComponentsInChildren<Renderer>(false))
            {
                if (!rd.enabled) continue;
                if (!any) { b = rd.bounds; any = true; } else b.Encapsulate(rd.bounds);
            }
            c = b.center; return any;
        }

        /// <summary>PM b30 QA (b31): the deck prop meshes are authored in world coordinates, so their pivot is metres away from the
        /// mesh; scaling the pivot threw the crate and right barrel off screen. Now: scale about the visible bounds centre until the
        /// on-screen width (fraction of screen width) matches the goal, then slide in the camera plane until the projected centre
        /// matches the goal centre. y targets are width fractions above the bottom edge.</summary>
        static void FitRect(Camera cam, Transform t, float cx, float cy, float w, float h)
        {
            float aspect = cam.aspect;
            for (int it = 0; it < 8; it++)
            {
                if (!ViewRect(cam, t, out var r) || r.width < 1e-4f) { Debug.Log("[Tide] prop " + t.name + " not projectable"); return; }
                // fit by both width and height (heights as width fractions too): the geometric mean keeps the goal's area
                float rh = r.height / aspect;
                float kw = w / r.width, kh = rh > 1e-4f ? h / rh : kw;
                float k = Mathf.Clamp(Mathf.Sqrt(kw * kh), 0.2f, 5f);
                if (WorldCentre(t, out var c))
                {
                    t.localScale *= k;
                    t.position = c + (t.position - c) * k;
                }
                if (!ViewRect(cam, t, out r)) return;
                // PM b31 QA (b32): depth of the visible centre, not the pivot (procedural props have pivots metres from the mesh)
                var vc = WorldCentre(t, out var wc) ? wc : t.position;
                float D = Mathf.Max(0.3f, Vector3.Dot(vc - cam.transform.position, cam.transform.forward));
                float vw = 2f * D * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * aspect, vh = vw / aspect;
                // cy is a fraction of the screen width above the bottom; viewport y is a fraction of the height
                t.position += cam.transform.right * (cx - r.center.x) * vw + cam.transform.up * (cy * aspect - r.center.y) * vh;
            }
            if (ViewRect(cam, t, out var fr)) Debug.Log("[Tide] prop " + t.name + " framed x " + fr.xMin.ToString("F3") + "-" + fr.xMax.ToString("F3") + " y " + fr.yMin.ToString("F3") + "-" + fr.yMax.ToString("F3") + " w " + fr.width.ToString("F3"));
        }
    }
}
