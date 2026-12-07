using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Процедурный low-poly купол: эллипсоидная полусфера (радиус основания, высота), pivot в центре основания.
    /// Двусторонний — виден и снаружи, и изнутри базара.
    /// </summary>
    public static class DomeMeshFactory
    {
        public static Mesh Create(float radius, float height, int segments = 32, int rings = 10, bool doubleSided = true)
        {
            int ringVerts = segments + 1;
            int perSide = (rings + 1) * ringVerts;
            var verts = new Vector3[doubleSided ? perSide * 2 : perSide];
            var normals = new Vector3[verts.Length];
            var uvs = new Vector2[verts.Length];

            for (int j = 0; j <= rings; j++)
            {
                float phi = j / (float)rings * Mathf.PI * 0.5f;
                float y = height * Mathf.Sin(phi);
                float r = radius * Mathf.Cos(phi);
                for (int i = 0; i <= segments; i++)
                {
                    float th = i / (float)segments * Mathf.PI * 2f;
                    var p = new Vector3(r * Mathf.Sin(th), y, r * Mathf.Cos(th));
                    var n = new Vector3(p.x / (radius * radius), p.y / (height * height), p.z / (radius * radius)).normalized;
                    if (j == rings) n = Vector3.up;
                    int k = j * ringVerts + i;
                    verts[k] = p; normals[k] = n; uvs[k] = new Vector2(i / (float)segments, j / (float)rings);
                    if (doubleSided) { verts[k + perSide] = p; normals[k + perSide] = -n; uvs[k + perSide] = uvs[k]; }
                }
            }

            int quads = rings * segments;
            var tris = new int[quads * 6 * (doubleSided ? 2 : 1)];
            int t = 0;
            for (int j = 0; j < rings; j++)
            for (int i = 0; i < segments; i++)
            {
                int a = j * ringVerts + i, b = a + 1, c = a + ringVerts, d = c + 1;
                // Снаружи (по часовой при взгляде снаружи — front face в Unity)
                tris[t++] = a; tris[t++] = b; tris[t++] = c;
                tris[t++] = b; tris[t++] = d; tris[t++] = c;
                if (doubleSided)
                {
                    int o = perSide;
                    tris[t++] = a + o; tris[t++] = c + o; tris[t++] = b + o;
                    tris[t++] = b + o; tris[t++] = c + o; tris[t++] = d + o;
                }
            }

            var mesh = new Mesh { name = "SM_Dome" };
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
