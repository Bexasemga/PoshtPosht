using NUnit.Framework;
using Posht.Graphics;
using UnityEditor;
using UnityEngine;

namespace Posht.Tests.EditMode
{
    public class GroundWaterTests
    {
        [Test]
        public void Puddle_StretchedAndTurned_WiderAfterRain()
        {
            var go = new GameObject("disc");
            try
            {
                go.transform.SetPositionAndRotation(new Vector3(10f, 0.01f, 5f), Quaternion.Euler(0f, 90f, 0f));
                go.transform.localScale = new Vector3(4f, 1f, 2f);          // длинная ось 2 м смотрит вдоль Z мира
                var map = new PuddleMap(); map.Add(go.transform);
                Assert.IsTrue(map.In(new Vector3(10f, 0f, 6f), 0f, out float y)); Assert.AreEqual(0.01f, y, 1e-4f);
                Assert.IsFalse(map.In(new Vector3(11f, 0f, 5f), 0f, out _), "поперёк лужа вдвое уже");
                var edge = new Vector3(10f, 0f, 6.35f);
                Assert.IsFalse(map.In(edge, 0f, out _)); Assert.IsTrue(map.In(edge, 1f, out _), "после дождя лужа шире");
                Assert.IsFalse(map.In(new Vector3(10f, 4.5f, 5f), 0f, out _), "на галерее над лужей сухо");
            }
            finally { Object.DestroyImmediate(go); }
        }

        /// <summary>Второй UV — номер комнаты: без него ночью дом светится целиком (экспорт однажды его потерял).</summary>
        [Test]
        public void FarCity_KeepsRoomNumbers([Values("N", "S", "E", "W")] string side)
        {
            var m = AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/_Project/Art/Generated/FarCity/M_Far_{side}.asset");
            Assert.IsTrue(m); Assert.Less(m.triangles.Length / 3, 3000);
            float max = 0f; foreach (var c in m.uv2) max = Mathf.Max(max, c.y);
            Assert.Greater(max, 2f, "этажей меньше трёх — это не номера комнат");
        }
    }
}
