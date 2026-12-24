using Posht.Core;
using Posht.Gameplay.NPC;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Станция метро под павильоном (2026-12-24): размеры общие с BlenderScripts/generate_metro.py (M_*). Коллайдеры — в greybox
    /// (до запекания NavMesh), модели — в арт-слое, люди и поезд — корень «[Metro]», свет, звук и движение — App/MetroStation.
    /// Координаты — относительно центра павильона, станция уходит на +Z.
    /// </summary>
    public static class ChorsuMetroBuilder
    {
        public const float Z0 = -3.6f, Z1 = 5.92f, Floor = -6.12f, HalfStair = 2.3f, HallEnd = 11f, HalfHall = 4.6f, HalfPlatform = 4.4f, HalfTrack = 8.3f, End = 47f,
                           HoleEnd = 4.4f, Rail = Floor - 1.15f + 0.19f, TrackX = 6.35f;

        /// <summary>Проём в земле под павильоном (мировые x, z).</summary>
        public static Rect Hole(Vector3 c) => new(c.x - HalfStair, c.z + Z0, 2 * HalfStair, HoleEnd - Z0);

        public static void Colliders(System.Func<string, Vector3, Vector3, GameObject> box, Vector3 c)
        {
            void B(string n, float x0, float x1, float y0, float y1, float z0, float z1) =>
                box("Pavilion_U_" + n, c + new Vector3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new Vector3(x1 - x0, y1 - y0, z1 - z0));
            // лестница — гладкий пандус под ступенями
            var dir = new Vector3(0, Floor, Z1 - Z0);
            var ramp = box("Pavilion_U_Ramp", c + new Vector3(0, Floor / 2, (Z0 + Z1) / 2), new Vector3(2 * HalfStair, 0.4f, dir.magnitude));
            ramp.transform.rotation = Quaternion.LookRotation(dir);
            ramp.transform.position -= ramp.transform.up * 0.2f;
            B("Floor", -HalfHall, HalfHall, Floor - 0.4f, Floor, Z1 - 0.2f, End);
            B("StairTop", -HalfStair, HalfStair, -0.75f, -0.55f, HoleEnd, Z1);
            B("HallTop", -HalfHall, HalfHall, -2f, -1.8f, Z1, HallEnd);
            B("Vault", -HalfTrack, HalfTrack, -0.75f, -0.55f, HallEnd, End);
            B("EndN", -HalfTrack, HalfTrack, Floor - 1.2f, -0.6f, End, End + 0.3f);
            foreach (float s in new[] { -1f, 1f })
            {
                void S(string n, float a, float b, float y0, float y1, float z0, float z1) => B(n, s > 0 ? a : -b, s > 0 ? b : -a, y0, y1, z0, z1);
                S("Kerb", HalfStair, HalfStair + 0.24f, -0.5f, 0.95f, Z0, HoleEnd);
                S("StairWall", HalfStair, HalfStair + 0.3f, Floor, -0.5f, Z0, Z1);
                S("Wing", HalfStair, HalfHall, Floor, -1.8f, Z1 - 0.3f, Z1);
                S("HallWall", HalfHall, HalfHall + 0.3f, Floor, -1.8f, Z1, HallEnd);
                S("EndS", 3.4f, HalfTrack, Floor - 1.2f, -0.6f, HallEnd - 0.25f, HallEnd);
                S("TrackWall", HalfTrack, HalfTrack + 0.3f, Floor - 1.2f, -0.6f, HallEnd, End);
                S("Track", HalfPlatform, HalfTrack, Floor - 1.5f, Floor - 1.15f, HallEnd, End);
                // край платформы: игрока и тачку держит, камеру — нет (слой NPC, как у грузчиков)
                var edge = box("Pavilion_U_Edge", c + new Vector3(s * (HalfPlatform - 0.1f), Floor + 1.5f, (HallEnd + End) / 2), new Vector3(0.1f, 3f, End - HallEnd));
                edge.layer = ProjectLayers.NPC;
            }
            for (int i = 0; i < 5; i++) { float x = -2.9f + i * 1.45f; B("Gate", x - 0.15f, x + 0.15f, Floor, Floor + 1.1f, 8.92f, 10.28f); }
            foreach (float s in new[] { -1f, 1f }) B("Fence", s > 0 ? 3.05f : -HalfHall, s > 0 ? HalfHall : -3.05f, Floor, Floor + 1f, 9.5f, 9.7f);
            B("Desk", -HalfHall, -HalfHall + 1f, Floor, Floor + 2.5f, 7f, 9.7f);
            foreach (float z in Columns) B("Column", -0.55f, 0.55f, Floor, Floor + 3f, z - 0.55f, z + 0.55f);
            foreach (float z in Benches) B("Bench", -0.25f, 0.25f, Floor, Floor + 0.95f, z - 1.3f, z + 1.3f);
        }

        static readonly float[] Benches = { 17.5f, 29f, 40.5f }, Columns = { 21f, 25.2f, 32.8f, 37f };   // generate_metro.COLS
        const string Props = ChorsuArtDresser.EnvFolder + "/Props";

        public static void Dress(Transform art, ChorsuArtDresser.Report rep)
        {
            var root = new GameObject("Art_MetroStation").transform;
            root.SetParent(art, false);
            foreach (var n in new[] { "Stairs", "Hall", "Platform" })
            {
                var go = ChorsuArtDresser.Place($"{Props}/SM_Metro_{n}.fbx", root, ChorsuArtDresser.MetroCenter, 0, rep);
                if (!go) continue;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        /// <summary>Пассажиры и поезд. actor(модель, родитель, точка, поворот) — фабрика людей ChorsuAmbientLifeBuilder.</summary>
        public static void Life(System.Func<string, Transform, Vector3, float, GameObject> stand, System.Func<string, Transform, Vector3, float, GameObject> sit)
        {
            var old = GameObject.Find("[Metro]");
            if (old) Object.DestroyImmediate(old);
            var root = new GameObject("[Metro]").transform;
            root.position = ChorsuArtDresser.MetroCenter;
            Transform Sub(Transform p, string n) { var t = new GameObject(n).transform; t.SetParent(p, false); return t; }
            var people = Sub(root, "People");
            void Scene(string n, MarketScene.Kind kind, bool seated, params (string m, float x, float z, float yaw)[] who)
            {
                var g = Sub(people, n);
                foreach (var (m, x, z, yaw) in who) (seated ? sit : stand)(m, g, root.TransformPoint(new Vector3(x, Floor, z)), yaw);
                g.gameObject.AddComponent<MarketScene>().kind = kind;
            }
            Scene("Bench0", MarketScene.Kind.Bench, true, ("Granny", 0.12f, 17.0f, 90), ("Student", 0.12f, 18.1f, 90));
            Scene("Bench1", MarketScene.Kind.Bench, true, ("Businessman", -0.12f, 28.6f, -90), ("Kelin", 0.12f, 29.4f, 90));
            Scene("Bench2", MarketScene.Kind.Bench, true, ("ElderWhite", -0.12f, 40.6f, -90));
            Scene("WaitR", MarketScene.Kind.Chat, false, ("Youth", 3.2f, 21.4f, 75), ("YoungWoman", 3.0f, 22.5f, 110));
            Scene("WaitL", MarketScene.Kind.Chat, false, ("Worker", -3.1f, 25.0f, -80), ("Uncle", -3.0f, 26.2f, -110));
            Scene("Tourist", MarketScene.Kind.Chat, false, ("Tourist", 1.6f, 13.4f, 0));
            Scene("Far", MarketScene.Kind.Chat, false, ("BuyerF", 3.1f, 35.8f, 90), ("Girl", 2.7f, 36.6f, 100));
            Scene("Cash", MarketScene.Kind.Chat, false, ("BuyerM", -2.95f, 8.2f, -90));
            var train = Sub(root, "Train");
            var rep = new ChorsuArtDresser.Report();
            for (int i = 0; i < 2; i++)
            {
                var car = ChorsuArtDresser.Place($"{Props}/SM_Metro_Car.fbx", train, train.position, i * 180f, rep);
                if (!car) continue;
                car.transform.localPosition = new Vector3(0, 0, i == 0 ? 8.5f : -8.5f);
                foreach (var r in car.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
            }
            train.localPosition = new Vector3(TrackX, Rail, (HallEnd + End) / 2);
            Debug.Log($"[Metro] пассажиров {people.GetComponentsInChildren<Animator>(true).Length}, вагонов {train.childCount}, не найдено {rep.Missing.Count}");
        }
    }
}
