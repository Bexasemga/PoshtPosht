using System.Linq;
using NUnit.Framework;
using Posht.EditorTools.Generators;
using UnityEngine;

namespace Posht.Tests
{
    /// <summary>Контактные тени кладутся по следу предмета, а не по габариту: под беседкой не должно быть чёрного прямоугольника.</summary>
    public class FootprintTests
    {
        static FootprintTracer Trace(params (Vector3 c, Vector3 s)[] boxes)
        {
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var m = new Mesh();
            m.CombineMeshes(boxes.Select(b => new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(b.c, Quaternion.identity, b.s) }).ToArray());
            var f = FootprintTracer.Trace(m, Matrix4x4.identity);
            Object.DestroyImmediate(m);
            FootprintTracer.ClearCache();
            return f;
        }

        [Test]
        public void Crate_IsOneFullSpot()
        {
            var f = Trace((new Vector3(0, 0.5f, 0), new Vector3(1.2f, 1f, 0.8f)));
            Assert.AreEqual(1, f.Parts.Count);
            Assert.AreEqual(0.6f, f.Parts[0].Half.x, 0.03f);
            Assert.AreEqual(0.4f, f.Parts[0].Half.y, 0.03f);
            Assert.Greater(f.Parts[0].Weight, 0.97f);
        }

        [Test]
        public void Arbor_OnlyUnderPosts()
        {
            var f = Trace((new Vector3(0, 2.7f, 0), new Vector3(4.2f, 0.2f, 3.2f)),
                (new Vector3(-1.9f, 1.3f, -1.4f), new Vector3(0.14f, 2.6f, 0.14f)), (new Vector3(1.9f, 1.3f, -1.4f), new Vector3(0.14f, 2.6f, 0.14f)),
                (new Vector3(-1.9f, 1.3f, 1.4f), new Vector3(0.14f, 2.6f, 0.14f)), (new Vector3(1.9f, 1.3f, 1.4f), new Vector3(0.14f, 2.6f, 0.14f)));
            Assert.AreEqual(4, f.Parts.Count, "по пятну на столб");
            Assert.Less(f.Dense, 0.1f);
            foreach (var p in f.Parts)
            {
                Assert.Less(Mathf.Max(p.Half.x, p.Half.y), 0.2f, "пятно не шире столба");
                Assert.AreEqual(1.9f, Mathf.Abs(p.Center.x), 0.12f);
                Assert.AreEqual(1.4f, Mathf.Abs(p.Center.y), 0.12f);
            }
        }

        [Test]
        public void FlatSheet_LeavesNoSpot_OnlyWhatStandsOnIt()
        {
            var f = Trace((new Vector3(0, 0.01f, 0), new Vector3(3f, 0.02f, 2f)), (new Vector3(0.8f, 0.22f, 0.3f), new Vector3(0.4f, 0.4f, 0.4f)));
            Assert.AreEqual(1, f.Parts.Count, "под ковром тени нет");
            Assert.AreEqual(0.8f, f.Parts[0].Center.x, 0.07f);
            Assert.AreEqual(0.3f, f.Parts[0].Center.y, 0.07f);
            Assert.AreEqual(0.2f, f.Parts[0].Half.x, 0.07f);
        }

        [Test]
        public void Table_IsSoftSpotUnderTheTop()
        {
            var legs = new[] { -0.7f, 0.7f }.SelectMany(x => new[] { -0.35f, 0.35f }.Select(z => (new Vector3(x, 0.35f, z), new Vector3(0.06f, 0.7f, 0.06f))));
            var f = Trace(legs.Append((new Vector3(0, 0.72f, 0), new Vector3(1.6f, 0.04f, 0.9f))).ToArray());
            Assert.AreEqual(1, f.Parts.Count);
            Assert.That(f.Parts[0].Weight, Is.InRange(0.45f, 0.9f), "под столешницей — лёгкая тень");
        }

        [Test]
        public void WallsWithoutFloor_AreFilledInside()
        {
            var f = Trace((new Vector3(0, 1.5f, -2), new Vector3(4, 3, 0.2f)), (new Vector3(0, 1.5f, 2), new Vector3(4, 3, 0.2f)),
                (new Vector3(-2, 1.5f, 0), new Vector3(0.2f, 3, 4.2f)), (new Vector3(2, 1.5f, 0), new Vector3(0.2f, 3, 4.2f)));
            Assert.AreEqual(1, f.Parts.Count);
            Assert.Greater(f.Parts[0].Weight, 0.97f);
        }

        [Test]
        public void CornerCounter_SplitsIntoTwoBars()
        {
            var f = Trace((new Vector3(0, 0.5f, -1.75f), new Vector3(4, 1, 0.5f)), (new Vector3(-1.75f, 0.5f, 0.25f), new Vector3(0.5f, 1, 3.5f)));
            Assert.AreEqual(2, f.Parts.Count);
            foreach (var p in f.Parts) Assert.Greater(p.Weight, 0.9f, "полосы без пустых углов");
        }
    }
}
