using System.Collections.Generic;
using Posht.Graphics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Ночь (2026-12-14): источники света в фонарях базара (StreetLamp — тёплая точка под плафоном) и в уличных
    /// светильниках на бетонных опорах (UtilityPole — конус вниз на проезжую часть). Все выключены: включает
    /// <see cref="NightLights"/> ближайшие к камере по бюджету профиля. Окна домов (палитра WindowLit/WindowFar)
    /// получают эмиссию, которую NightLights гасит днём. Источники лежат в [Atmosphere]/NightLights — пересоздаются
    /// при каждой генерации, префабы фонарей не трогаем.
    /// </summary>
    public static partial class ChorsuAtmosphereDresser
    {
        static readonly Color LampWarm = new(1f, 0.74f, 0.45f);
        static readonly Color StreetSodium = new(1f, 0.66f, 0.36f);

        static int DressNight(Transform parent, Atmosphere atm)
        {
            var old = parent.Find("NightLights");
            if (old) Object.DestroyImmediate(old.gameObject);
            var holder = new GameObject("NightLights").transform;
            holder.SetParent(parent, false);

            var lights = new List<Light>();
            int lamps = 0, poles = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            {
                if (!PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) continue;
                string n = t.name;
                if (n.Contains("StreetLamp"))
                {
                    // плафон: локально (0.8, 3.18, 0) — см. b_lamp в generate_props.py
                    var l = MakeLight(holder, "Lamp_" + lamps, t.TransformPoint(new Vector3(0.8f, 3.05f, 0f)), LightType.Point, LampWarm, 14f, 13f);
                    lights.Add(l); lamps++;
                }
                else if (n.Contains("UtilityPole"))
                {
                    // рассеиватель «кобры»: локально (1.97, 7.29, 0), +X — к дороге
                    var pos = t.TransformPoint(new Vector3(1.97f, 7.2f, 0f));
                    var l = MakeLight(holder, "Street_" + poles, pos, LightType.Spot, StreetSodium, 60f, 22f);
                    // вниз и чуть к середине дороги
                    l.transform.rotation = Quaternion.LookRotation(Vector3.down * 3f + t.right, t.forward);
                    l.spotAngle = 128f;
                    l.innerSpotAngle = 70f;
                    lights.Add(l); poles++;
                }
            }

            var night = parent.GetComponent<NightLights>() ?? parent.gameObject.AddComponent<NightLights>();
            night.lights = lights.ToArray();
            night.glowMat = AssetDatabase.LoadAssetAtPath<Material>(Posht.EditorTools.Art.PaletteMaterials.PathFor("BulbGlow"));
            // окна: эмиссия включена в материале (иначе вариант шейдера вырежется из сборки), цвет — от NightLights
            var mats = new List<Material>();
            var cols = new List<Color>();
            void Window(string key, Color glow)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(Posht.EditorTools.Art.PaletteMaterials.PathFor(key));
                if (!m) { Debug.LogWarning($"[Night] нет материала палитры {key} — Build Palette Materials"); return; }
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                m.SetColor("_EmissionColor", Color.black);
                EditorUtility.SetDirty(m);
                mats.Add(m); cols.Add(glow);
            }
            Window("WindowLit", new Color(1f, 0.7f, 0.38f) * 1.7f);
            Window("WindowFar", new Color(1f, 0.74f, 0.44f) * 0.42f);
            night.nightMats = mats.ToArray();
            night.nightColors = cols.ToArray();
            atm.night = night;
            EditorUtility.SetDirty(night);
            Debug.Log($"[Night] фонарей {lamps}, уличных светильников {poles}, материалов окон {mats.Count}");
            return lights.Count;
        }

        static Light MakeLight(Transform holder, string name, Vector3 pos, LightType type, Color c, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(holder, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = c;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.Auto;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            l.enabled = false;
            return l;
        }
    }
}
