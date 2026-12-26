using System.Linq;
using System.Collections;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Шаги автопрогона для машины (Фаза 5): сесть, разгон, дрифт с турбо, салон, бордюры и стена, выйти.</summary>
    static class CarSmoke
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() => RideSmoke.ExtraSteps += Run;

        static void Place(ArcadeCar car, Vector3 pos, float yaw, float speed)
        {
            var rot = Quaternion.Euler(0f, yaw, 0f);
            car.ResetTo(pos, rot);
            car.GetComponent<Rigidbody>().linearVelocity = rot * Vector3.forward * speed;
        }

        static IEnumerator Run(RideSmoke s)
        {
            var lab = RidingLab.Current;
            var spawner = lab ? lab.GetComponent<CarLabSpawner>() : null;
            var car = spawner ? spawner.Car : null;
            s.Check(car, "машина на полигоне");
            if (!car) yield break;
            var input = RideInput.Instance;

            // ---- посадка (меньше секунды)
            input.ScriptMove = Vector2.zero;
            var prb = lab.Player.GetComponent<Rigidbody>();
            prb.position = spawner.Mount.MountPoint;
            yield return new WaitForSeconds(0.4f);
            float t0 = Time.time;
            lab.Mount(spawner.Mount);
            yield return new WaitForSeconds(0.3f);
            s.Check(lab.Riding == (IMountable)spawner.Mount && car.Controlled, $"сел в машину за {Time.time - t0:0.0} с");
            if (lab.Cam.FirstPerson) lab.Cam.ToggleView();
            int honks = 0;
            System.Action<Vector3, float, Transform> h = (_, _, src) => { if (src == car.transform) honks++; };
            RideEvents.Honk += h;
            car.Honk();
            RideEvents.Honk -= h;
            s.Check(honks == 1, "бибиканье разгоняет людей (событие Honk)");

            // ---- разгон по прямой
            Place(car, new Vector3(0f, 0.1f, -12f), 0f, 0f);
            yield return new WaitForSeconds(0.5f);
            float vmax = 0f; int gearMax = 1; bool shot = false;
            input.ScriptMove = new Vector2(0f, 1f);
            s.StartCoroutine(s.Measure("машина: разгон 3-е лицо", 4f));
            for (float t = 0; t < 12f && car.transform.position.z < 118f; t += Time.deltaTime)
            {
                vmax = Mathf.Max(vmax, car.Speed); gearMax = Mathf.Max(gearMax, car.Gear);
                if (t > 4.5f && !shot) { shot = true; s.Shot("c1_speed"); }
                yield return null;
            }
            s.Check(vmax * 3.6f > 60f, $"разгон по прямой: {vmax * 3.6f:0} км/ч, передача {gearMax}");
            s.Check(car.transform.up.y > 0.9f, "на прямой не кренится");

            // ---- дрифт с турбо в повороте направо
            Place(car, new Vector3(0f, 0.1f, 112f), 0f, 16f);
            yield return new WaitForSeconds(0.4f);
            input.ScriptMove = new Vector2(1f, 1f);
            car.DriftOverride = true;
            float maxSlip = 0f; shot = false;
            for (float t = 0; t < 2.6f; t += Time.deltaTime)
            {
                var v = car.Velocity;
                if (v.magnitude > 3f) maxSlip = Mathf.Max(maxSlip, Vector3.Angle(Vector3.ProjectOnPlane(v, Vector3.up), car.transform.forward));
                if (t > 1.6f && !shot) { shot = true; s.Shot("c2_drift"); }
                yield return null;
            }
            int level = car.Drift.Level;
            car.DriftOverride = false;
            input.ScriptMove = new Vector2(0f, 1f);
            yield return new WaitForSeconds(0.15f);
            s.Check(car.Drift.LastFired >= 2 && car.Drift.Boosting, $"дрифт: занос до {maxSlip:0}°, заряд {level} → турбо {car.Drift.LastFired}");
            yield return new WaitForSeconds(0.25f);
            s.Shot("c3_turbo");
            yield return new WaitForSeconds(0.8f);
            s.Check(car.transform.up.y > 0.8f, "после дрифта на колёсах");
            car.DriftOverride = null;

            // ---- салон, вид от первого лица
            Place(car, new Vector3(0f, 0.1f, 30f), 0f, 8f);
            input.ScriptMove = new Vector2(0f, 0.4f);
            lab.Cam.ToggleView();
            yield return new WaitForSeconds(1.2f);
            s.Check(lab.Cam.FirstPerson, "вид из салона");
            yield return s.Measure("машина: салон 1-е лицо", 2f);
            s.Check(car.Speed > 3f, $"в салоне едет ({car.Speed * 3.6f:0} км/ч)");
            s.Shot("c4_interior");
            lab.Cam.ToggleView();
            yield return new WaitForSeconds(0.6f);

            // ---- бордюры на скорости
            Place(car, new Vector3(0f, 0.1f, 6f), 0f, 15f);
            input.ScriptMove = new Vector2(0f, 1f);
            float minUp = 1f;
            for (float t = 0; t < 3f && car.transform.position.z < 36f; t += Time.deltaTime) { minUp = Mathf.Min(minUp, car.transform.up.y); yield return null; }
            s.Check(car.transform.position.z > 30f && minUp > 0.85f, $"бордюры на 54 км/ч: проехал, наклон не больше {Mathf.Acos(Mathf.Clamp01(minUp)) * Mathf.Rad2Deg:0}°");

            // ---- удар в стену и газ в стену: не переворачивается, не застревает
            int resets = car.Resets;
            Place(car, new Vector3(28f, 0.1f, 30f), 90f, 14f);
            input.ScriptMove = new Vector2(0f, 1f);
            minUp = 1f;
            for (float t = 0; t < 1.6f; t += Time.deltaTime) { minUp = Mathf.Min(minUp, car.transform.up.y); yield return null; }
            s.Shot("c5_wall");
            for (float t = 0; t < 4f && car.Resets == resets; t += Time.deltaTime) { minUp = Mathf.Min(minUp, car.transform.up.y); yield return null; }
            var before = car.transform.position;
            input.ScriptMove = new Vector2(0f, -1f);
            yield return new WaitForSeconds(1.5f);
            float moved = Vector3.Distance(before, car.transform.position);
            s.Check(car.transform.up.y > 0.8f, $"стена: не перевернулась (худший наклон {Mathf.Acos(Mathf.Clamp(minUp, -1f, 1f)) * Mathf.Rad2Deg:0}°)");
            s.Check(car.Resets > resets || moved > 1f, $"стена: не застряла (сдал назад {moved:0.0} м, сбросов {car.Resets - resets})");

            // ---- выйти налево
            input.ScriptMove = Vector2.zero;
            for (float t = 0; t < 4f && Mathf.Abs(car.Speed) > 0.5f; t += Time.deltaTime) yield return null;
            t0 = Time.time;
            var door = spawner.Mount.ExitPoint; var parked = car.transform.position;
            var around = string.Join(", ", Physics.OverlapSphere(door + Vector3.up, 0.6f, ~0, QueryTriggerInteraction.Ignore).Select(h => h.name).Distinct());
            lab.Dismount();
            yield return new WaitForSeconds(0.4f);
            float side = Vector3.Dot(lab.Player.position - car.transform.position, car.transform.right);
            s.Check(Vector3.Distance(parked, car.transform.position) < 0.3f, $"при высадке машину не подбросило (сдвиг {Vector3.Distance(parked, car.transform.position):0.00} м)");
            s.Check(lab.Riding == null && side < -0.8f && lab.Player.position.y > -0.5f, $"вышел налево (сбоку {side:0.0} м; дверь {door:F1}, у двери [{around}], герой {lab.Player.position:F1}, машина {parked:F1} → {car.transform.position:F1})");
            if (lab.Cam.FirstPerson) lab.Cam.ToggleView();
            yield return new WaitForSeconds(0.8f);
            s.Shot("c6_exit");
            yield return new WaitForSeconds(0.3f); // снимок пишется в конце кадра — не уходим раньше
        }
    }
}
