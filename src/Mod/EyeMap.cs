using System;
using RampSolver;
using UnityEngine;

namespace Instachange
{
    /// <summary>
    /// Where places are on the screen. The same as Camera.WorldToScreenPoint, but the engine is only asked for four places, once for each way the camera stands: from these all others follow, because in front of a lens a place on the screen
    /// times its distance grows evenly with the place on the map. It is asked for hundreds of places in each frame, and every question to the engine is slow.
    /// </summary>
    internal sealed class EyeMap
    {
        public struct Seen { public double x, y, z; }

        private static readonly EyeMap s_One = new EyeMap();
        public Vector3 from, up, forward, right; public double fov, width, height;
        private double m_X, m_Y, m_Z; private double[] m_Right = new double[3], m_Up = new double[3], m_Ahead = new double[3];
        /// <summary>Goes up each time the camera stands otherwise, or the screen has another size.</summary>
        public int Times { get; private set; }

        /// <summary>For the camera as it is now.</summary>
        public static EyeMap Of(Camera eye)
        {
            var o = s_One; var t = eye.transform; Vector3 from = t.position, up = t.up, forward = t.forward, right = t.right; double fov = eye.fieldOfView, width = Screen.width, height = Screen.height;
            if (o.Times > 0 && Same(o.from, from) && Same(o.up, up) && Same(o.forward, forward) && Same(o.right, right) && o.fov == fov && o.width == width && o.height == height) return o;
            o.from = from; o.up = up; o.forward = forward; o.right = right; o.fov = fov; o.width = width; o.height = height; o.Times++; o.Ask(eye); return o;
        }
        private static bool Same(Vector3 a, Vector3 b) => a.x == b.x && a.y == b.y && a.z == b.z;

        private void Ask(Camera eye)
        {
            const float kNear = 300, kSide = 150; Func<Vector3, double[]> ask = p => { var s = eye.WorldToScreenPoint(p); return new[] { (double)s.x * s.z, (double)s.y * s.z, s.z }; };
            var a = ask(from + forward * kNear); double[] r = ask(from + forward * kNear + right * kSide), u = ask(from + forward * kNear + up * kSide), f = ask(from + forward * (2 * kNear));
            for (int i = 0; i < 3; i++) { m_Right[i] = (r[i] - a[i]) / kSide; m_Up[i] = (u[i] - a[i]) / kSide; m_Ahead[i] = (f[i] - a[i]) / kNear; } m_X = a[0] - m_Ahead[0] * kNear; m_Y = a[1] - m_Ahead[1] * kNear; m_Z = a[2] - m_Ahead[2] * kNear;
        }

        public Seen At(P p) => At(p.x, p.y, p.z);
        public Seen At(double px, double py, double pz)
        {
            double x = px - from.x, y = py - from.y, z = pz - from.z, r = x * right.x + y * right.y + z * right.z, u = x * up.x + y * up.y + z * up.z, f = x * forward.x + y * forward.y + z * forward.z;
            double far = m_Z + m_Right[2] * r + m_Up[2] * u + m_Ahead[2] * f, by = 1 / (Math.Abs(far) < 1e-6 ? 1e-6 : far); return new Seen { x = (m_X + m_Right[0] * r + m_Up[0] * u + m_Ahead[0] * f) * by, y = (m_Y + m_Right[1] * r + m_Up[1] * u + m_Ahead[1] * f) * by, z = far };
        }
    }
}
