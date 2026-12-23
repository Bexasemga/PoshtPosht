using System.Linq;
using Posht.App;
using Posht.Core;
using Posht.Gameplay.NPC;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Площадка праздников «[Festival]» (северная площадь, между хаузом и метро) и участок своей лавки «[MyStall]» у дороги к куполу.
    /// Здесь только расстановка; что показывать по часам и по уровню — App/Festival и App/MyStall. Дети выключаются в игре целиком.
    /// Далеко от зон уважения (мечеть, медресе) — проверяется при сборке.
    /// </summary>
    public static partial class ChorsuAmbientLifeBuilder
    {
        static readonly Vector3 FeastPos = new(-6.5f, 0f, 87f), StallPos = new(-3.5f, 0f, 57f);
        const string PropsDir = "Assets/_Project/Art/Models/Environment/Props", StallsDir = "Assets/_Project/Art/Models/Stalls";
        static ChorsuArtDresser.Report _feastRep;

        static GameObject Prop(string name, Transform parent, Vector3 local, float yaw, bool solid = true)
        {
            var path = name.StartsWith("Stall_") ? $"{StallsDir}/SM_{name}.fbx" : name.StartsWith("Flora_") ? $"{ChorsuArtDresser.EnvFolder}/Flora/SM_{name}.fbx" : $"{PropsDir}/SM_{name}.fbx";
            var go = ChorsuArtDresser.Place(path, parent, Ground(parent.TransformPoint(new Vector3(local.x, 0, local.z))) + Vector3.up * local.y, parent.eulerAngles.y + yaw, _feastRep);
            if (!go) return null;
            if (solid) { ChorsuPropsDresser.AddBoundsCollider(go); go.layer = ProjectLayers.Environment; }
            return go;
        }

        static Transform Child(Transform root, string name)
        {
            var t = new GameObject(name).transform; t.SetParent(root, false); return t;
        }

        static void Carve(Transform t, Vector3 size)
        {
            var o = t.gameObject.AddComponent<NavMeshObstacle>();
            o.shape = NavMeshObstacleShape.Box; o.center = Vector3.up * (size.y / 2f); o.size = size; o.carving = true; o.carveOnlyStationary = true;
        }

        static void MarketGroup(Transform parent, string name, MarketScene.Kind kind, params (string model, Vector3 local, float yaw)[] people)
        {
            var g = Child(parent, name);
            foreach (var (m, p, y) in people) Actor(m, g, parent.TransformPoint(p), parent.eulerAngles.y + y);
            g.gameObject.AddComponent<MarketScene>().kind = kind;
        }

        /// <summary>Сидящие на курпаче у дастархана (высота подушки 0.12 м).</summary>
        static void SitGroup(Transform parent, string name, Vector3 c, params (string model, Vector3 off, float yaw)[] people)
        {
            var g = Child(parent, name);
            foreach (var (m, p, y) in people) Sit(m, g, Ground(parent.TransformPoint(c + p)) + Vector3.up * 0.12f, parent.eulerAngles.y + y);
            g.gameObject.AddComponent<MarketScene>().kind = MarketScene.Kind.Tapchan;
        }

        static void Musician(Transform parent, string model, Performer.Play play, string instrument, Vector3 local, float yaw)
        {
            var go = Actor(model, parent, parent.TransformPoint(local), parent.eulerAngles.y + yaw);
            if (!go) return;
            go.name = "Musician_" + instrument;
            var anim = go.GetComponentInChildren<Animator>();
            // точка крепления в метрах от ступней: рот карнайчи, грудь дойриста, живот рубабиста
            var (pos, rot, l, r) = play switch
            {
                Performer.Play.Horn when instrument == "Karnay" => (new Vector3(0, 1.50f, 0.17f), Quaternion.Euler(-24, 0, 0), new Vector3(-0.03f, -0.03f, 0.52f), new Vector3(0.03f, -0.03f, 0.22f)),
                Performer.Play.Horn => (new Vector3(0, 1.49f, 0.16f), Quaternion.Euler(22, 0, 0), new Vector3(-0.02f, -0.02f, 0.30f), new Vector3(0.02f, -0.02f, 0.16f)),
                Performer.Play.Drum => (new Vector3(-0.08f, 1.32f, 0.34f), Quaternion.Euler(-8, 25, 0), new Vector3(-0.17f, -0.17f, -0.03f), new Vector3(0.06f, -0.02f, 0.07f)),
                _ => (new Vector3(0.05f, 1.10f, 0.24f), Quaternion.Euler(0, 180, 12) , new Vector3(0.62f, 0.10f, 0.02f), new Vector3(-0.02f, 0.02f, 0.15f)),
            };
            var hold = new GameObject("Hold").transform;
            hold.SetParent(go.transform, false); hold.localPosition = pos; hold.localRotation = rot;
            var ins = ChorsuArtDresser.Place($"{PropsDir}/SM_{instrument}.fbx", hold, hold.position, 0, _feastRep);
            if (ins) { ins.transform.localPosition = Vector3.zero; ins.transform.localRotation = Quaternion.identity; }
            if (play == Performer.Play.Lute) hold.localRotation = Quaternion.Euler(0, 0, 12);
            Transform Grip(string n, Vector3 p) { var t = new GameObject(n).transform; t.SetParent(hold, false); t.localPosition = p; return t; }
            var perf = anim.gameObject.AddComponent<Performer>();
            perf.play = play; perf.instrument = hold; perf.left = Grip("GripL", l); perf.right = Grip("GripR", r);
        }

        internal static void BuildFeast()
        {
            _feastRep = new ChorsuArtDresser.Report();
            var root = new GameObject("[Festival]").transform;
            root.position = Ground(FeastPos);
            Carve(root, new Vector3(11f, 1.5f, 8.5f));

            var nav = Child(root, "Navruz");
            Prop("Kazan_Sumalak", nav, new Vector3(-1.3f, 0, 0), 180);
            Prop("Kazan_Sumalak", nav, new Vector3(1.5f, 0, 0.3f), 160);
            Prop("Fair_TastingTable", nav, new Vector3(4.2f, 0, -0.5f), 90);
            Prop("Garland_Flags_8m", nav, new Vector3(-4f, 3.9f, 3.2f), 0, false);
            Prop("StreetLamp", nav, new Vector3(-4.1f, 0, 3.2f), 180); Prop("StreetLamp", nav, new Vector3(4.1f, 0, 3.2f), 0);
            MarketGroup(nav, "Cooks", MarketScene.Kind.Chat, ("Granny", new Vector3(-1.4f, 0, 1.25f), 180), ("BuyerF", new Vector3(1.6f, 0, 1.5f), 180), ("Kelin", new Vector3(0.2f, 0, 1.6f), 190));
            MarketGroup(nav, "Dance", MarketScene.Kind.Dance, ("YoungWoman", new Vector3(-3.4f, 0, -2.2f), 20), ("Girl", new Vector3(-2.2f, 0, -2.6f), -10));
            Musician(nav, "Vendor2", Performer.Play.Drum, "Doira", new Vector3(-4.2f, 0, -0.6f), 90);

            var mus = Child(root, "Music");
            Prop("Dastarkhan", mus, Vector3.zero, 0, false);
            Musician(mus, "ElderWhite", Performer.Play.Lute, "Rubab", new Vector3(-0.9f, 0, 2.1f), 180);
            Musician(mus, "SpiceSeller", Performer.Play.Drum, "Doira", new Vector3(0.5f, 0, 2.2f), 185);
            SitGroup(mus, "Listeners", Vector3.zero, ("Elder", new Vector3(-0.8f, 0, 0.92f), 180), ("Aka", new Vector3(0.8f, 0, 0.92f), 180), ("Opa", new Vector3(-0.8f, 0, -0.92f), 0), ("Student", new Vector3(0.8f, 0, -0.92f), 0));
            MarketGroup(mus, "Crowd", MarketScene.Kind.Chat, ("Tourist", new Vector3(2.9f, 0, -2.1f), -40), ("YoungWoman", new Vector3(-2.9f, 0, -2.0f), 40), ("Boy", new Vector3(3.3f, 0, -0.6f), -80));

            var plov = Child(root, "Plov");
            Prop("Kazan_Plov", plov, new Vector3(-3.6f, 0, 1.4f), 150);
            Prop("Dastarkhan", plov, new Vector3(1.6f, 0, 1.6f), 0, false);
            Prop("Dastarkhan", plov, new Vector3(1.6f, 0, -1.7f), 0, false);
            MarketGroup(plov, "Oshpaz", MarketScene.Kind.Chat, ("Restaurateur", new Vector3(-3.4f, 0, 2.9f), 185), ("Worker", new Vector3(-4.9f, 0, 1.2f), 90));
            int k = 0; var guests = new[] { "Elder", "Uncle", "Aka", "Worker", "Granny2", "Opa", "Youth", "BuyerM" };
            foreach (float z in new[] { 1.6f, -1.7f })
                SitGroup(plov, "Guests" + k, new Vector3(1.6f, 0, z), (guests[k++], new Vector3(-0.8f, 0, 0.92f), 180), (guests[k++], new Vector3(0.8f, 0, 0.92f), 180), (guests[k++], new Vector3(-0.8f, 0, -0.92f), 0), (guests[k++], new Vector3(0.8f, 0, -0.92f), 0));
            Musician(plov, "ElderWhite", Performer.Play.Lute, "Rubab", new Vector3(-1.4f, 0, -2.6f), 40);

            var wed = Child(root, "Wedding");
            Prop("Wedding_Table", wed, new Vector3(0, 0, 2.6f), 180);
            Prop("Fair_NavruzArch", wed, new Vector3(0, 0, 4.1f), 0);
            foreach (float x in new[] { -5f, 5f }) { Prop("StreetLamp", wed, new Vector3(x * 0.82f, 0, 3.3f), x < 0 ? 180 : 0); Prop("Tub_Oleander", wed, new Vector3(x * 0.6f, 0, 3.4f), 0); }
            Prop("Garland_Bulbs_8m", wed, new Vector3(-4f, 3.9f, 3.3f), 0, false);
            MarketGroup(wed, "Couple", MarketScene.Kind.Chat, ("Businessman", new Vector3(-0.45f, 0, 3.45f), 180), ("Kelin", new Vector3(0.45f, 0, 3.45f), 180));
            Musician(wed, "Vendor2", Performer.Play.Horn, "Karnay", new Vector3(-4.6f, 0, 0.6f), 75);
            Musician(wed, "Restaurateur", Performer.Play.Horn, "Karnay", new Vector3(-4.6f, 0, -0.7f), 65);
            Musician(wed, "SpiceSeller", Performer.Play.Horn, "Surnay", new Vector3(-4.2f, 0, -1.9f), 55);
            Musician(wed, "Porter", Performer.Play.Drum, "Doira", new Vector3(-3.4f, 0, -2.8f), 35);
            MarketGroup(wed, "Dance", MarketScene.Kind.Dance, ("YoungWoman", new Vector3(-0.9f, 0, -0.2f), 160), ("Youth", new Vector3(0.6f, 0, -0.4f), 200), ("BuyerF", new Vector3(1.7f, 0, 0.5f), 230),
                ("Uncle", new Vector3(-0.1f, 0, -1.7f), 10), ("Girl", new Vector3(1.6f, 0, -1.5f), -40));
            MarketGroup(wed, "Guests", MarketScene.Kind.Chat, ("Granny", new Vector3(3.6f, 0, 0.8f), -100), ("Opa", new Vector3(3.8f, 0, -0.3f), -90), ("Elder", new Vector3(3.4f, 0, -1.6f), -60), ("Boy", new Vector3(2.9f, 0, -2.4f), -40));

            BuildMyStall();
            foreach (var z in Object.FindObjectsByType<Posht.Gameplay.World.RespectZone>(FindObjectsSortMode.None))
                if ((z.transform.position - root.position).magnitude < 60f) Debug.LogError($"[Feast] площадка рядом с {z.name}");
            foreach (Transform c in root) c.gameObject.SetActive(false);
            Debug.Log($"[Feast] площадка {root.position}, лавка {StallPos}: моделей {_feastRep.Placed}, не найдено {_feastRep.Missing.Count}; чужие предметы на месте: {Overlap(FeastPos, new Vector3(5f, 1f, 4f))} | {Overlap(StallPos, new Vector3(2.6f, 1f, 2.6f))}");
        }

        static string Overlap(Vector3 c, Vector3 half)
        {
            var hits = Physics.OverlapBox(c + Vector3.up * 1.4f, half, Quaternion.identity, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore)
                .Where(h => !h.transform.root.name.StartsWith("[")).Select(h => h.name).Distinct().ToArray();
            return hits.Length == 0 ? "нет" : string.Join(", ", hits);
        }

        static void BuildMyStall()
        {
            var root = new GameObject("[MyStall]").transform;
            root.SetPositionAndRotation(Ground(StallPos), Quaternion.Euler(0, 90, 0));      // лицом к дороге метро → купол
            Carve(root, new Vector3(6.5f, 1.5f, 3.2f));
            var l0 = Child(root, "Level0");
            Prop("Crates_Empty_A", l0, new Vector3(-1.1f, 0, 0), 15); Prop("Crates_Empty_B", l0, new Vector3(1.0f, 0, -0.2f), -10); Prop("InfoBoard", l0, new Vector3(0, 0, 0.8f), 0);
            var l1 = Child(root, "Level1");
            Prop("Stall_MelonPile_W22", l1, Vector3.zero, 0); Prop("Crates_Empty_A", l1, new Vector3(1.9f, 0, -0.3f), 20); Prop("Pot_Marigold", l1, new Vector3(-1.6f, 0, 0.8f), 0);
            var l2 = Child(root, "Level2");
            Prop("Stall_Fruit_W30", l2, new Vector3(-0.2f, 0, 0), 0); Prop("Stall_DriedFruit_W22", l2, new Vector3(2.6f, 0, 0), 0); Prop("Sack_Stack", l2, new Vector3(-2.4f, 0, -0.2f), 10); Prop("Pot_Geranium_A", l2, new Vector3(-2.1f, 0, 0.9f), 0);
            var l3 = Child(root, "Level3");
            Prop("Stall_Fruit_W30", l3, new Vector3(-1.6f, 0, 0), 0); Prop("Stall_Spice_W30", l3, new Vector3(1.6f, 0, 0), 0);
            Prop("Pile_Melons", l3, new Vector3(-4.4f, 0, 0.2f), 0); Prop("Lantern_Pole", l3, new Vector3(3.6f, 0, 0.9f), 0); Prop("Tub_Oleander", l3, new Vector3(-3.3f, 0, 1.2f), 0); Prop("Tub_Oleander", l3, new Vector3(3.5f, 0, 1.4f), 0);
            var ppl = Child(root, "People");
            MarketGroup(ppl, "Trade", MarketScene.Kind.Bargain, ("FruitSeller", new Vector3(0.1f, 0, -0.95f), 0), ("BuyerF", new Vector3(0.3f, 0, 1.75f), 180));
            foreach (var t in new[] { l1, l2, l3, ppl }) t.gameObject.SetActive(false);
        }
    }
}
