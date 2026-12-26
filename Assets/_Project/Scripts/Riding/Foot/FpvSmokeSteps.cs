using System.Collections;
using System.Linq;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Шаги автопрогона Фазы 6: пешком от первого лица — руки, взять, рассмотреть, положить.</summary>
    static class FpvSmokeSteps
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            if (!System.Environment.GetCommandLineArgs().Any(a => a.Trim().ToLowerInvariant() == "-ridesmoke")) return;
            RideSmoke.ExtraSteps += Steps;
        }

        static IEnumerator Steps(RideSmoke s)
        {
            var lab = RidingLab.Current;
            if (lab.Riding != null) { lab.Dismount(); yield return new WaitForSeconds(0.5f); }
            var foot = lab.Player.GetComponent<FootRideTarget>();
            var rb = lab.Player.GetComponent<Rigidbody>();
            RideInput.Instance.ScriptMove = Vector2.zero;
            var spot = LabItems.TablePos + new Vector3(0f, 0.05f, -1.25f);
            for (int i = 0; i < 3; i++) // мотор может довернуть тело — ставим несколько физ. кадров подряд
            {
                lab.Player.SetPositionAndRotation(spot, Quaternion.identity);
                rb.position = spot; rb.rotation = Quaternion.identity; rb.linearVelocity = Vector3.zero;
                Physics.SyncTransforms();
                yield return new WaitForFixedUpdate();
            }
            lab.Cam.SetTarget(foot, true);
            if (!lab.Cam.FirstPerson) lab.Cam.ToggleView();  // запоминается для «пешком»…
            lab.Cam.SetTarget(foot, true);                   // …и повторная привязка ставит взгляд по телу (на север, к столику)
            yield return new WaitForSeconds(0.7f);
            var g = FootGrab.Instance;
            s.Check(g && foot.IsFirstPerson && g.Hands && g.Hands.gameObject.activeInHierarchy, "руки видны от первого лица");
            if (!g) yield break;

            RideInput.Instance.AddTouchLook(new Vector2(0f, -150f)); // взгляд вниз, на столик
            yield return new WaitForSeconds(0.5f);
            s.Check(g.Target, $"цель под взглядом подсвечена ({(g.Target ? g.Target.Title : "нет")}; игрок {lab.Player.position:F1}, взгляд {lab.Cam.transform.forward:F2}, предметов {Grabbable.All.Count})");
            yield return s.Measure("пешком, 1-е лицо, руки", 1.5f);
            s.Shot("10_fpv_target");

            var item = g.Target;
            g.PressGrab();
            yield return new WaitForSeconds(0.6f);
            s.Check(g.State == HandsState.Holding && g.Held == item, $"взял: {(item ? item.Title : "?")}");
            s.Shot("11_fpv_holding");

            g.PressInspect();
            yield return null;
            var before = item ? item.transform.rotation : Quaternion.identity;
            var camFwd = lab.Cam.transform.forward;
            // ввод кладём в конце кадра — как настоящий свайп, он приходит до Update следующего кадра
            for (float t = 0; t < 1.2f; t += Time.deltaTime) { yield return new WaitForEndOfFrame(); RideInput.Instance.AddTouchLook(new Vector2(260f * Time.deltaTime * 4f, 60f * Time.deltaTime)); }
            yield return null;
            float camTurn = Vector3.Angle(camFwd, lab.Cam.transform.forward);
            s.Check(g.State == HandsState.Inspecting && item && Quaternion.Angle(before, item.transform.rotation) > 20f && camTurn < 3f,
                $"рассматривает, повернул на {(item ? Quaternion.Angle(before, item.transform.rotation) : 0f):0}°, взгляд сдвинулся на {camTurn:0.0}°");
            s.Shot("12_fpv_inspect");
            g.PressInspect();
            yield return new WaitForSeconds(0.3f);

            g.PressGrab();
            yield return new WaitForSeconds(1.2f);
            s.Check(g.State == HandsState.Empty && item && !item.Held && item.transform.position.y > 0.85f,
                $"положил на столик (y={(item ? item.transform.position.y : 0f):0.00}, лежит {(item ? item.transform.position : default):F2}, стол {LabItems.TablePos:F1}; {g.LastPlace}; взгляд {lab.Cam.transform.forward:F2}, глаз y {lab.Cam.transform.position.y:0.00})");
            s.Shot("13_fpv_placed");

            // идём с пустыми руками — руки качаются, не пропадают
            yield return RideSmoke.Hold(new Vector2(0f, -1f), 1f);
            RideInput.Instance.ScriptMove = Vector2.zero;
            s.Check(g.Hands.gameObject.activeInHierarchy, "руки на месте после ходьбы");
            lab.Cam.ToggleView();
            yield return new WaitForSeconds(0.6f);
            s.Check(!g.Hands.gameObject.activeInHierarchy, "в 3-м лице руки скрыты");
        }
    }
}
