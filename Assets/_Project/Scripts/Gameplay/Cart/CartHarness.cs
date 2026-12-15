using System;
using UnityEngine;

namespace Posht.Gameplay.Cart
{
    /// <summary>
    /// Связь «руки игрока ↔ ручки тачки»: ConfigurableJoint с пружинными приводами и ограничением силы.
    /// Линейно — пружина к точке рук; рыскание тачки тянется за игроком мягким приводом; тангаж и крен свободны
    /// (их решают колёса и подвеска). При сильном рывке/растяжении тачка «вырывается», а не телепортируется.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class CartHarness : MonoBehaviour
    {
        [Tooltip("Точка хвата на ручках, локально")]
        public Vector3 gripLocal = new(0f, 0.85f, -1.2f);
        [Header("Пружина рук")]
        public float linearSpring = 9000f;
        public float linearDamper = 450f;
        public float linearMaxForce = 2200f;
        [Header("Поворот за игроком")]
        public float yawSpring = 1500f;
        public float yawDamper = 120f;
        public float yawMaxForce = 900f;
        [Tooltip("«Руки» держат курс тачки по взгляду игрока, Н·м/рад. Тачка перед толкающим неустойчива по курсу, как прицеп " +
                 "задним ходом: без этого её уводило вбок на ~0.3 рад/с, боковое трение колёс клало её набок (плейтест 15.12).")]
        public float armsYawSpring = 4000f;
        public float armsYawDamper = 600f;
        public float armsYawMaxTorque = 2500f;
        [Header("Отрыв")]
        public float breakDistance = 0.7f;
        public float breakTime = 0.25f;
        [Tooltip("Мгновенный отрыв при резком рывке, м")]
        public float snapDistance = 1.2f;
        [Tooltip("Насколько близко к ручкам надо стоять, чтобы впрячься, м")]
        public float grabRange = 1.4f;

        ConfigurableJoint _joint;
        Rigidbody _player;
        Vector3 _handsLocal;
        float _stretchTime;
        float _engage = 1f;
        [Tooltip("За сколько секунд пружина рук набирает полную силу после «впрячься»")]
        public float engageTime = 0.5f;

        public bool IsHarnessed => _joint != null;
        public Rigidbody Player => _player;
        public Vector3 GripWorld => transform.TransformPoint(gripLocal);

        /// <summary>Вызывается при отцеплении: true — вырвалась.</summary>
        public event Action<bool> Released;

        /// <summary>Где должен стоять игрок (центр капсулы на земле), чтобы руки оказались на ручках.</summary>
        public Vector3 PlayerStandPoint(Vector3 handsLocal)
        {
            var fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            var grip = GripWorld;
            var p = grip - fwd * handsLocal.z;
            p.y = grip.y - handsLocal.y;
            return p;
        }

        public bool CanGrab(Vector3 playerPos) =>
            !IsHarnessed && Vector3.Distance(Flat(playerPos), Flat(GripWorld)) <= grabRange;

        /// <summary>Впрячься: игрока разворачиваем по курсу тачки, создаём джойнт.</summary>
        public void Attach(Rigidbody player, Vector3 handsLocal)
        {
            if (IsHarnessed) Detach(false);
            _player = player;
            _handsLocal = handsLocal;

            var fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            var rot = Quaternion.LookRotation(fwd, Vector3.up);
            player.rotation = rot;
            player.transform.rotation = rot;

            _joint = gameObject.AddComponent<ConfigurableJoint>();
            _joint.connectedBody = player;
            _joint.autoConfigureConnectedAnchor = false;
            _joint.anchor = gripLocal;
            _joint.connectedAnchor = handsLocal;
            _joint.axis = Vector3.up;            // первичная ось = рыскание
            _joint.secondaryAxis = Vector3.forward;
            _joint.enableCollision = false;
            _joint.xMotion = _joint.yMotion = _joint.zMotion = ConfigurableJointMotion.Free;
            _joint.angularXMotion = _joint.angularYMotion = _joint.angularZMotion = ConfigurableJointMotion.Free;

            _joint.rotationDriveMode = RotationDriveMode.XYAndZ;
            _joint.angularYZDrive = new JointDrive { positionSpring = 0f, positionDamper = 0f, maximumForce = 0f };
            _joint.targetRotation = Quaternion.identity;
            _engage = 0f;
            ApplyDrives(0.1f);
            if (TryGetComponent<CartPhysics>(out var phys)) phys.Harnessed = true;
            _stretchTime = 0f;
        }

        void ApplyDrives(float k)
        {
            // Демпфер не масштабируем: он гасит рывок и в начале подхвата
            var lin = new JointDrive { positionSpring = linearSpring * k, positionDamper = linearDamper, maximumForce = linearMaxForce * k };
            _joint.xDrive = lin; _joint.yDrive = lin; _joint.zDrive = lin;
            _joint.angularXDrive = new JointDrive { positionSpring = yawSpring * k, positionDamper = yawDamper, maximumForce = yawMaxForce * k };
        }

        public void Detach(bool brokeAway)
        {
            if (_joint == null) return;
            Destroy(_joint);
            _joint = null;
            if (TryGetComponent<CartPhysics>(out var phys)) phys.Harnessed = false;
            _player = null;
            Released?.Invoke(brokeAway);
        }

        /// <summary>Растяжение пружины рук, м.</summary>
        public float Stretch => IsHarnessed && _player ? Vector3.Distance(GripWorld, _player.transform.TransformPoint(_handsLocal)) : 0f;

        void FixedUpdate()
        {
            if (!IsHarnessed) return;
            if (_player == null) { Detach(true); return; }

            // Мягкий подхват: пружина рук набирает силу за engageTime, иначе тачку с ножек дёргает и груз слетает
            if (_engage < 1f)
            {
                _engage = Mathf.Min(1f, _engage + Time.fixedDeltaTime / Mathf.Max(0.01f, engageTime));
                ApplyDrives(Mathf.Lerp(0.1f, 1f, Mathf.SmoothStep(0f, 1f, _engage)));
            }

            HoldHeading(Mathf.SmoothStep(0f, 1f, _engage));

            float s = Stretch;
            _stretchTime = s > breakDistance ? _stretchTime + Time.fixedDeltaTime : 0f;
            if (_stretchTime >= breakTime || s > snapDistance) Detach(true);
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        Rigidbody _body;

        /// <summary>Момент только на тачку: курс к взгляду игрока (игрок поворачивается мотором, реакция ему не нужна).</summary>
        void HoldHeading(float k)
        {
            if (!_body) _body = GetComponent<Rigidbody>();
            var cf = Flat(transform.forward); var pf = Flat(_player.transform.forward);
            if (cf.sqrMagnitude < 1e-4f || pf.sqrMagnitude < 1e-4f) return;
            float err = Vector3.SignedAngle(cf, pf, Vector3.up) * Mathf.Deg2Rad;
            float rate = _body.angularVelocity.y - _player.angularVelocity.y;
            float torque = Mathf.Clamp(armsYawSpring * err - armsYawDamper * rate, -armsYawMaxTorque, armsYawMaxTorque) * k;
            _body.AddTorque(Vector3.up * torque);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(GripWorld, 0.06f);
        }
    }
}
