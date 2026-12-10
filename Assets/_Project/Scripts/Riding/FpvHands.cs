using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Руки от первого лица: дети камеры (near clip 0.05), без теней. Покачиваются в такт шагам,
    /// отстают при повороте взгляда и пружиной возвращаются; держат предмет в точке Hold, при осмотре подносят к глазам.
    /// Модели — простые примитивы (рукав + кисть), в 3-м лице выключены (FootRideTarget.OnFirstPerson).
    /// </summary>
    public sealed class FpvHands : MonoBehaviour
    {
        Transform _left, _right;
        Quaternion _lastCamRot;
        Vector3 _sway, _swayVel;
        FootRideTarget _foot;
        PlayerSpeed _speed;

        public Transform Hold { get; private set; }
        public HandsState State { get; set; }

        public delegate float PlayerSpeed();

        public static FpvHands Create(Camera cam, FootRideTarget foot, PlayerSpeed speed, Material skinBase)
        {
            var go = new GameObject("FpvHands");
            go.transform.SetParent(cam.transform, false);
            var h = go.AddComponent<FpvHands>();
            h._foot = foot;
            h._speed = speed;
            var skin = Tint(skinBase, new Color(0.86f, 0.64f, 0.48f));
            var sleeve = Tint(skinBase, new Color(0.9f, 0.86f, 0.74f));
            h._left = h.Arm("Hand_L", skin, sleeve, -1);
            h._right = h.Arm("Hand_R", skin, sleeve, 1);
            h.Hold = new GameObject("Hold").transform;
            h.Hold.SetParent(go.transform, false);
            foot.Hands = h;
            go.SetActive(foot.IsFirstPerson);
            return h;
        }

        static Material Tint(Material src, Color c)
        {
            var m = src ? new Material(src) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
            return m;
        }

        Transform Arm(string name, Material skin, Material sleeve, int side)
        {
            var root = new GameObject(name).transform;
            root.SetParent(transform, false);
            Part(root, PrimitiveType.Capsule, new Vector3(0, 0, -0.17f), new Vector3(0.075f, 0.14f, 0.075f), Quaternion.Euler(90, 0, 0), sleeve);
            Part(root, PrimitiveType.Cube, new Vector3(0, 0, 0.02f), new Vector3(0.075f, 0.035f, 0.1f), Quaternion.identity, skin);
            Part(root, PrimitiveType.Cube, new Vector3(-side * 0.045f, 0.005f, 0.0f), new Vector3(0.022f, 0.022f, 0.06f), Quaternion.Euler(0, side * 25f, 0), skin); // большой палец
            return root;
        }

        static void Part(Transform parent, PrimitiveType t, Vector3 pos, Vector3 scale, Quaternion rot, Material m)
        {
            var g = GameObject.CreatePrimitive(t);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = rot;
            g.transform.localScale = scale;
            var r = g.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        void OnEnable() { _lastCamRot = transform.parent ? transform.parent.rotation : Quaternion.identity; _sway = Vector3.zero; }

        void LateUpdate()
        {
            var w = Feel.Walk;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            var cam = transform.parent;

            // инерция: поворот взгляда за кадр (градусы) → руки отстают, пружина возвращает
            var d = Quaternion.Inverse(_lastCamRot) * cam.rotation;
            _lastCamRot = cam.rotation;
            var e = d.eulerAngles;
            float yaw = Mathf.DeltaAngle(0, e.y), pitch = Mathf.DeltaAngle(0, e.x);
            var push = new Vector3(-yaw, pitch, 0f) * w.handSway;
            _swayVel += push / dt * 0.02f;
            _swayVel += (-w.handSpring * w.handSpring * _sway - 2f * w.handSpring * _swayVel) * dt;
            _sway += _swayVel * dt;
            _sway = Vector3.ClampMagnitude(_sway, 0.08f);

            // покачивание в такт шагам (полный шаг = два «ухода» вниз)
            float speed01 = Mathf.Clamp01((_speed?.Invoke() ?? 0f) / 4.2f);
            float ph = _foot ? _foot.BobPhase : 0f;
            var bob = new Vector3(Mathf.Cos(ph * 0.5f), -Mathf.Abs(Mathf.Sin(ph * 0.5f)), 0f) * (w.handBob * speed01);

            bool holding = State != HandsState.Empty;
            bool inspect = State == HandsState.Inspecting;
            float apart = holding ? w.handsApart * 0.55f : w.handsApart;
            float down = inspect ? 0.12f : w.handsDown * (holding ? 0.75f : 1f);
            float fwd = inspect ? w.inspectDistance : w.handsForward;
            float k = 1f - Mathf.Exp(-12f * dt);
            Place(_left, new Vector3(-apart, -down, fwd) + bob + _sway, holding ? 30f : 8f, k);
            Place(_right, new Vector3(apart, -down, fwd) + new Vector3(-bob.x, bob.y, 0f) + _sway, holding ? -30f : -8f, k);
            var holdPos = new Vector3(0f, -down + 0.06f, fwd + 0.04f) + (inspect ? Vector3.zero : bob + _sway);
            Hold.localPosition = Vector3.Lerp(Hold.localPosition, holdPos, k);
        }

        static void Place(Transform t, Vector3 pos, float roll, float k)
        {
            t.localPosition = Vector3.Lerp(t.localPosition, pos, k);
            t.localRotation = Quaternion.Slerp(t.localRotation, Quaternion.Euler(-8f, 0f, roll), k);
        }
    }
}
