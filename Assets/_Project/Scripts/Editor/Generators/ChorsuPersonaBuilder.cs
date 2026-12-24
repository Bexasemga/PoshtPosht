using System.Linq;
using Posht.Gameplay.NPC;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>Место Хошим-бобо: скамья у чайханы, где он сидит каждый день (App/Personas). Пекарь и кузнец уже стоят в своих местах.</summary>
    public static partial class ChorsuAmbientLifeBuilder
    {
        static void BuildPersonas()
        {
            _feastRep = new ChorsuArtDresser.Report();
            Physics.SyncTransforms();
            var old = GameObject.Find("[Personas]"); if (old) Object.DestroyImmediate(old);
            var root = new GameObject("[Personas]").transform;
            var cafe = Find("SM_Cafe_Chaikhana").FirstOrDefault(t => t.position.z > -300f); if (!cafe) { Debug.LogWarning("[Personas] чайхана не найдена"); return; }
            string busy = "";
            foreach (var local in new[] { new Vector3(-4.6f, 0, 2.2f), new Vector3(4.6f, 0, 2.2f), new Vector3(-4.6f, 0, 4f), new Vector3(4.6f, 0, 4f), new Vector3(0, 0, 6f), new Vector3(-6.5f, 0, 1f), new Vector3(6.5f, 0, 1f) })
            {
                var at = cafe.TransformPoint(local); at.y = 0f;
                float yaw = cafe.eulerAngles.y; var side = Quaternion.Euler(0, yaw, 0);
                string who = Overlap(at + side * new Vector3(0.9f, 0, 0.5f), new Vector3(2.2f, 1.1f, 2.2f));
                if (who != "нет") { busy += $"{local}: {who}; "; continue; }
                var e = Child(root, "Elder"); e.SetPositionAndRotation(Ground(at), side);
                Prop("Bench", e, Vector3.zero, 0);
                Sit("ElderWhite", e, e.TransformPoint(new Vector3(0.1f, 0.01f, 0.02f)), yaw);
                e.gameObject.AddComponent<MarketScene>().kind = MarketScene.Kind.Bench;
                Debug.Log($"[Personas] скамья старика {at}; занято: {busy}не найдено {_feastRep.Missing.Count}");
                return;
            }
            Debug.LogWarning("[Personas] у чайханы нет места: " + busy);
        }
    }
}
