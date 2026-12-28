using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.Graphics
{
    /// <summary>
    /// Мокрые следы на сухом полу: подошвы, копыта, полосы колёс — и круги по воде там, где ступили в лужу. Один меш на 1024 прямоугольника по кругу
    /// (новый ложится на место самого старого), форму и высыхание рисует шейдер Posht/WetPrint. Пока следов нет, меш выключен и ничего не стоит.
    /// </summary>
    public sealed class WetPrints : MonoBehaviour
    {
        public enum Kind { Shoe, Wheel, Hoof, Ring }
        public const int Max = 1024;

        [StructLayout(LayoutKind.Sequential)]
        struct Vert { public Vector3 P; public Vector4 A; public Vector4 B; }   // A: u, v, вид, рождение; B: сила, жизнь, длина, путь

        static readonly int NowId = Shader.PropertyToID("_PoshtPrintNow");
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
        readonly Vert[] _v = new Vert[Max * 4];
        Mesh _mesh; Material _mat; MeshRenderer _r;
        int _next; bool _dirty;
        float _last;

        /// <summary>Сколько следов поставлено с запуска (проверка).</summary>
        public int Count { get; private set; }

        public static WetPrints Create(Transform parent)
        {
            var shader = Resources.Load<Shader>("Shaders/WetPrint");
            if (!shader) return null;
            var go = new GameObject("FX_WetPrints", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            var w = go.AddComponent<WetPrints>();
            w._mat = new Material(shader) { name = "M_WetPrint" };
            var m = w._mesh = new Mesh { name = "WetPrints" };
            m.MarkDynamic();
            m.SetVertexBufferParams(Max * 4, new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4));
            m.SetVertexBufferData(w._v, 0, 0, w._v.Length, 0, Quiet);
            var t = new ushort[Max * 6];
            for (int i = 0; i < Max; i++)
            {
                int k = i * 6, v = i * 4;
                t[k] = (ushort)v; t[k + 1] = (ushort)(v + 1); t[k + 2] = (ushort)(v + 2); t[k + 3] = (ushort)v; t[k + 4] = (ushort)(v + 2); t[k + 5] = (ushort)(v + 3);
            }
            m.SetIndexBufferParams(t.Length, IndexFormat.UInt16);
            m.SetIndexBufferData(t, 0, 0, t.Length, Quiet);
            m.SetSubMesh(0, new SubMeshDescriptor(0, t.Length) { bounds = new Bounds(Vector3.zero, Vector3.one * 4000f), vertexCount = Max * 4 }, Quiet);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 4000f);
            go.GetComponent<MeshFilter>().sharedMesh = m;
            w._r = go.GetComponent<MeshRenderer>();
            w._r.sharedMaterial = w._mat; w._r.shadowCastingMode = ShadowCastingMode.Off; w._r.receiveShadows = false; w._r.enabled = false;
            w._r.localBounds = m.bounds;
            return w;
        }

        void OnDestroy() { if (_mesh) Destroy(_mesh); if (_mat) Destroy(_mat); }

        /// <summary>След: середина, направление, половины размеров (м), сила 0..1, сколько секунд сохнет; path — пройденный путь (рисунок шины).</summary>
        public void Add(Kind kind, Vector3 at, Vector3 along, float halfLength, float halfWidth, float power, float life, float path = 0f)
        {
            along.y = 0f;
            var f = along.sqrMagnitude < 1e-6f ? Vector3.forward : along.normalized;
            var r = new Vector3(f.z, 0f, -f.x) * halfWidth; f *= halfLength;
            at.y += 0.004f;
            int i = _next * 4; _next = (_next + 1) % Max;
            var b = new Vector4(power, life, halfLength, path);
            void Put(int k, Vector3 p, float u, float v) => _v[k] = new Vert { P = p, A = new Vector4(u, v, (float)kind, Time.time), B = b };
            Put(i, at - r - f, -1f, -1f); Put(i + 1, at - r + f, -1f, 1f); Put(i + 2, at + r + f, 1f, 1f); Put(i + 3, at + r - f, 1f, -1f);
            _dirty = true;
            _last = Mathf.Max(_last, Time.time + life);
            Count++;
        }

        void LateUpdate()
        {
            bool on = Time.time < _last;
            if (_r.enabled != on) _r.enabled = on;
            if (!on) return;
            Shader.SetGlobalFloat(NowId, Time.time);
            if (!_dirty) return;
            _dirty = false;
            _mesh.SetVertexBufferData(_v, 0, 0, _v.Length, 0, Quiet);      // 180 КБ, только когда появился новый след
        }
    }
}
