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

        // goal targets (viewport, y up): x range and bottom y
        static readonly (string item, string ai, float x0, float x1, float y0)[] Props = {
            ("TwLantern", "Lantern", 0.0f, 0.125f, 0.31f),
            ("TwBarrelL", "Barrel", -0.01f, 0.11f, 0.12f),
            ("TwCrate", null, 0.08f, 0.28f, 0.15f),
            ("TwBarrelR", null, 0.87f, 1.01f, 0.15f) };

        void FitProps(Camera cam)
        {
            foreach (var (item, ai, x0, x1, y0) in Props)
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
                FitRect(cam, target, x0, x1, y0);
            }
        }

        static bool ViewRect(Camera cam, Transform t, out Rect r)
        {
            r = default; bool any = false; float a0 = 9f, a1 = -9f, b0 = 9f, b1 = -9f;
            foreach (var rd in t.GetComponentsInChildren<Renderer>(false))
            {
                if (!rd.enabled) continue;
                var bb = rd.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3((i & 1) == 0 ? bb.min.x : bb.max.x, (i & 2) == 0 ? bb.min.y : bb.max.y, (i & 4) == 0 ? bb.min.z : bb.max.z);
                    var v = cam.WorldToViewportPoint(c); if (v.z <= 0f) continue;
                    a0 = Mathf.Min(a0, v.x); a1 = Mathf.Max(a1, v.x); b0 = Mathf.Min(b0, v.y); b1 = Mathf.Max(b1, v.y); any = true;
                }
            }
            if (any) r = Rect.MinMaxRect(a0, b0, a1, b1);
            return any;
        }

        /// <summary>Scale about the item's own position until its on-screen width matches, then slide it in the camera plane so its
        /// left edge and bottom match (a few iterations; perspective makes it non-linear).</summary>
        static void FitRect(Camera cam, Transform t, float x0, float x1, float y0)
        {
            for (int it = 0; it < 6; it++)
            {
                if (!ViewRect(cam, t, out var r) || r.width < 1e-4f) return;
                t.localScale *= Mathf.Clamp((x1 - x0) / r.width, 0.25f, 4f);
                if (!ViewRect(cam, t, out r)) return;
                float D = Mathf.Max(0.3f, Vector3.Dot(t.position - cam.transform.position, cam.transform.forward));
                float h = 2f * D * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), w = h * cam.aspect;
                t.position += cam.transform.right * ((x0 + x1) * 0.5f - r.center.x) * w + cam.transform.up * (y0 - r.yMin) * h;
            }
            if (ViewRect(cam, t, out var fr)) Debug.Log("[Tide] prop " + t.name + " framed x " + fr.xMin.ToString("F2") + "-" + fr.xMax.ToString("F2") + " y " + fr.yMin.ToString("F2") + "-" + fr.yMax.ToString("F2"));
        }
    }
}
