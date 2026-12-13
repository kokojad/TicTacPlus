using TopologyStarter;
using UnityEngine;

namespace TicTacPlus.Tactics
{
    internal readonly struct SurfaceTile
    {
        public readonly Vector3 Center;
        public readonly Vector3 Normal;
        public readonly Quaternion Rotation;
        public readonly float Scale;

        public SurfaceTile(Vector3 center, Vector3 normal, Vector3 forward, float scale)
        {
            Center = center;
            Normal = normal;
            Rotation = Quaternion.LookRotation(forward, normal);
            Scale = scale;
        }
    }

    internal static class BattleSurface
    {
        private const float Around = 2 * Mathf.PI / Battle.Width;
        private const float CylinderRadius = 2.15f;
        private const float CylinderRow = .81f;
        private const float TorusRing = 3.40f;
        private const float TorusTube = 1.48f;
        private const float ConeBottom = 3.35f;
        private const float ConeTop = 1.02f;
        private const float ConeRow = .74f;
        private const float ConeStart = -4.58f;
        private const float ConeTip = 5.34f;

        public static SurfaceTile Sample(BoardShape shape, float column, float row)
        {
            float x = column - (Battle.Width - 1) * .5f;
            float y = row - (Battle.Height - 1) * .5f;
            float angle = x * Around;
            var radial = new Vector3(Mathf.Sin(angle), 0, -Mathf.Cos(angle));
            switch (shape)
            {
                case BoardShape.Cylinder:
                    return new SurfaceTile(radial * CylinderRadius + Vector3.up * (y * CylinderRow),
                        radial, Vector3.up, .81f);
                case BoardShape.Torus:
                    float coil = (row - 2) * 2 * Mathf.PI / Battle.Height + .24f;
                    float sin = Mathf.Sin(coil), cos = Mathf.Cos(coil);
                    Vector3 normal = radial * cos + Vector3.up * sin;
                    var forward = -radial * sin + Vector3.up * cos;
                    return new SurfaceTile(radial * TorusRing + normal * TorusTube, normal, forward, .78f);
                case BoardShape.Cone:
                    float depth = (row + .5f) / Battle.Height;
                    float radius = Mathf.LerpUnclamped(ConeBottom, ConeTop, depth);
                    float slope = (ConeBottom - ConeTop) / (Battle.Height * ConeRow);
                    return new SurfaceTile(radial * radius + Vector3.up * (ConeStart + (row + .5f) * ConeRow),
                        (radial + Vector3.up * slope).normalized, (Vector3.up - radial * slope).normalized,
                        Mathf.Min(.76f, radius * Around * .88f));
                default:
                    return new SurfaceTile(new Vector3(x, 0, y), Vector3.up, Vector3.forward, 1);
            }
        }

        public static Mesh Patch(BoardShape shape, Rect range, int columns, int rows, float lift)
        {
            var vertices = new Vector3[(columns + 1) * (rows + 1)];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[columns * rows * 6];
            int face = 0;
            for (int y = 0; y <= rows; y++)
            for (int x = 0; x <= columns; x++)
            {
                int index = y * (columns + 1) + x;
                SurfaceTile pose = Sample(shape, Mathf.Lerp(range.xMin, range.xMax, (float)x / columns),
                    Mathf.Lerp(range.yMin, range.yMax, (float)y / rows));
                vertices[index] = pose.Center + pose.Normal * lift;
                normals[index] = pose.Normal;
                if (y == rows || x == columns) continue;
                int next = index + columns + 1;
                triangles[face++] = index;
                triangles[face++] = next;
                triangles[face++] = index + 1;
                triangles[face++] = index + 1;
                triangles[face++] = next;
                triangles[face++] = next + 1;
            }
            return new Mesh { name = "Battlefield surface", vertices = vertices, normals = normals, triangles = triangles };
        }

        public static Vector3 CylinderBody => new Vector3(CylinderRadius * 1.94f, Battle.Height * CylinderRow * .5f, CylinderRadius * 1.94f);

        public static Mesh ConeCap()
        {
            const int segments = Battle.Width * 4;
            var vertices = new Vector3[segments + 1];
            var triangles = new int[segments * 3];
            vertices[0] = Vector3.up * ConeTip;
            for (int i = 0; i < segments; i++)
            {
                float column = (float)i / segments * Battle.Width - .5f;
                SurfaceTile edge = Sample(BoardShape.Cone, column, Battle.Height - .5f);
                vertices[i + 1] = edge.Center - edge.Normal * .045f;
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = (i + 1) % segments + 1;
                triangles[i * 3 + 2] = i + 1;
            }
            var cap = new Mesh { name = "Cone tip", vertices = vertices, triangles = triangles };
            cap.RecalculateNormals();
            return cap;
        }
    }
}
