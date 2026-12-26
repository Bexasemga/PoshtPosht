using System;
using System.Collections.Generic;
using Posht.Gameplay.Player;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Посадка/высадка на транспорт — общая для полигона и базара: ближайший транспорт и кнопка «СЕСТЬ»,
    /// игрок садится в седло/за руль (мотор и физика тела выключены, поза «верхом», руки на поводьях/руле),
    /// камера езды берёт транспорт; при высадке — обратно у двери/бока.
    /// Что делать с камерой и вводом пешком — решает владелец через события (полигон: та же RideCamera;
    /// базар: Cinemachine и ввод базара, см. ChorsuRiding).
    /// </summary>
    public sealed class RideController : MonoBehaviour
    {
        RideCamera _cam;
        RideTouchControls _ui;
        PlayerMotor _motor;
        Rigidbody _playerRb;
        Collider _playerCol;
        CharacterAnimatorDriver _animDriver;
        RiderPose _riderPose;
        Transform _player;
        readonly List<IMountable> _vehicles = new();
        IMountable _riding;
        float _mountBlend;

        /// <summary>Пешком тоже на RideCamera (полигон): кнопка ВИД и строка «пешком N км/ч».</summary>
        public bool FootOnRideCamera = true;
        /// <summary>
        /// Садиться кнопкой «СЕСТЬ»/E самим контроллером (полигон). На базаре false — садятся контекстной ГЛАВНОЙ
        /// (App/FootContext через <see cref="TryMountNearest"/>), а E там — та же контекстная кнопка.
        /// </summary>
        public bool MountByButton = true;
        /// <summary>Можно ли садиться сейчас (например, не с товаром в руках).</summary>
        public Func<bool> CanMountNow;
        /// <summary>Почему нельзя сесть именно на этот транспорт (не куплен и т.п.): null — можно. Текст идёт на кнопку.</summary>
        public Func<IMountable, string> MountBlock;
        /// <summary>Сразу после посадки / высадки (игрок уже в седле / уже на земле).</summary>
        public event Action<IMountable> Mounted, Dismounted;

        public IMountable Riding => _riding;
        public RideCamera Cam => _cam;
        public RideTouchControls Ui => _ui;
        public Transform Player => _player;
        public PlayerMotor Motor => _motor;
        public IReadOnlyList<IMountable> Vehicles => _vehicles;

        public void Init(Transform player, RideCamera cam, RideTouchControls ui)
        {
            _player = player;
            _cam = cam;
            _ui = ui;
            _motor = player.GetComponent<PlayerMotor>();
            _playerRb = player.GetComponent<Rigidbody>();
            _playerCol = player.GetComponent<Collider>();
            _animDriver = player.GetComponentInChildren<CharacterAnimatorDriver>(true);
            if (_animDriver)
            {
                _riderPose = _animDriver.GetComponent<RiderPose>();
                if (!_riderPose) _riderPose = _animDriver.gameObject.AddComponent<RiderPose>();
                _animDriver.GripsOverride = null;
            }
        }

        public void AddVehicle(IMountable v) { if (v != null && !_vehicles.Contains(v)) _vehicles.Add(v); }

        /// <summary>Руки на поводьях/руле — для IK аниматора, пока сидим.</summary>
        public (Vector3 left, Vector3 right)? Grips()
        {
            if (_riding == null || _mountBlend < 0.5f) return null;
            return _riding.Grips;
        }

        public IMountable Nearest(out float dist)
        {
            IMountable best = null;
            dist = float.MaxValue;
            if (!_player) return null;
            foreach (var v in _vehicles)
            {
                if (v == null || (v is Component c && !c)) continue;
                float d = Vector3.Distance(v.MountPoint, _player.position);
                if (d < dist) { dist = d; best = v; }
            }
            return best;
        }

        /// <summary>
        /// Транспорт в радиусе посадки: можно ли сесть, подпись для кнопки и причина, если нельзя.
        /// </summary>
        public IMountable MountCandidate(out bool can, out string label)
        {
            can = false; label = null;
            if (_riding != null || !_player) return null;
            var near = Nearest(out float d);
            if (near == null || d >= near.MountRadius) return null;
            string block = MountBlock?.Invoke(near);
            if (block == null && CanMountNow != null && !CanMountNow()) block = "РУКИ ЗАНЯТЫ";
            can = block == null;
            label = can ? near.MountLabel : block;
            return near;
        }

        /// <summary>Сесть на ближайший транспорт, если можно (контекстная кнопка базара).</summary>
        public bool TryMountNearest()
        {
            var v = MountCandidate(out bool can, out _);
            if (v == null || !can) return false;
            Mount(v);
            return true;
        }

        void Update()
        {
            if (!_player || !_ui) return;
            var input = RideInput.Instance;
            if (input.CameraPressed && (_riding != null || FootOnRideCamera)) _cam.ToggleView();

            if (_riding == null)
            {
                var near = Nearest(out float d);
                string block = near != null && d < near.MountRadius ? MountBlock?.Invoke(near) : null;
                bool can = near != null && d < near.MountRadius && block == null && (CanMountNow == null || CanMountNow());
                _ui.SetButton(RideTouchControls.Btn.Mount, can ? near.MountLabel : block ?? "СЕСТЬ", MountByButton && (can || block != null));
                _ui.SetButton(RideTouchControls.Btn.Gas, null, false);
                _ui.SetButton(RideTouchControls.Btn.Brake, null, false);
                _ui.SetButton(RideTouchControls.Btn.Drift, null, false);
                _ui.SetPedals(false);
                if (FootOnRideCamera)
                {
                    _ui.SetButton(RideTouchControls.Btn.Grab, "ВЗЯТЬ", false); // руки — FootGrab (Фаза 6)
                    _ui.SetButton(RideTouchControls.Btn.Boost, "РЫВОК", false);
                    _ui.SetButton(RideTouchControls.Btn.Horn, "ИА!", false);
                    _ui.SetStatus(can ? "" : $"пешком  {(_motor ? _motor.HorizontalSpeed * 3.6f : 0f):0} км/ч");
                }
                if (MountByButton && can && input.MountPressed) Mount(near);
            }
            else
            {
                bool pedals = _riding.Pedals;
                _ui.SetPedals(pedals);
                _ui.SetButton(RideTouchControls.Btn.Mount, pedals ? "ВЫЙТИ" : "СЛЕЗТЬ", true);
                _ui.SetButton(RideTouchControls.Btn.Boost, _riding.BoostLabel, !pedals);
                _ui.SetButton(RideTouchControls.Btn.Gas, Feel.Controls.autoGas ? "ГАЗ (сам)" : "ГАЗ", pedals && !Feel.Controls.autoGas);
                _ui.SetButton(RideTouchControls.Btn.Brake, Feel.Controls.autoGas ? "НАЗАД" : "ТОРМОЗ", pedals);
                _ui.SetButton(RideTouchControls.Btn.Drift, _riding.BoostLabel, pedals && Feel.Controls.driftButton);
                _ui.SetButton(RideTouchControls.Btn.Horn, _riding.HornLabel, true);
                _ui.SetButton(RideTouchControls.Btn.Grab, "ВЗЯТЬ", false);
                if (input.MountPressed && _riding.CanDismount) Dismount();
            }
            _mountBlend = Mathf.MoveTowards(_mountBlend, _riding != null ? 1f : 0f, Time.deltaTime * 4f);
            if (_riderPose) _riderPose.Weight = _riding is { SeatedPose: true } ? _mountBlend : 0f;
        }

        public void Mount(IMountable v)
        {
            if (v == null || _riding != null) return;
            _riding = v;
            _motor.enabled = false;
            _playerRb.isKinematic = true;
            _playerRb.interpolation = RigidbodyInterpolation.None;
            _playerCol.enabled = false;
            _player.SetParent(v.Seat, false);
            _player.localPosition = v.SeatOffset;
            _player.localRotation = Quaternion.identity;
            if (_animDriver) { _animDriver.Seated = true; _animDriver.GripsOverride = Grips; }
            v.SetRider(true, _player);
            _cam.enabled = true;
            _cam.SetTarget(v.CameraTarget, false);
            RideInput.Instance.Suppress(); // нажатие, которым сели, не должно тут же дать рывок/гудок/выход
            Haptics.Pulse(20, 0.5f);
            Mounted?.Invoke(v);
        }

        public void Dismount()
        {
            var v = _riding;
            if (v == null) return;
            _riding = null;
            v.SetRider(false, _player);
            _player.SetParent(null, true);
            var exit = v.ExitPoint;
            if (Physics.Raycast(exit + Vector3.up * 2f, Vector3.down, out var hit, 5f, ~0, QueryTriggerInteraction.Ignore)) exit.y = hit.point.y;
            var facing = Quaternion.Euler(0f, v.CameraTarget.Body.eulerAngles.y, 0f);
            _player.SetPositionAndRotation(exit, facing);
            // тело физики — туда же и сразу: иначе коллайдер включается ещё внутри кузова, и машину подбрасывает
            _playerRb.position = exit; _playerRb.rotation = facing;
            Physics.SyncTransforms();
            _playerCol.enabled = true;
            _playerRb.isKinematic = false;
            _playerRb.interpolation = RigidbodyInterpolation.Interpolate;
            _playerRb.linearVelocity = Vector3.zero;
            _motor.enabled = true;
            if (_animDriver) { _animDriver.Seated = false; _animDriver.GripsOverride = null; }
            RideInput.Instance.Suppress();
            Dismounted?.Invoke(v);
        }
    }
}
