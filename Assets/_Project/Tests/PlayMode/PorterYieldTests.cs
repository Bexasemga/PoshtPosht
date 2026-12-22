using System.Collections;
using NUnit.Framework;
using Posht.Core;
using Posht.Gameplay.NPC;
using UnityEngine;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>Грузчик на пути машины отходит, а не держит её как столб (вэн вставал у бахчи на базаре).</summary>
    public sealed class PorterYieldTests
    {
        [UnityTest]
        public IEnumerator Porter_StepsAside_VehiclePasses([Values(3f, 14f)] float speed)
        {
            var at = new Vector3(500f, 0f, 500f);
            var porter = new GameObject("Porter") { layer = ProjectLayers.NPC };
            porter.transform.position = at;
            var cap = porter.AddComponent<CapsuleCollider>(); cap.radius = 0.3f; cap.height = 1.7f; cap.center = Vector3.up * 0.85f;
            var rb = porter.AddComponent<Rigidbody>(); rb.isKinematic = true;
            porter.AddComponent<PorterWalker>().Configure(new[] { at + Vector3.forward * 0.8f, at - Vector3.forward * 0.4f }, 1.2f);

            var car = new GameObject("Car") { layer = ProjectLayers.Cart };
            car.transform.position = at + new Vector3(-20f, 0f, 0f);
            var box = car.AddComponent<BoxCollider>(); box.size = new Vector3(4.2f, 1.4f, 1.7f); box.center = Vector3.up * 0.9f;
            var body = car.AddComponent<Rigidbody>(); body.mass = 1100f; body.useGravity = false;
            body.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionY;
            body.linearVelocity = Vector3.right * speed;

            float end = Time.time + 34f / speed;
            float nearest = 99f;
            while (Time.time < end)
            {
                body.AddForce(Vector3.right * Mathf.Clamp((speed - body.linearVelocity.x) * 10f, -12f, 6f), ForceMode.Acceleration);
                nearest = Mathf.Min(nearest, Vector3.Distance(box.ClosestPoint(rb.position + Vector3.up * 0.85f), rb.position + Vector3.up * 0.85f));
                yield return new WaitForFixedUpdate();
            }
            Debug.Log($"[Porter] {speed} м/с: машина прошла {car.transform.position.x - at.x + 20f:0.0} м, ближе всего {nearest:0.00} м");
            Assert.Greater(car.transform.position.x, at.x + 4f, "машина проехала мимо грузчика");
            Assert.Greater(nearest, 0.25f, "грузчик отошёл с линии, а не прошёл сквозь машину");
            Object.Destroy(porter); Object.Destroy(car);
        }
    }
}
