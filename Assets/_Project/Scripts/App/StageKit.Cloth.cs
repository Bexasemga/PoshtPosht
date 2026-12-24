using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Ткань. Сетка точек со связями (Верле + возврат длин), ветер давит на полотно по нормали. Рисуется обычным Lit с двух сторон,
    /// поверх — проход сложением: где свет с обратной стороны, шёлк просвечивает.
    /// </summary>
    public abstract partial class StageKit
    {
        private protected sealed class Cloth
        {
            public readonly int W, H, N;
            readonly float[] _x, _y, _z, _qx, _qy, _qz, _im;
            readonly int[] _a, _b; readonly float[] _l, _k;
            readonly Vector3[] _v, _n, _gv; readonly Color[] _c;
            readonly Mesh _mesh, _glow;
            readonly float _cell;
            public readonly GameObject Go;
            public readonly List<(int i, Func<Vector3> at)> Pins = new();
            /// <summary>Ветер в точке, м/с.</summary>
            public Func<Vector3, Vector3> Wind;
            /// <summary>Сколько света проходит насквозь: (точка, нормаль стороны, обращённой от камеры) → яркость и цвет.</summary>
            public Func<Vector3, Vector3, Color> Through;
            public float Air = 9f, Gravity = 9.8f, Damp = 0.35f;
            public int Iter = 12, Sub = 2;
            public bool Frozen;
            // ящик прилавка: внутрь нельзя
            public Transform Box; public Vector3 BoxC, BoxE; Matrix4x4 _toBox, _fromBox; bool _boxed;
            /// <summary>Козырёк павильона в центре зала (кольцо r 5.3–7.8, верх 4.7): полотна ложатся на него, а не проходят насквозь.</summary>
            public bool Hall;
            // круглые препятствия (голова, корпус, юбка): центр и радиус
            public readonly List<(Func<Vector3> c, float r)> Balls = new();

            public Cloth(string name, int w, int h, float width, float height, Func<float, float, Vector3> rest, Material mat, Material glow, Vector2 tile)
            {
                W = w; H = h; N = w * h;
                _x = new float[N]; _y = new float[N]; _z = new float[N]; _qx = new float[N]; _qy = new float[N]; _qz = new float[N]; _im = new float[N];
                _v = new Vector3[N * 2]; _n = new Vector3[N * 2]; _gv = new Vector3[N]; _c = new Color[N];
                float dx = width / (w - 1), dy = height / (h - 1);
                _cell = Mathf.Sqrt(dx * dy);
                var uv = new Vector2[N * 2]; var uvg = new Vector2[N];
                for (int j = 0; j < h; j++)
                    for (int i = 0; i < w; i++)
                    {
                        int k = j * w + i; float u = i / (float)(w - 1), v = j / (float)(h - 1);
                        var p = rest(u, v);
                        _x[k] = _qx[k] = p.x; _y[k] = _qy[k] = p.y; _z[k] = _qz[k] = p.z; _im[k] = 1f;
                        uv[k] = uv[k + N] = uvg[k] = new Vector2(u * tile.x, v * tile.y);
                    }
                var a = new List<int>(); var b = new List<int>(); var l = new List<float>(); var ks = new List<float>();
                float diag = Mathf.Sqrt(dx * dx + dy * dy);
                void Link(int i, int j, int i2, int j2, float len, float k)
                {
                    if (i2 < 0 || j2 < 0 || i2 >= w || j2 >= h) return;
                    a.Add(j * w + i); b.Add(j2 * w + i2); l.Add(len); ks.Add(k);
                }
                for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) { Link(i, j, i + 1, j, dx, 1f); Link(i, j, i, j + 1, dy, 1f); }
                for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) { Link(i, j, i + 1, j + 1, diag, 0.35f); Link(i, j, i - 1, j + 1, diag, 0.35f); }
                for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) { Link(i, j, i + 2, j, dx * 2f, 0.045f); Link(i, j, i, j + 2, dy * 2f, 0.045f); }
                _a = a.ToArray(); _b = b.ToArray(); _l = l.ToArray(); _k = ks.ToArray();

                var tri = new int[(w - 1) * (h - 1) * 12]; var tg = new int[(w - 1) * (h - 1) * 6]; int q = 0, g = 0;
                for (int j = 0; j < h - 1; j++)
                    for (int i = 0; i < w - 1; i++)
                    {
                        int p0 = j * w + i, p1 = p0 + 1, p2 = p0 + w, p3 = p2 + 1;
                        tri[q++] = p0; tri[q++] = p2; tri[q++] = p1; tri[q++] = p1; tri[q++] = p2; tri[q++] = p3;
                        tri[q++] = p0 + N; tri[q++] = p1 + N; tri[q++] = p2 + N; tri[q++] = p1 + N; tri[q++] = p3 + N; tri[q++] = p2 + N;
                        tg[g++] = p0; tg[g++] = p2; tg[g++] = p1; tg[g++] = p1; tg[g++] = p2; tg[g++] = p3;
                    }
                _mesh = new Mesh { name = "Film_" + name }; _mesh.MarkDynamic();
                Go = new GameObject("Film_" + name, typeof(MeshFilter), typeof(MeshRenderer));
                Go.GetComponent<MeshFilter>().sharedMesh = _mesh;
                var r = Go.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.On;
                Upload();
                _mesh.uv = uv; _mesh.triangles = tri;
                if (glow)
                {
                    _glow = new Mesh { name = "FilmGlow_" + name }; _glow.MarkDynamic();
                    var gg = new GameObject("Glow", typeof(MeshFilter), typeof(MeshRenderer));
                    gg.transform.SetParent(Go.transform, false);
                    gg.GetComponent<MeshFilter>().sharedMesh = _glow;
                    var gr = gg.GetComponent<MeshRenderer>(); gr.sharedMaterial = glow; gr.shadowCastingMode = ShadowCastingMode.Off; gr.receiveShadows = false;
                    Array.Copy(_v, _gv, N); _glow.vertices = _gv; _glow.colors = _c; _glow.uv = uvg; _glow.triangles = tg;
                }
            }

            public Vector3 P(int i) => new(_x[i], _y[i], _z[i]);
            public int At(int i, int j) => j * W + i;
            public Vector3 Centre => P(N / 2 + W / 2);
            public void Pin(int i, Func<Vector3> at) { Pins.Add((i, at)); _im[i] = 0f; }
            public void Release() { foreach (var p in Pins) _im[p.i] = 1f; Pins.Clear(); }
            /// <summary>Полотно догоняет свою точку крепления, если его долго не считали: сдвиг целиком, без рывка нитей.</summary>
            public void Rejoin() { if (Pins.Count > 0) { var d = Pins[0].at() - P(Pins[0].i); for (int i = 0; i < N; i++) { _x[i] += d.x; _y[i] += d.y; _z[i] += d.z; _qx[i] = _x[i]; _qy[i] = _y[i]; _qz[i] = _z[i]; } } }
            /// <summary>Толчок скоростью: точка сдвигается в прошлом.</summary>
            public void Kick(Func<Vector3, Vector3> vel, float dt)
            {
                float h = dt / Sub;
                for (int i = 0; i < N; i++) { var v = vel(P(i)); _qx[i] -= v.x * h; _qy[i] -= v.y * h; _qz[i] -= v.z * h; }
            }

            /// <summary>Перед шагом, в главном потоке: дальше шаг считается где угодно — полотна независимы и идут по ядрам.</summary>
            public void Prepare()
            {
                _boxed = Box; if (_boxed) { _toBox = Box.worldToLocalMatrix; _fromBox = Box.localToWorldMatrix; }
                _pinAt.Clear(); foreach (var p in Pins) _pinAt.Add((p.i, p.at()));
                _ballAt.Clear(); foreach (var b in Balls) _ballAt.Add((b.c(), b.r));
            }
            // точки крепления и препятствия на этот шаг: в чужом потоке кости читать нельзя
            readonly List<(int i, Vector3 at)> _pinAt = new(); readonly List<(Vector3 c, float r)> _ballAt = new();

            public void Step(float dt)
            {
                if (Frozen || dt <= 0f) return;
                float h = dt / Sub, keep = Mathf.Exp(-Damp * h);
                Normals();
                for (int s = 0; s < Sub; s++)
                {
                    for (int i = 0; i < N; i++)
                    {
                        if (_im[i] == 0f) continue;
                        float vx = (_x[i] - _qx[i]) / h, vy = (_y[i] - _qy[i]) / h, vz = (_z[i] - _qz[i]) / h;
                        var w = Wind != null ? Wind(new Vector3(_x[i], _y[i], _z[i])) : Vector3.zero;
                        var n = _n[i];
                        float rx = w.x - vx, ry = w.y - vy, rz = w.z - vz, rn = rx * n.x + ry * n.y + rz * n.z;
                        // давление по нормали растёт с квадратом скорости, но за шаг не больше, чем полотно догонит воздух
                        float acc = Mathf.Clamp(Air * Mathf.Abs(rn) * rn * h, -Mathf.Abs(rn) * 0.55f, Mathf.Abs(rn) * 0.55f), tan = Mathf.Min(0.5f, Air * 0.07f * h);
                        vx = (vx + acc * n.x + rx * tan) * keep; vy = (vy + acc * n.y + ry * tan - Gravity * h) * keep; vz = (vz + acc * n.z + rz * tan) * keep;
                        _qx[i] = _x[i]; _qy[i] = _y[i]; _qz[i] = _z[i];
                        _x[i] += vx * h; _y[i] += vy * h; _z[i] += vz * h;
                    }
                    float back = 1f - (s + 1f) / Sub;
                    foreach (var p in _pinAt)
                    {
                        var t = p.at; int i = p.i;
                        // точка крепления идёт к цели по подшагам, а не прыгает
                        _x[i] = Mathf.Lerp(t.x, _x[i], back); _y[i] = Mathf.Lerp(t.y, _y[i], back); _z[i] = Mathf.Lerp(t.z, _z[i], back);
                        _qx[i] = _x[i]; _qy[i] = _y[i]; _qz[i] = _z[i];
                    }
                    for (int it = 0; it < Iter; it++)
                    {
                        for (int c = 0; c < _a.Length; c++)
                        {
                            int i = _a[c], j = _b[c]; float wi = _im[i], wj = _im[j], ws = wi + wj;
                            if (ws == 0f) continue;
                            float dx = _x[j] - _x[i], dy = _y[j] - _y[i], dz = _z[j] - _z[i], d = Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
                            if (d < 1e-6f) continue;
                            float f = (d - _l[c]) / d * _k[c] / ws;
                            dx *= f; dy *= f; dz *= f;
                            _x[i] += dx * wi; _y[i] += dy * wi; _z[i] += dz * wi;
                            _x[j] -= dx * wj; _y[j] -= dy * wj; _z[j] -= dz * wj;
                        }
                    }
                    Collide();
                }
            }

            void Collide()
            {
                if (Hall)
                    for (int i = 0; i < N; i++)
                    {
                        float y = _y[i]; if (y < 4.05f || y > 4.78f || _im[i] == 0f) continue;
                        float q = _x[i] * _x[i] + _z[i] * _z[i]; if (q < 27f || q > 62f) continue;
                        _y[i] = y > 4.35f ? 4.79f : 4.04f; _qx[i] = Mathf.Lerp(_qx[i], _x[i], 0.3f); _qz[i] = Mathf.Lerp(_qz[i], _z[i], 0.3f); _qy[i] = _y[i];
                    }
                if (_boxed)
                {
                    var m = _toBox; var b = _fromBox;
                    for (int i = 0; i < N; i++)
                    {
                        if (_im[i] == 0f) continue;
                        var p = m.MultiplyPoint3x4(new Vector3(_x[i], _y[i], _z[i])) - BoxC;
                        if (Mathf.Abs(p.x) >= BoxE.x || p.y >= BoxE.y || p.y < -BoxE.y || Mathf.Abs(p.z) >= BoxE.z) continue;
                        float up = BoxE.y - p.y, fr = BoxE.z - Mathf.Abs(p.z), sd = BoxE.x - Mathf.Abs(p.x);
                        if (up <= fr && up <= sd) p.y = BoxE.y; else if (fr <= sd) p.z = Mathf.Sign(p.z) * BoxE.z; else p.x = Mathf.Sign(p.x) * BoxE.x;
                        var q = b.MultiplyPoint3x4(p + BoxC);
                        _qx[i] = Mathf.Lerp(_qx[i], _x[i], 0.25f); _qy[i] = Mathf.Lerp(_qy[i], _y[i], 0.25f); _qz[i] = Mathf.Lerp(_qz[i], _z[i], 0.25f);
                        _x[i] = q.x; _y[i] = q.y; _z[i] = q.z;
                    }
                }
                foreach (var ball in _ballAt)
                {
                    var c = ball.c; float r = ball.r, r2 = r * r;
                    for (int i = 0; i < N; i++)
                    {
                        if (_im[i] == 0f) continue;
                        float dx = _x[i] - c.x, dy = _y[i] - c.y, dz = _z[i] - c.z, d2 = dx * dx + dy * dy + dz * dz;
                        if (d2 >= r2 || d2 < 1e-8f) continue;
                        float k = r / Mathf.Sqrt(d2) - 1f;
                        _x[i] += dx * k; _y[i] += dy * k; _z[i] += dz * k;
                    }
                }
            }

            void Normals()
            {
                for (int j = 0; j < H; j++)
                    for (int i = 0; i < W; i++)
                    {
                        int k = j * W + i, l = i > 0 ? k - 1 : k, r = i < W - 1 ? k + 1 : k, d = j > 0 ? k - W : k, u = j < H - 1 ? k + W : k;
                        float ax = _x[r] - _x[l], ay = _y[r] - _y[l], az = _z[r] - _z[l], bx = _x[u] - _x[d], by = _y[u] - _y[d], bz = _z[u] - _z[d];
                        var n = new Vector3(by * az - bz * ay, bz * ax - bx * az, bx * ay - by * ax);
                        float m = n.magnitude; n = m > 1e-9f ? n / m : Vector3.up;
                        _n[k] = n; _n[k + N] = -n;
                    }
            }

            /// <summary>Положить посчитанное в сетку (один раз за кадр). cam — откуда смотрим: просвет зависит от стороны.</summary>
            public void Upload(Vector3 cam = default) { Fill(cam); Push(); }

            public void Push()
            {
                _mesh.vertices = _v; _mesh.normals = _n; _mesh.RecalculateBounds();
                if (_glow != null) { _glow.vertices = _gv; _glow.colors = _c; _glow.RecalculateBounds(); }
            }

            /// <summary>Нормали, вершины и просвет — чистый счёт, можно не в главном потоке.</summary>
            public void Fill(Vector3 cam)
            {
                Normals();
                for (int i = 0; i < N; i++) { var p = new Vector3(_x[i], _y[i], _z[i]); _v[i] = p; _v[i + N] = p; }
                for (int i = 0; i < N; i++)
                {
                    var p = _v[i]; var n = _n[i]; var to = p - cam;
                    if (n.x * to.x + n.y * to.y + n.z * to.z < 0f) n = -n;                 // сторона, обращённая от камеры
                    _gv[i] = p - to.normalized * 0.004f;
                    _c[i] = Through != null ? Through(p, n) : Color.black;
                }
            }
        }

    }
}
