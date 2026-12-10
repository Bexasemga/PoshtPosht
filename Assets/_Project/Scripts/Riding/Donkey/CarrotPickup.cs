using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Пучок моркови у дороги: ишак проезжает рядом — «Хрум!», +доверие, обида проходит. Появляется снова через 20 с.</summary>
    public sealed class CarrotPickup : MonoBehaviour
    {
        public float Respawn = 20f;
        float _hiddenUntil;
        Renderer[] _rs;

        public static CarrotPickup Create(Transform parent, Vector3 pos, Material orange, Material green)
        {
            var root = new GameObject("Carrots");
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            for (int i = 0; i < 3; i++)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(c.GetComponent<Collider>());
                c.transform.SetParent(root.transform, false);
                c.transform.localPosition = new Vector3((i - 1) * 0.09f, 0.55f, 0f);
                c.transform.localRotation = Quaternion.Euler(0, 0, (i - 1) * 12f);
                c.transform.localScale = new Vector3(0.08f, 0.16f, 0.08f);
                c.GetComponent<Renderer>().sharedMaterial = orange;
                var top = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(top.GetComponent<Collider>());
                top.transform.SetParent(c.transform, false);
                top.transform.localPosition = new Vector3(0, 1.1f, 0);
                top.transform.localScale = new Vector3(1.4f, 0.6f, 1.4f);
                top.GetComponent<Renderer>().sharedMaterial = green;
            }
            var col = root.AddComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = 1.4f;
            col.center = Vector3.up * 0.6f;
            root.layer = Posht.Core.ProjectLayers.Triggers;
            return root.AddComponent<CarrotPickup>();
        }

        void Awake() => _rs = GetComponentsInChildren<Renderer>();

        void Update()
        {
            bool vis = Time.time >= _hiddenUntil;
            foreach (var r in _rs) r.enabled = vis;
            if (vis) transform.Rotate(0, 60f * Time.deltaTime, 0);
        }

        void OnTriggerEnter(Collider other)
        {
            if (Time.time < _hiddenUntil) return;
            var ride = other.GetComponentInParent<DonkeyRide>();
            if (!ride || !ride.Controlled) return;
            ride.Treat();
            _hiddenUntil = Time.time + Respawn;
        }
    }
}
