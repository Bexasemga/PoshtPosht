using System.Collections;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Шаги автопрогона «Детальные машины и салон»: в каждой машине полигона — фары, поворотник, радио,
    /// одометр (±5% от пройденного), спидометр (±3 км/ч), брелок качается; снимки салона днём и с фарами в сумерках.
    /// </summary>
    static class CarCabinSmoke
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() => RideSmoke.ExtraSteps += Run;

        static IEnumerator Run(RideSmoke s)
        {
            var lab = RidingLab.Current;
            var spawner = lab ? lab.GetComponent<CarLabSpawner>() : null;
            s.Check(spawner && spawner.All.Count >= 3, $"на полигоне машин: {(spawner ? spawner.All.Count : 0)} (микровэн, хэтч, седан)");
            if (!spawner) yield break;
            var input = RideInput.Instance;
            foreach (var mount in spawner.All.ToArray())
                yield return OneCar(s, lab, mount, input);
            input.ScriptMove = Vector2.zero;
        }

        static IEnumerator OneCar(RideSmoke s, RidingLab lab, CarMount mount, RideInput input)
        {
            var car = mount.GetComponent<ArcadeCar>();
            var cab = mount.GetComponent<CarCabin>();
            string id = car.Rig?.name ?? "?";
            s.Check(cab, $"{id}: салон и приборы есть");
            if (!cab) yield break;
            if (lab.Riding != null) { input.ScriptMove = Vector2.zero; yield return new WaitForSeconds(0.5f); lab.Dismount(); yield return new WaitForSeconds(0.4f); }

            // ---- сесть, вид из салона
            var rb = car.GetComponent<Rigidbody>();
            car.ResetTo(new Vector3(0f, 0.1f, -12f), Quaternion.identity);
            yield return new WaitForSeconds(0.3f);
            lab.Player.GetComponent<Rigidbody>().position = mount.MountPoint;
            yield return new WaitForSeconds(0.3f);
            lab.Mount(mount);
            yield return new WaitForSeconds(0.4f);
            if (!lab.Cam.FirstPerson) lab.Cam.ToggleView();
            yield return new WaitForSeconds(0.8f);
            s.Check(car.Controlled && cab.InteriorVisible, $"{id}: сел, салон виден от 1-го лица");

            // ---- фары, поворотник, радио
            cab.SetHead(1);
            if (cab.Blinker != CarCabin.Blink.Left) cab.SetBlinker(CarCabin.Blink.Left);
            if (!cab.RadioOn) cab.ToggleRadio();
            int t0 = cab.BlinkToggles;
            yield return new WaitForSeconds(1.5f);
            var headR = FindRenderer(car, "lamp_head_LOD0");
            bool glowing = headR && headR.sharedMaterial && headR.sharedMaterial.name.StartsWith("CarGlow");
            s.Check(cab.HeadMode == 1 && glowing, $"{id}: фары включены (стёкла светятся)");
            s.Check(cab.BlinkToggles - t0 >= 3, $"{id}: левый поворотник мигает ({cab.BlinkToggles - t0} переключений за 1.5 с)");
            s.Check(cab.RadioOn && cab.RadioSource.isPlaying, $"{id}: радио играет — {CarSounds.Stations[cab.Station].Freq} {CarSounds.Stations[cab.Station].Name}");
            s.Shot($"i_{id}_day");

            // ---- разгон по прямой: одометр против пути, спидометр против скорости, брелок
            double odo0 = cab.Odo.TotalKm;
            float path = 0f, worstSpeedo = 0f, plushMax = 0f, prevV = 0f;
            int samples = 0;
            var prev = car.transform.position;
            input.ScriptMove = new Vector2(0f, 1f);
            s.StartCoroutine(s.Measure($"{id}: салон 1-е лицо, разгон", 3f));
            for (float t = 0; t < 7f && car.transform.position.z < 105f; t += Time.deltaTime)
            {
                yield return null;
                var p = car.transform.position;
                path += Vector3.Distance(new Vector3(p.x, 0, p.z), new Vector3(prev.x, 0, prev.z));
                prev = p;
                float kmh = Mathf.Abs(car.Speed) * 3.6f;
                float acc = Mathf.Abs(car.Speed - prevV) / Mathf.Max(1e-3f, Time.deltaTime);
                prevV = car.Speed;
                if (t > 1.5f && acc < 3f) { worstSpeedo = Mathf.Max(worstSpeedo, Mathf.Abs(cab.SpeedoKmh - kmh)); samples++; }
                plushMax = Mathf.Max(plushMax, cab.PlushAngleDeg);
            }
            // торможение — брелок вперёд
            input.ScriptMove = new Vector2(0f, -1f);
            for (float t = 0; t < 1.2f && car.Speed > 1f; t += Time.deltaTime)
            {
                yield return null;
                var p = car.transform.position;
                path += Vector3.Distance(new Vector3(p.x, 0, p.z), new Vector3(prev.x, 0, prev.z));
                prev = p;
                plushMax = Mathf.Max(plushMax, cab.PlushAngleDeg);
            }
            input.ScriptMove = Vector2.zero;
            float odoM = (float)((cab.Odo.TotalKm - odo0) * 1000.0);
            float err = path > 1f ? Mathf.Abs(odoM - path) / path : 1f;
            s.Check(path > 40f && err < 0.05f, $"{id}: одометр {odoM:0} м при пути {path:0} м (ошибка {err * 100f:0.0}%)");
            s.Check(samples > 10 && worstSpeedo <= 3f, $"{id}: спидометр расходится со скоростью не больше {worstSpeedo:0.0} км/ч ({samples} замеров)");
            s.Check(plushMax > 4f, $"{id}: ишак-брелок качается (до {plushMax:0}°)");
            s.Check(cab.TachoK > 0.5f, $"{id}: тахометр {cab.TachoK:0.0} тыс. об/мин");

            // ---- сумерки: дальний свет, подсветка щитка, плафон
            for (float t = 0; t < 2f && Mathf.Abs(car.Speed) > 0.3f; t += Time.deltaTime) yield return null;
            var sun = RenderSettings.sun;
            Light dir = sun;
            if (!dir) foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { dir = l; break; }
            float sunI = dir ? dir.intensity : 1f, amb = RenderSettings.ambientIntensity;
            var sky = RenderSettings.ambientSkyColor; var eq = RenderSettings.ambientEquatorColor; var gr = RenderSettings.ambientGroundColor;
            if (dir) dir.intensity = 0.04f;
            RenderSettings.ambientSkyColor = sky * 0.12f; RenderSettings.ambientEquatorColor = eq * 0.12f; RenderSettings.ambientGroundColor = gr * 0.12f;
            cab.SetHead(2);
            cab.SetBlinker(CarCabin.Blink.Hazard);
            if (!cab.Dome) cab.ToggleDome();
            yield return new WaitForSeconds(0.7f);
            var dial = FindRenderer(car, "dials_LOD0");
            s.Check(dial && dial.sharedMaterial.name.StartsWith("CarGlow"), $"{id}: подсветка приборов с фарами");
            s.Shot($"i_{id}_night");
            yield return new WaitForSeconds(0.3f);
            lab.Cam.ToggleView();
            yield return new WaitForSeconds(0.9f);
            s.Shot($"e_{id}_night");
            yield return new WaitForSeconds(0.3f);
            if (dir) dir.intensity = sunI;
            RenderSettings.ambientSkyColor = sky; RenderSettings.ambientEquatorColor = eq; RenderSettings.ambientGroundColor = gr;
            RenderSettings.ambientIntensity = amb;

            // ---- всё выключить, выйти
            cab.SetHead(0);
            cab.SetBlinker(CarCabin.Blink.Off);
            if (cab.Dome) cab.ToggleDome();
            if (cab.RadioOn) cab.ToggleRadio();
            s.Check(!cab.RadioSource.isPlaying && cab.HeadMode == 0, $"{id}: радио и фары выключаются");
            lab.Dismount();
            yield return new WaitForSeconds(0.5f);
            if (lab.Cam.FirstPerson) lab.Cam.ToggleView();
            s.Check(lab.Riding == null && !cab.InteriorVisible, $"{id}: вышел, салон снова скрыт");
            car.ResetTo(new Vector3(-2.4f - 0f, 0.1f, car.Rig?.name == "Hatch" ? -2f : car.Rig?.name == "Sedan" ? 10.5f : 4f), Quaternion.identity);
            rb.linearVelocity = Vector3.zero;
            yield return new WaitForSeconds(0.3f);
        }

        static Renderer FindRenderer(ArcadeCar car, string name)
        {
            foreach (var r in car.Visual.GetComponentsInChildren<Renderer>(true)) if (r.name == name) return r;
            return null;
        }
    }
}
