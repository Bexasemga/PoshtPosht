using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Размеры и точки машины из Blender (`SM_Car_*.rig.json` рядом с FBX, пишет `car_kit.write_rig`):
    /// колёса, руль, место, глаза, приборы, магнитола, брелок, коллайдеры. Оси — как у модели в Unity.
    /// </summary>
    [System.Serializable]
    public sealed class CarRig
    {
        [System.Serializable] public sealed class Gauge { public float[] pos; public float radius, min, max; }
        [System.Serializable] public sealed class Gauges { public Gauge speed, rpm, fuel, temp; }
        [System.Serializable] public sealed class Box { public float[] center, size; }

        public string name = "Minivan", title = "Карвон";
        public float length = 3.44f, width = 1.42f, height = 1.9f;
        public float wheelRadius = 0.27f, wheelX = 0.6f, wheelZFront = 1.06f, wheelZBack = -1.06f;
        public float[] steer = { -0.33f, 1.1f, 1.02f }, steerAxis = { 0f, 0.5f, -0.866f };
        public float steerRadius = 0.19f;
        public float[] seat = { -0.33f, 0.66f, 0.5f }, eye = { -0.33f, 1.5f, 0.42f }, exit = { -1.45f, 0f, 0.4f };
        public float[] gaugeAxis, gaugeUp, gaugeRight;
        public Gauges gauges;
        public float speedMax = 140f, rpmMax = 7f;
        public float[] odo, radio, radioNormal, dome, plush, plateFront, plateBack, headlightL;
        public float[] wiperAxis, wiperAcross, wiperAlong, wiperL, wiperR, dashTop;
        public float dashHalfW = 0.6f;
        public Box[] colliders;

        public bool HasCabin => gauges != null && gauges.speed != null && gauges.speed.pos != null && gaugeAxis != null;

        public static Vector3 V(float[] a, Vector3 fallback = default) => a != null && a.Length >= 3 ? new Vector3(a[0], a[1], a[2]) : fallback;

        public Vector3 Steer => V(steer);
        public Vector3 SteerAxis => V(steerAxis, new Vector3(0f, 0.5f, -0.866f)).normalized;
        public Vector3 Seat => V(seat);
        public Vector3 Eye => V(eye);
        public Vector3 Exit => V(exit);

        /// <summary>Старый микровэн (Фаза 5), если json нет: те же числа, что были константами.</summary>
        public static CarRig Default => new();

        public static CarRig Parse(TextAsset json)
        {
            if (!json) return Default;
            try { return JsonUtility.FromJson<CarRig>(json.text) ?? Default; }
            catch (System.Exception e) { Debug.LogWarning($"[CarRig] {json.name}: {e.Message}"); return Default; }
        }
    }
}
