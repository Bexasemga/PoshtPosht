using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>Материалы светящихся пылинок в Resources/Atmos (GlowMotes грузит их по имени). Перезаписывает значения.</summary>
    public static class GlowMoteMaterials
    {
        const string Dir = "Assets/_Project/Resources/Atmos";

        [MenuItem("Tools/Posht/Atmosphere/Build Mote Materials")]
        public static void Build()
        {
            AssetDatabase.Refresh();
            Make("M_GlowMote", new Color(7f, 5.4f, 3.6f, 1f), 1.6f, 0.16f, 2.4f, 2.4f);
            Make("M_GlowMoteBokeh", new Color(3.2f, 2.4f, 1.6f, 1f), 1.0f, 0.12f, 1.4f, 1.5f);
            AssetDatabase.SaveAssets();
            Debug.Log("[GlowMotes] материалы собраны");
        }

        static void Make(string name, Color color, float sharp, float amb, float sun, float lamp)
        {
            string path = $"{Dir}/{name}.mat";
            var sh = Shader.Find("Posht/GlowMote");
            if (!sh) { Debug.LogError("[GlowMotes] нет шейдера Posht/GlowMote"); return; }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(sh) { name = name }; AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_Color", color); m.SetFloat("_Sharp", sharp); m.SetFloat("_Amb", amb);
            m.SetFloat("_SunGain", sun); m.SetFloat("_LampGain", lamp);
            EditorUtility.SetDirty(m);
        }
    }
}
