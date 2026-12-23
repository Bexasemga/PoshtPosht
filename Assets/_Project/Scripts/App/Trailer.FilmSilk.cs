using System;
using System.Collections.Generic;
using System.Linq;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Фильм: ткань. Сетка точек со связями (Верле + возврат длин), ветер давит на полотно по нормали, прилавок не пускает внутрь.
    /// Рисуется обычным Lit с хан-атласом (<see cref="FilmIkat"/>) с двух сторон, поверх — проход сложением: где свет с обратной
    /// стороны, шёлк просвечивает. Одна и та же ткань — волна над прилавками, платки танцовщиц и фата невесты.
    /// Шаг — от номера кадра, поэтому пересъёмка плана повторяет движение ткани.
    /// </summary>
    public sealed partial class Trailer
    {
        sealed class Cloth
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
            /// <summary>Толчок скоростью: точка сдвигается в прошлом.</summary>
            public void Kick(Func<Vector3, Vector3> vel, float dt)
            {
                float h = dt / Sub;
                for (int i = 0; i < N; i++) { var v = vel(P(i)); _qx[i] -= v.x * h; _qy[i] -= v.y * h; _qz[i] -= v.z * h; }
            }

            /// <summary>Перед шагом, в главном потоке: дальше шаг считается где угодно — полотна независимы и идут по ядрам.</summary>
            public void Prepare() { _boxed = Box; if (_boxed) { _toBox = Box.worldToLocalMatrix; _fromBox = Box.localToWorldMatrix; } }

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
                    foreach (var p in Pins)
                    {
                        var t = p.at(); int i = p.i;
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
                foreach (var ball in Balls)
                {
                    var c = ball.c(); float r = ball.r, r2 = r * r;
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

        // ------------------------------------------------------------------ материалы
        readonly Texture2D[] _ikat = new Texture2D[FilmIkat.Count];
        readonly Dictionary<string, Material> _litMats = new();

        Texture2D IkatTex(int k)
        {
            k = ((k % FilmIkat.Count) + FilmIkat.Count) % FilmIkat.Count;
            if (_ikat[k]) return _ikat[k];
            int n = _preview ? 512 : 1024;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, false) { name = "Ikat" + k, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            t.LoadRawTextureData(WithMips(FilmIkat.Draw(k, n), n)); t.Apply(false, true);
            return _ikat[k] = t;
        }

        /// <summary>Уровни уменьшения вручную: LoadRawTextureData ждёт все разом.</summary>
        static byte[] WithMips(byte[] p0, int n)
        {
            var all = new List<byte>(n * n * 6); all.AddRange(p0); var p = p0;
            while (n > 1)
            {
                int m = n / 2; var q = new byte[m * m * 4];
                for (int y = 0; y < m; y++)
                    for (int x = 0; x < m; x++)
                        for (int c = 0; c < 4; c++)
                            q[(y * m + x) * 4 + c] = (byte)((p[(y * 2 * n + x * 2) * 4 + c] + p[(y * 2 * n + x * 2 + 1) * 4 + c] + p[((y * 2 + 1) * n + x * 2) * 4 + c] + p[((y * 2 + 1) * n + x * 2 + 1) * 4 + c] + 2) >> 2);
                all.AddRange(q); p = q; n = m;
            }
            return all.ToArray();
        }

        /// <summary>Обычный Lit: цвет или картинка, гладкость; emit — светится сам (бумага фонарика).</summary>
        Material LitMat(string key, Texture2D tex, Color col, float smooth, Color? emit = null)
        {
            if (_litMats.TryGetValue(key, out var m) && m) return m;
            // у светящихся берём за основу лампочку прилавка: вариант шейдера с _EMISSION в сборке уже есть
            var bulb = emit.HasValue ? Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(x => x.name == "M_PAL_BulbAmber") : null;
            m = bulb ? new Material(bulb) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = "Film_" + key;
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", col); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
            if (emit.HasValue) { m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", tex); m.SetColor("_EmissionColor", emit.Value); }
            return _litMats[key] = m;
        }

        Material SilkMat(int k) => LitMat("silk" + k, IkatTex(k), Color.white, T("silk.smooth", 0.52f));
        Material SilkGlow(int k) => FxMat("silkglow" + k, IkatTex(k), true, T("silk.glow", 1f), 0f);

        // ------------------------------------------------------------------ волна шёлка над рядами
        sealed class Drape { public Cloth C; public Transform Cover; public float At, Off; public Vector3 Side, Fwd, Tan; public bool Gone, Free, Loose; public float Low; public Vector3[] Lead; public int Tex; public float Seed; }

        readonly List<Drape> _drapes = new();
        float _gust;

        /// <summary>Шёлк, накинутый на прилавок: сзади свисает немного, сверху лежит, спереди — почти до пола, с мягкими складками.</summary>
        Drape MakeDrape(Transform cover, int tex, float at, int grid = 31)
        {
            var s = cover.localScale;                                     // коробка: ширина, высота, глубина прилавка
            float w = s.x * 1.04f, top = s.z * 0.90f, back = 0.45f, front = s.y * 0.86f, len = back + top + front;
            float seed = cover.position.x * 1.7f + cover.position.z * 2.3f;
            Vector3 Rest(float u, float v)
            {
                float d = v * len, x = (u - 0.5f) * w, y, z;
                float fold = Mathf.Sin(u * 21f + seed) * 0.5f + Mathf.Sin(u * 43f + seed * 1.7f) * 0.25f;
                if (d < back) { y = s.y - (back - d) * 0.98f; z = -top * 0.5f - 0.03f - (back - d) * 0.12f; }
                else if (d < back + top) { y = s.y + 0.02f + 0.02f * Mathf.Sin(u * 9f + d * 5f + seed); z = -top * 0.5f + (d - back); }
                else { float h = d - back - top; y = s.y - h * 0.985f; z = top * 0.5f + 0.03f + h * 0.10f + fold * 0.055f * Mathf.Clamp01(h * 1.6f); }
                // углы у края слегка подобраны
                return cover.position + cover.rotation * new Vector3(x, y, z);
            }
            var c = new Cloth("Silk", grid, grid, w, len, Rest, SilkMat(tex), SilkGlow(tex), new Vector2(2f, 0.92f))
            {
                Box = null, Air = T("silk.air", 7f), Damp = 0.25f, Hall = true,
            };
            _spawned.Add(c.Go);
            var at0 = cover.position; at0.y = 0f; at0 = at0.normalized;
            // касательная к кругу зала по ходу камеры: туда полотна и плывут, поэтому дольше остаются в кадре
            return new Drape { C = c, Cover = cover, At = at, Tex = tex, Seed = seed, Side = cover.forward, Fwd = cover.right, Tan = new Vector3(at0.z, 0f, -at0.x), Low = 0.5f + 0.5f * Mathf.Sin(seed * 3.1f) };
        }

        /// <summary>Полотно, которое уже парит под куполом: ветер держит его на высоте.</summary>
        Drape MakeLoose(Vector3 c0, float yaw, float w, float len, int tex, int grid = 25)
        {
            float seed = c0.x * 1.3f + c0.z * 2.1f; float cy = Mathf.Cos(yaw * Mathf.Deg2Rad), sy = Mathf.Sin(yaw * Mathf.Deg2Rad);
            Vector3 Rest(float u, float v)
            {
                float x = (u - 0.5f) * w * 0.86f, z = (v - 0.5f) * len * 0.80f, y = 0.42f * Mathf.Sin(v * 6.5f + seed) + 0.22f * Mathf.Sin(u * 7.5f + seed * 2f + v * 4f);
                return c0 + new Vector3(x * cy + z * sy, y, -x * sy + z * cy);
            }
            var c = new Cloth("Loose", grid, grid, w, len, Rest, SilkMat(tex), SilkGlow(tex), new Vector2(1.35f, 0.95f)) { Air = T("silk.air", 7f), Damp = 0.25f, Iter = 9, Hall = true };
            _spawned.Add(c.Go);
            var at0 = new Vector3(c0.x, 0f, c0.z).normalized;
            return new Drape { C = c, At = -99f, Tex = tex, Seed = seed, Side = -at0, Tan = new Vector3(at0.z, 0f, -at0.x), Free = true, Loose = true, Lead = new Vector3[0], Low = 0.5f };
        }

        /// <summary>
        /// Шаг волны: у каждого полотна свой старт. Передний край подхватывают три «невидимые руки» и ведут вверх и к проходу,
        /// потом отпускают — дальше только ветер. heading — куда летит камера; полотна идут чуть навстречу ей.
        /// </summary>
        void SilkTick(float sec, float dt, Vector3 heading, Func<Vector3, Vector3, Color> through)
        {
            var cam = _cam.transform.position; float hover = T("silk.hover", 0.95f), hold = T("silk.hold", 1.15f);
            _silkNow = sec; _fly.Clear();
            foreach (var d in _drapes)
            {
                if (d.Gone) continue;
                float t = sec - d.At;
                d.C.Through = through;
                if (t < 0f)
                {
                    // лежит; просвет зависит от камеры, но дальние пересчитываем редко
                    if ((_frame & 3) == 0 || (d.C.Centre - cam).sqrMagnitude < 144f) d.C.Upload(cam);
                    continue;
                }
                var c = d.C; int row = c.H - 1;                                   // передний нижний край
                if (d.Lead == null)
                {
                    d.Lead = new Vector3[c.W];
                    for (int i = 0; i < c.W; i++) d.Lead[i] = c.P(c.At(i, row));
                    c.Box = d.Cover; c.BoxC = new Vector3(0f, 0.5f, 0f); c.BoxE = new Vector3(0.49f, 0.485f, 0.44f);
                    for (int i = 0; i < c.W; i++)
                    {
                        if (i != 0 && i != c.W - 1 && i % 6 != 0) continue;
                        int k = i;
                        c.Pin(c.At(k, row), () => Lead(d, k, _silkNow - d.At, heading));
                    }
                }
                if (!d.Free && t > hold) { d.Free = true; c.Release(); }
                float gust = d.Loose ? 1f : Mathf.Clamp01(t / 0.5f);
                c.Wind = p =>
                {
                    float k = sec * 0.8f + d.Seed;
                    var n = new Vector3(Mathf.PerlinNoise(p.x * 0.50f + k, p.y * 0.55f) - 0.5f, Mathf.PerlinNoise(p.y * 0.50f + 7f, p.z * 0.55f + k) - 0.5f, Mathf.PerlinNoise(p.z * 0.50f + 3f, p.x * 0.55f - k) - 0.5f) * (d.Loose ? 6.4f : 7.5f);
                    float high = Mathf.InverseLerp(2.6f, 7.5f, p.y);
                    float up = d.Loose ? hover : Mathf.Lerp(Mathf.Lerp(2.3f, 3.2f, d.Low), hover + 0.15f, high);
                    return (Vector3.up * up + d.Side * Mathf.Lerp(2.7f, 0.5f, high) + d.Tan * Mathf.Lerp(1.6f, 2.3f, high) + n) * gust;
                };
                c.Gravity = d.Free ? 3.2f : 7f;
                c.Prepare(); _fly.Add(c);
                if (c.Centre.y > 24f) { d.Gone = true; c.Go.SetActive(false); }
            }
            System.Threading.Tasks.Parallel.ForEach(_fly, c => { c.Step(dt); c.Fill(cam); });
            foreach (var c in _fly) c.Push();
        }

        float _silkNow; readonly List<Cloth> _fly = new();

        Vector3 Lead(Drape d, int i, float t, Vector3 heading)
        {
            float e = Mathf.Clamp01(t / 1.25f), up = e * e * (3f - 2f * e), u = i / (float)(d.C.W - 1) - 0.5f;
            // край выгибается парусом: середина опережает углы
            float bow = 1f - 4f * u * u;
            return d.Lead[i] + Vector3.up * (up * (2.5f + 0.9f * d.Low + 0.5f * bow)) + d.Side * (Mathf.Sin(e * Mathf.PI * 0.55f) * (1.35f + 0.55f * bow)) + d.Tan * (up * 0.9f) - d.Fwd * (u * 0.4f * up);
        }
    }
}
