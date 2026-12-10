using Posht.Core;
using Posht.Gameplay.World;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Ездовой ишак из модели: коллайдер, Rigidbody, седло, DonkeyRide + DonkeyMount. Полигон и базар — одинаково.</summary>
    public static class DonkeyFactory
    {
        public static DonkeyMount Spawn(GameObject model, Vector3 pos, float yaw, RideCamera cam, RideTouchControls ui, Transform parent = null)
        {
            var root = new GameObject("Donkey") { layer = ProjectLayers.Cart };
            if (parent) root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            var visual = model ? Object.Instantiate(model, root.transform) : GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Visual";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            foreach (var c in visual.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            var anim = visual.AddComponent<DonkeyAnimator>();
            anim.Configure(Feel.Donkey.strideWalk, 0.62f);

            var b = Bounds(visual);
            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 2;
            col.radius = Mathf.Max(0.25f, Mathf.Min(b.extents.x, 0.42f));
            col.height = Mathf.Max(1f, b.size.z * 0.9f);
            col.center = root.transform.InverseTransformPoint(b.center) + Vector3.up * 0.05f;
            col.center = new Vector3(0f, Mathf.Max(col.radius + 0.25f, b.size.y * 0.5f), col.center.z);
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 180f;

            var seat = new GameObject("Seat").transform;
            seat.SetParent(root.transform, false);
            seat.localPosition = new Vector3(0f, b.size.y * 0.66f, root.transform.InverseTransformPoint(b.center).z - b.size.z * 0.05f);

            var ride = root.AddComponent<DonkeyRide>();
            ride.Visual = visual.transform;
            ride.Seat = seat;
            ride.Cam = cam;
            ride.Ui = ui;
            var m = root.AddComponent<DonkeyMount>();
            m.Init(ride);
            return m;
        }

        public static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position + Vector3.up * 0.6f, new Vector3(0.5f, 1.2f, 1.6f));
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
