using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Посадка на ишака: точка у бока, место в седле, руки на поводьях (IK).</summary>
    public sealed class DonkeyMount : MonoBehaviour, IMountable
    {
        DonkeyRide _ride;

        LineRenderer _reins;
        Transform _head;

        public void Init(DonkeyRide ride)
        {
            _ride = ride;
            foreach (var t in ride.Visual.GetComponentsInChildren<Transform>())
                if (t.name.StartsWith("head_LOD0") || (!_head && t.name.StartsWith("head"))) _head = t;
            var go = new GameObject("Reins");
            go.transform.SetParent(transform, false);
            _reins = go.AddComponent<LineRenderer>();
            _reins.positionCount = 3;
            _reins.widthMultiplier = 0.018f;
            _reins.numCapVertices = 2;
            _reins.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _reins.sharedMaterial = new Material(sh) { color = new Color(0.28f, 0.16f, 0.08f) };
            if (_reins.sharedMaterial.HasProperty("_BaseColor")) _reins.sharedMaterial.SetColor("_BaseColor", new Color(0.28f, 0.16f, 0.08f));
            _reins.enabled = false;
        }

        void LateUpdate()
        {
            if (!_reins.enabled || Grips is not { } g) return;
            var bit = _head ? _head.position + transform.forward * 0.25f - Vector3.up * 0.1f : _ride.Seat.position + transform.forward * 1f;
            _reins.SetPosition(0, g.left);
            _reins.SetPosition(1, bit);
            _reins.SetPosition(2, g.right);
        }

        public Vector3 MountPoint => transform.position;
        public float MountRadius => 2.6f;
        public string MountLabel => "СЕСТЬ";
        public string BoostLabel => "ПОДГОНЯТЬ";
        public bool Pedals => false;
        public string HornLabel => "ИА!";
        public Transform Seat => _ride.Seat;
        public Vector3 SeatOffset => new(0f, -0.92f, 0f); // таз персонажа ≈ 0.92 м над его корнем
        public bool SeatedPose => true;
        public bool CanDismount => _ride.Speed < 2.5f;
        public Vector3 ExitPoint => transform.position - transform.right * 1.1f;
        public IRideCameraTarget CameraTarget => _ride;

        public (Vector3 left, Vector3 right)? Grips
        {
            get
            {
                var s = _ride.Seat;
                var basePos = s.position + transform.forward * 0.38f + Vector3.up * 0.18f;
                return (basePos - transform.right * 0.16f, basePos + transform.right * 0.16f);
            }
        }

        public void SetRider(bool riding, Transform rider)
        {
            _ride.Controlled = riding;
            _reins.enabled = riding;
            Posht.Audio.Sound.Play("cloth", new Vector3(0f, 1.1f, 0f), 1f, 0.85f, transform); Posht.Audio.Sound.Play("wood_creak", new Vector3(0f, 1f, 0f), 0.6f, 0.9f, transform);   // седло
            _ride.HideInFirstPerson = riding ? rider.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>();
            if (!riding) _ride.OnFirstPerson(false);
        }
    }
}
