using Posht.EditorTools.Art;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Графика 15.12: рельеф и узор на архитектуре. У купола, ворот и метро слот атласа M_PAL_Atlas
    /// меняется на M_PAL_Atlas_Surface (штукатурка, кирпич, майолика, черепица, грязь у основания),
    /// у домов — на M_PAL_Atlas_SurfaceCity (то же + бетонные панели и выцветшие афиши).
    /// Ряды (Art_Market/Bazaar/Wholesale) — M_PAL_Atlas_SurfaceMarket: без узора, ткань навесов колышется от ветра.
    /// Люди и транспорт не трогаются.
    /// </summary>
    public static class ChorsuSurfaceDresser
    {
        static readonly string[] Monument = { "SM_ChorsuDome", "SM_Metro", "SM_Alley_Gate" };
        static readonly string[] City = { "Backdrop_", "SM_Backdrop", "Facade_", "House_", "SM_Wholesale_Warehouse", "SM_Wholesale_Dock", "Art_Houses" };
        static readonly string[] Market = { "Art_Market", "Art_Bazaar", "Art_Wholesale" };

        public static string Apply(GameObject root)
        {
            var atlas = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.PathFor(PaletteMaterials.AtlasKey));
            var mon = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.SurfacePath);
            var city = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.SurfaceCityPath);
            var market = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.SurfaceMarketPath);
            if (!atlas || !mon || !city || !market) return "SurfaceDresser: нет материалов (Build Palette Materials)";
            int nm = 0, nc = 0, nk = 0;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                int slot = System.Array.IndexOf(mats, atlas);
                if (slot < 0) continue;
                var kind = Kind(r.transform);
                if (kind == 0) continue;
                mats[slot] = kind == 1 ? mon : kind == 2 ? city : market;
                r.sharedMaterials = mats;
                if (kind == 1) nm++; else if (kind == 2) nc++; else nk++;
            }
            return $"SurfaceDresser: рельеф на памятниках {nm}, на домах {nc}, ряды с ветром {nk}";
        }

        static int Kind(Transform t)
        {
            for (; t; t = t.parent)
            {
                foreach (var p in Monument) if (t.name.StartsWith(p)) return 1;
                foreach (var p in City) if (t.name.StartsWith(p)) return 2;
                foreach (var p in Market) if (t.name == p) return 3;
            }
            return 0;
        }
    }
}
