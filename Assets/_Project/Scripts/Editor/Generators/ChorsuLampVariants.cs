using System.Collections.Generic;
using Posht.Graphics;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Плафоны ламп разные (2026-12-22): вместо общих M_PAL_BulbGlow/BulbAmber каждому светильнику достаётся вариантный материал
    /// (5 оттенков × 4 яркости, детерминированно по позиции). Базу свечения варианта NightLights считает по имени (TryVariantBase),
    /// поэтому ночью/днём они гаснут и загораются вместе с остальными. Запускать ДО слияния прилавков в куски.
    /// </summary>
    public static class ChorsuLampVariants
    {
        const string Folder = Posht.EditorTools.Art.PaletteMaterials.Folder + "/Lamps";
        static readonly string[] Keys = { "BulbGlow", "BulbAmber" };

        public static string Apply()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(Posht.EditorTools.Art.PaletteMaterials.Folder, "Lamps");
            var src = new Dictionary<Material, string>();
            foreach (var k in Keys)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(Posht.EditorTools.Art.PaletteMaterials.PathFor(k));
                if (m) src[m] = k;
            }
            var made = new Dictionary<string, Material>();
            int rend = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))  // вся сцена: часть ламп лежит вне корня greybox
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i] || !src.TryGetValue(mats[i], out var key)) continue;
                    // позиция лампы: у LOD-пар общий родитель; у слитых мешей — сам объект
                    var t = r.transform.parent && r.name.Contains("_LOD") ? r.transform.parent : r.transform;
                    // слитые гирлянды лежат в нуле: по позиции все получили бы один тусклый вариант — им яркие, оттенок по подмешу
                    bool garland = r.name.StartsWith("Garlands_");
                    int h, l;
                    if (garland) { h = (i - 1) % 3; l = NightLights.VariantLevels - 1; }
                    else Pick(t.position, out h, out l);
                    string name = $"M_PAL_{key}{(garland ? "String" : "")}{NightLights.VariantSuffix(h, l)}";
                    if (!made.TryGetValue(name, out var vm)) made[name] = vm = Make(mats[i], name, h, l);
                    mats[i] = vm; changed = true;
                }
                if (changed) { r.sharedMaterials = mats; rend++; }
            }
            // NightLights гасит/зажигает и варианты
            var night = Object.FindAnyObjectByType<NightLights>();
            if (night)
            {
                var all = new List<Material>(night.glowMats ?? new Material[0]);
                foreach (var m in made.Values) all.Add(m);
                night.glowMats = all.ToArray();
                EditorUtility.SetDirty(night);
            }
            AssetDatabase.SaveAssets();
            return $"[LampVariants] материалов {made.Count}, рендереров {rend}";
        }

        static void Pick(Vector3 p, out int hue, out int level)
        {
            int h = unchecked((int)(Mathf.Round(p.x * 4f) * 73856093f + Mathf.Round(p.y * 4f) * 19349663f + Mathf.Round(p.z * 4f) * 83492791f));
            var r = new System.Random(h ^ 0x5bd1e995);
            double u = r.NextDouble();
            // оттенки: янтарь, мёд, мягкий белый, медь, редкий прохладный
            hue = u < 0.30 ? 0 : u < 0.55 ? 1 : u < 0.75 ? 2 : u < 0.93 ? 3 : 4;
            double v = r.NextDouble();   // яркость: тусклые, средние, яркие
            level = v < 0.2 ? 0 : v < 0.45 ? 1 : v < 0.75 ? 2 : 3;
        }

        static Material Make(Material baseMat, string name, int hue, int level)
        {
            string path = $"{Folder}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(baseMat) { name = name }; AssetDatabase.CreateAsset(m, path); }
            else EditorUtility.CopySerialized(baseMat, m);
            m.name = name;
            NightLights.TryVariantBase(name, out var e);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", e);
            // цвет самого стекла — тёмный оттенок: у фонарей внутри стоит точечная лампа (вплотную), и светлая база от неё
            // пересвечивается в одинаковый лимонный; цвет и яркость плафона задаёт эмиссия
            var tint = e / Mathf.Max(0.01f, e.maxColorComponent);
            bool garlandBulb = name.Contains("String");      // лампочки гирлянд днём — светлое матовое стекло
            m.SetColor("_BaseColor", garlandBulb ? Color.Lerp(tint, Color.white, 0.5f) * 0.75f : tint * 0.07f);
            m.SetFloat("_Smoothness", garlandBulb ? 0.8f : 0.2f);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
