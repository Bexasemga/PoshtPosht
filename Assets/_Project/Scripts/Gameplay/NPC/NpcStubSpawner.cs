using System.Collections.Generic;
using Posht.Core.Events;
using UnityEngine;
using UnityEngine.AI;

namespace Posht.Gameplay.NPC
{
    /// <summary>Расставляет NPC-заглушки по NavMesh вокруг якорей (детерминированно по seed).</summary>
    public sealed class NpcStubSpawner : MonoBehaviour
    {
        public NpcStub prefab;
        public Transform[] anchors;
        public int perAnchor = 5;
        public float spread = 8f;
        public int seed = 7;

        readonly List<NpcStub> _spawned = new();
        public IReadOnlyList<NpcStub> Spawned => _spawned;

        public void Init(EventBus events)
        {
            var rng = new System.Random(seed);
            int n = 0;
            foreach (var a in anchors)
            {
                if (!a) continue;
                for (int i = 0; i < perAnchor; i++)
                {
                    var p = a.position + new Vector3((float)(rng.NextDouble() * 2 - 1), 0, (float)(rng.NextDouble() * 2 - 1)) * spread;
                    if (!NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas)) continue;
                    var npc = Instantiate(prefab, hit.position, Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0), transform);
                    npc.name = $"NPC_{n++:00}";
                    npc.Init(events, seed * 100 + n);
                    TintVisual(npc, rng);
                    _spawned.Add(npc);
                }
            }
        }

        static void TintVisual(NpcStub npc, System.Random rng)
        {
            var r = npc.GetComponentInChildren<Renderer>();
            if (!r) return;
            var block = new MaterialPropertyBlock();
            var c = Color.HSVToRGB((float)rng.NextDouble(), 0.35f, 0.75f);
            block.SetColor("_BaseColor", c);
            r.SetPropertyBlock(block);
        }
    }
}
