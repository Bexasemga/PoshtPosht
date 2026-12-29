using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Столик у старта полигона с предметами «взять/рассмотреть»: дыня, лепёшка, ящик, гранат.</summary>
    public static class LabItems
    {
        public static readonly Vector3 TablePos = new(-3.5f, 0f, -9f);

        public static void Spawn(Transform parent, Material baseMat)
        {
            var table = GameObject.CreatePrimitive(PrimitiveType.Cube);
            table.name = "ItemTable";
            table.layer = Posht.Core.ProjectLayers.Environment;
            table.transform.SetParent(parent, false);
            table.transform.position = TablePos + Vector3.up * 0.45f;
            table.transform.localScale = new Vector3(1.6f, 0.9f, 0.7f);
            table.GetComponent<Renderer>().sharedMaterial = Mat(baseMat, new Color(0.55f, 0.38f, 0.22f));

            float top = 0.9f;
            Item(parent, "Дыня", PrimitiveType.Sphere, new Vector3(0.24f, 0.2f, 0.34f), TablePos + new Vector3(-0.5f, top, 0f), Mat(baseMat, new Color(0.93f, 0.8f, 0.35f)), 2.5f, "melon_take", "melon_soft");
            Item(parent, "Лепёшка", PrimitiveType.Cylinder, new Vector3(0.3f, 0.025f, 0.3f), TablePos + new Vector3(-0.05f, top, 0.05f), Mat(baseMat, new Color(0.85f, 0.6f, 0.32f)), 0.4f, "bread_crunch", "pat");
            Item(parent, "Ящик", PrimitiveType.Cube, new Vector3(0.3f, 0.2f, 0.22f), TablePos + new Vector3(0.4f, top, -0.05f), Mat(baseMat, new Color(0.42f, 0.6f, 0.3f)), 1.5f, "crate_take", "crate_put");
            Item(parent, "Гранат", PrimitiveType.Sphere, new Vector3(0.1f, 0.1f, 0.1f), TablePos + new Vector3(0.12f, top, -0.2f), Mat(baseMat, new Color(0.7f, 0.1f, 0.12f)), 0.3f, "cloth", "fruit_roll");
        }

        static Material Mat(Material src, Color c)
        {
            var m = src ? new Material(src) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            return m;
        }

        static void Item(Transform parent, string title, PrimitiveType t, Vector3 size, Vector3 bottom, Material m, float mass, string take, string hit)
        {
            var g = GameObject.CreatePrimitive(t);
            g.name = "Item_" + title;
            g.layer = Posht.Core.ProjectLayers.Cargo;
            g.transform.SetParent(parent, false);
            g.transform.localScale = t == PrimitiveType.Cylinder ? new Vector3(size.x, size.y, size.z) : size;
            float half = t == PrimitiveType.Cylinder ? size.y : size.y * 0.5f;
            g.transform.position = bottom + Vector3.up * (half + 0.005f);
            g.GetComponent<Renderer>().sharedMaterial = m;
            if (t == PrimitiveType.Cylinder) // у цилиндра капсульный коллайдер — плоская лепёшка скатится; ставим коробку
            {
                Object.DestroyImmediate(g.GetComponent<Collider>());
                var bc = g.AddComponent<BoxCollider>();
                bc.size = new Vector3(1f, 2f, 1f);
            }
            var rb = g.AddComponent<Rigidbody>();
            rb.mass = mass;
            var gr = g.AddComponent<Grabbable>();
            gr.Title = title;
            gr.HalfHeight = half; gr.TakeCue = take; gr.HitCue = hit;
            gr.Radius = Mathf.Max(size.x, size.z) * 0.5f;
        }
    }
}
