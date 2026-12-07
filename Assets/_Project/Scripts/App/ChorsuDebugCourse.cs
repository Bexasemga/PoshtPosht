using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Posht.App
{
    /// <summary>
    /// F5 — вернуть игрока, тачку и дыни на старт (для многократных заездов при тюнинге физики). Только для разработки.
    /// </summary>
    [RequireComponent(typeof(ChorsuSceneInstaller))]
    public sealed class ChorsuDebugCourse : MonoBehaviour
    {
        readonly List<(Rigidbody body, Vector3 pos, Quaternion rot)> _poses = new();
        ChorsuSceneInstaller _installer;
        Rigidbody _player;

        void Start()
        {
            _installer = GetComponent<ChorsuSceneInstaller>();
            _player = _installer.CartController.GetComponent<Rigidbody>();
            Record(_player);
            Record(_installer.Cart.Body);
            foreach (var c in _installer.InitialCargo) Record(c.Body);
        }

        void Record(Rigidbody rb) => _poses.Add((rb, rb.position, rb.rotation));

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || !kb.f5Key.wasPressedThisFrame) return;
            _installer.CartController.ForceReset();
            foreach (var (body, pos, rot) in _poses)
            {
                body.transform.SetParent(null, true);
                body.position = pos;
                body.rotation = rot;
                body.transform.SetPositionAndRotation(pos, rot);
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            }
            foreach (var c in _installer.InitialCargo) c.ResetState();
        }
    }
}
