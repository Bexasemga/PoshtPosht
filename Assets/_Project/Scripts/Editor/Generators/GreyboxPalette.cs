using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Материалы greybox: спокойная серая архитектура + цветовые акценты (бирюзовый купол, навесы зон).
    /// На этапе арта заменятся общим атласом-палитрой (раздел 9.2).
    /// </summary>
    public sealed class GreyboxPalette
    {
        public const string Folder = "Assets/_Project/Art/Materials/Greybox";

        public Material Ground, Paving, Wall, WallAccent, Dome, Stall, Crate, Truck, Water, Landmark, LandmarkDome, Ruler;
        public Material AwningFruits, AwningBread, AwningDishes, AwningTextiles;
        public Material Player, PlayerCap, Melon, CartBody, CartWheel, Npc;

        static readonly (string name, Color color, float smooth)[] Specs =
        {
            ("Ground",         new Color(0.42f, 0.42f, 0.44f), 0.15f),
            ("Paving",         new Color(0.66f, 0.64f, 0.60f), 0.10f),
            ("Wall",           new Color(0.78f, 0.75f, 0.70f), 0.05f),
            ("WallAccent",     new Color(0.86f, 0.80f, 0.68f), 0.05f),
            ("Dome",           new Color(0.18f, 0.66f, 0.70f), 0.45f), // бирюзово-синий купол Чорсу
            ("Stall",          new Color(0.58f, 0.52f, 0.45f), 0.10f),
            ("Crate",          new Color(0.62f, 0.50f, 0.34f), 0.05f),
            ("Truck",          new Color(0.85f, 0.86f, 0.88f), 0.40f),
            ("Water",          new Color(0.20f, 0.24f, 0.28f), 0.95f),
            ("Landmark",       new Color(0.80f, 0.68f, 0.52f), 0.05f), // жжёный кирпич медресе
            ("LandmarkDome",   new Color(0.15f, 0.42f, 0.70f), 0.40f),
            ("Ruler",          new Color(1.00f, 0.35f, 0.55f), 0.20f),
            ("AwningFruits",   new Color(0.95f, 0.55f, 0.20f), 0.05f),
            ("AwningBread",    new Color(0.95f, 0.82f, 0.30f), 0.05f),
            ("AwningDishes",   new Color(0.30f, 0.55f, 0.85f), 0.05f),
            ("AwningTextiles", new Color(0.70f, 0.30f, 0.60f), 0.05f),
            ("Player",         new Color(0.20f, 0.45f, 0.80f), 0.10f), // синий чапан-заглушка
            ("PlayerCap",      new Color(0.08f, 0.08f, 0.08f), 0.10f), // тюбетейка
            ("Melon",          new Color(0.98f, 0.82f, 0.25f), 0.35f), // жёлтая дыня-«торпеда»
            ("CartBody",       new Color(0.55f, 0.38f, 0.22f), 0.10f),
            ("CartWheel",      new Color(0.15f, 0.15f, 0.16f), 0.20f),
            ("Npc",            new Color(0.70f, 0.70f, 0.72f), 0.10f),
        };

        /// <summary>Материалы только в памяти (для тестов).</summary>
        public static GreyboxPalette CreateInMemory() => Build((n, c, s) => MakeMaterial(n, c, s));

        /// <summary>Создаёт/обновляет .mat-ассеты (GUID сохраняются между перегенерациями).</summary>
        public static GreyboxPalette LoadOrCreateAssets()
        {
            EnsureFolder(Folder);
            return Build((n, c, s) =>
            {
                string path = $"{Folder}/M_GB_{n}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = MakeMaterial(n, c, s);
                    AssetDatabase.CreateAsset(mat, path);
                }
                else
                {
                    ApplyColor(mat, c, s);
                    EditorUtility.SetDirty(mat);
                }
                return mat;
            });
        }

        static GreyboxPalette Build(System.Func<string, Color, float, Material> make)
        {
            var m = new Dictionary<string, Material>();
            foreach (var (n, c, s) in Specs) m[n] = make(n, c, s);
            return new GreyboxPalette
            {
                Ground = m["Ground"], Paving = m["Paving"], Wall = m["Wall"], WallAccent = m["WallAccent"],
                Dome = m["Dome"], Stall = m["Stall"], Crate = m["Crate"], Truck = m["Truck"], Water = m["Water"],
                Landmark = m["Landmark"], LandmarkDome = m["LandmarkDome"], Ruler = m["Ruler"],
                AwningFruits = m["AwningFruits"], AwningBread = m["AwningBread"],
                AwningDishes = m["AwningDishes"], AwningTextiles = m["AwningTextiles"],
                Player = m["Player"], PlayerCap = m["PlayerCap"], Melon = m["Melon"],
                CartBody = m["CartBody"], CartWheel = m["CartWheel"], Npc = m["Npc"],
            };
        }

        static Material MakeMaterial(string name, Color c, float smooth)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader) { name = "M_GB_" + name, enableInstancing = true };
            ApplyColor(mat, c, smooth);
            return mat;
        }

        static void ApplyColor(Material mat, Color c, float smooth)
        {
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            mat.color = c;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smooth);
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
