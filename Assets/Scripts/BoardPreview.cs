using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopologyStarter
{
    [DefaultExecutionOrder(100)]
    public sealed class BoardPreview : MonoBehaviour
    {
        private const float ConeBaseRadius = 2.03f;
        private const float ConeHeight = 4.4f;
        private const float ConeSlope = ConeBaseRadius / ConeHeight;

        [SerializeField] private StarterCell cellPrefab;
        [SerializeField] private GameObject crossPrefab;
        [SerializeField] private GameObject ringPrefab;
        [SerializeField] private GameObject trianglePrefab;
        [SerializeField] private GameObject cylinderSurface;
        [SerializeField] private GameObject torusSurface;
        [SerializeField] private GameObject coneSurface;
        [SerializeField] private GameObject infiniteSurface;

        private readonly Dictionary<Vector2Int, StarterCell> cells = new Dictionary<Vector2Int, StarterCell>();
        private readonly Stack<StarterCell> recycledCells = new Stack<StarterCell>();
        private readonly List<Vector2Int> hiddenCells = new List<Vector2Int>();
        private readonly List<Mesh> coneTileMeshes = new List<Mesh>();
        private readonly List<Transform> cubelets = new List<Transform>(27);
        private readonly List<Material> cubeColors = new List<Material>(CubeTopology.FaceCount);
        private LineRenderer cubeOutline;
        private GameObject currentPreview;
        private Camera infiniteView;
        private Transform infiniteBackground;
        private RectInt visibleArea;

        private Transform Content => currentPreview.transform;

        public event Action<StarterCell> CellShown;

        public GameObject PrefabFor(Mark mark) => mark switch
        {
            Mark.Cross => crossPrefab,
            Mark.Ring => ringPrefab,
            Mark.Triangle => trianglePrefab,
            _ => null
        };

        public bool TryGetCell(Vector2Int coordinate, out StarterCell cell) => cells.TryGetValue(coordinate, out cell);

        public void Show(BoardShape shape, int width, int height, Camera view)
        {
            if (currentPreview != null)
            {
                currentPreview.SetActive(false);
                Destroy(currentPreview);
            }
            ReleaseConeTileMeshes();
            ReleaseCubeMaterials();
            cubelets.Clear();
            cubeOutline = null;

            cells.Clear();
            recycledCells.Clear();
            infiniteView = null;
            visibleArea = default;
            currentPreview = new GameObject(shape.ToString());
            currentPreview.transform.SetParent(transform, false);

            switch (shape)
            {
                case BoardShape.Plane:
                    CreatePlane(width, height);
                    break;
                case BoardShape.Cylinder:
                    CreateCylinder(width, height);
                    break;
                case BoardShape.Torus:
                    CreateTorus(width, height);
                    break;
                case BoardShape.Cone:
                    CreateCone(width, height);
                    break;
                case BoardShape.Infinite:
                    infiniteView = view;
                    infiniteBackground = Instantiate(infiniteSurface, Content, false).transform;
                    break;
                case BoardShape.Cube:
                    CreateCube();
                    break;
            }
        }

        private void CreatePlane(int width, int height)
        {
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var position = new Vector3(x - (width - 1) * .5f, y - (height - 1) * .5f, 0);
                CreateCell(new Vector2Int(x, y), position, Quaternion.Euler(0, 180, 0), Vector2.one);
            }
        }

        private void CreateCylinder(int width, int height)
        {
            float angleStep = 2 * Mathf.PI / width;
            float radius = .5f / Mathf.Tan(angleStep * .5f);
            GameObject surface = CreateSolidSurface(cylinderSurface);
            float bodyRadius = Mathf.Max(.1f, radius - .105f);
            surface.transform.localScale = new Vector3(bodyRadius * 2, height * .5f, bodyRadius * 2);

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float angle = (x - (width - 1) * .5f) * angleStep;
                var normal = new Vector3(Mathf.Sin(angle), 0, -Mathf.Cos(angle));
                Vector3 position = normal * radius + Vector3.up * (y - (height - 1) * .5f);
                CreateCell(new Vector2Int(x, y), position, Quaternion.LookRotation(normal), Vector2.one);
            }
        }

        private void CreateTorus(int width, int height)
        {
            CreateSolidSurface(torusSurface);
            const float ringRadius = 1.94f;
            const float tubeRadius = .73f;
            float cellHeight = 1.64f * tubeRadius * Mathf.Sin(Mathf.PI / height);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float a = 2 * Mathf.PI * (x - (width - 1) * .5f) / width;
                float b = 2 * Mathf.PI * y / height;
                var radial = new Vector3(Mathf.Sin(a), 0, -Mathf.Cos(a));
                float radius = ringRadius + tubeRadius * Mathf.Cos(b);
                Vector3 normal = radial * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b);
                Vector3 rowDirection = -radial * Mathf.Sin(b) + Vector3.up * Mathf.Cos(b);
                float cellWidth = 1.64f * radius * Mathf.Sin(Mathf.PI / width);
                float lift = .09f * Mathf.Min(cellWidth, cellHeight) +
                    Mathf.Max(0, -Mathf.Cos(b)) * cellWidth * cellWidth / (8 * radius);
                Vector3 position = radial * radius + Vector3.up * (tubeRadius * Mathf.Sin(b)) + normal * lift;
                CreateCell(new Vector2Int(x, y), position, Quaternion.LookRotation(normal, rowDirection),
                    new Vector2(cellWidth, cellHeight));
            }
        }

        private void CreateCone(int width, int height)
        {
            CreateSolidSurface(coneSurface);
            const float firstRadius = 1.98f;
            const float lastRadius = .54f;
            float radiusRatio = Mathf.Pow(lastRadius / firstRadius, 1f / height);
            float angleStep = 2 * Mathf.PI / width;
            float halfAngle = angleStep * .45f;
            float rowBase = firstRadius;
            for (int y = 0; y < height; y++)
            {
                // Narrower rings need shorter tiles and leave a continuous surface at the tip.
                float rowTop = rowBase * radiusRatio;
                float bottom = Mathf.Lerp(rowBase, rowTop, .06f);
                float top = Mathf.Lerp(rowBase, rowTop, .94f);
                float radius = (bottom + top) * .5f;
                float cellWidth = 2 * radius * Mathf.Sin(halfAngle);
                float cellHeight = (bottom - top) * Mathf.Sqrt(1 + 1 / (ConeSlope * ConeSlope));
                float markSize = Mathf.Min(cellWidth, cellHeight);
                float lift = Mathf.Clamp(markSize * .10f, .015f, .035f);
                Mesh tile = CreateConeTileMesh(bottom, top, halfAngle, lift);
                coneTileMeshes.Add(tile);

                for (int x = 0; x < width; x++)
                {
                    float angle = (x - (width - 1) * .5f) * angleStep;
                    var radial = new Vector3(Mathf.Sin(angle), 0, -Mathf.Cos(angle));
                    Vector3 position = radial * radius + Vector3.up * ConeY(radius);
                    var rotation = Quaternion.LookRotation(radial + Vector3.up * ConeSlope);
                    StarterCell cell = CreateCell(new Vector2Int(x, y), position, rotation, Vector2.one);
                    cell.UseShapedTile(tile, markSize, lift + .04f * markSize);
                }

                rowBase = rowTop;
            }
        }

        private static float ConeY(float radius) => (ConeBaseRadius - radius) / ConeSlope - ConeHeight * .5f;

        private static Mesh CreateConeTileMesh(float bottom, float top, float halfAngle, float lift)
        {
            float radius = (bottom + top) * .5f;
            var origin = new Vector3(0, ConeY(radius), -radius);
            var inverse = Quaternion.Inverse(Quaternion.LookRotation(new Vector3(0, ConeSlope, -1)));
            int segments = Mathf.CeilToInt(2 * halfAngle * Mathf.Rad2Deg / 7.5f);
            var vertices = new List<Vector3>();
            var triangles = new List<int>();

            Vector3 Point(float r, float theta, float outset)
            {
                var radial = new Vector3(Mathf.Sin(theta), 0, -Mathf.Cos(theta));
                Vector3 normal = (radial + Vector3.up * ConeSlope).normalized;
                return inverse * (radial * r + Vector3.up * ConeY(r) + normal * outset - origin);
            }

            void AddStrip(int count, Func<float, Vector3> first, Func<float, Vector3> second)
            {
                int start = vertices.Count;
                for (int i = 0; i <= count; i++)
                {
                    float t = (float)i / count;
                    vertices.Add(first(t));
                    vertices.Add(second(t));
                    if (i == count) continue;
                    int a = start + i * 2;
                    triangles.Add(a);
                    triangles.Add(a + 1);
                    triangles.Add(a + 2);
                    triangles.Add(a + 2);
                    triangles.Add(a + 1);
                    triangles.Add(a + 3);
                }
            }

            float Angle(float t) => Mathf.Lerp(-halfAngle, halfAngle, t);
            float Radius(float t) => Mathf.Lerp(bottom, top, t);
            AddStrip(segments, t => Point(bottom, Angle(t), lift), t => Point(top, Angle(t), lift));
            AddStrip(segments, t => Point(bottom, Angle(t), 0), t => Point(bottom, Angle(t), lift));
            AddStrip(segments, t => Point(top, Angle(t), lift), t => Point(top, Angle(t), 0));
            AddStrip(1, t => Point(Radius(t), -halfAngle, lift), t => Point(Radius(t), -halfAngle, 0));
            AddStrip(1, t => Point(Radius(t), halfAngle, 0), t => Point(Radius(t), halfAngle, lift));

            var mesh = new Mesh { name = "Cone tile" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        private void OnDestroy()
        {
            ReleaseConeTileMeshes();
            ReleaseCubeMaterials();
        }

        private void ReleaseConeTileMeshes()
        {
            foreach (Mesh mesh in coneTileMeshes) Destroy(mesh);
            coneTileMeshes.Clear();
        }

        private void CreateCube()
        {
            Mesh blockMesh = infiniteSurface.GetComponent<MeshFilter>().sharedMesh;
            Material blockMaterial = infiniteSurface.GetComponent<MeshRenderer>().sharedMaterial;
            Material stickerMaterial = cellPrefab.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            var blocks = new Dictionary<Vector3Int, Transform>();
            for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
            for (int z = -1; z <= 1; z++)
            {
                var location = new Vector3Int(x, y, z);
                var block = new GameObject("Cubelet", typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider));
                block.transform.SetParent(Content, false);
                block.transform.localPosition = location;
                block.transform.localScale = Vector3.one * .95f;
                block.GetComponent<MeshFilter>().sharedMesh = blockMesh;
                block.GetComponent<MeshRenderer>().sharedMaterial = blockMaterial;
                blocks.Add(location, block.transform);
                cubelets.Add(block.transform);
            }

            var colors = new Color32[]
            {
                new Color32(46, 99, 163, 255), new Color32(41, 126, 87, 255),
                new Color32(157, 59, 76, 255), new Color32(158, 85, 43, 255),
                new Color32(136, 146, 161, 255), new Color32(147, 123, 43, 255)
            };
            for (int face = 0; face < CubeTopology.FaceCount; face++)
            {
                var material = new Material(stickerMaterial) { color = colors[face] };
                cubeColors.Add(material);
                Vector3Int normal = CubeTopology.Normal(face);
                Quaternion rotation = Quaternion.LookRotation(normal, CubeTopology.Up(face));
                for (int y = 0; y < CubeTopology.Size; y++)
                for (int x = 0; x < CubeTopology.Size; x++)
                {
                    Vector2Int coordinate = CubeTopology.Cell(face, x, y);
                    Vector3Int location = CubeTopology.Position(coordinate);
                    Vector3 position = (Vector3)location + (Vector3)normal * .49f;
                    StarterCell cell = CreateCell(coordinate, position, rotation, Vector2.one * .88f);
                    cell.SetBaseMaterial(material);
                    cell.transform.SetParent(blocks[location], true);
                }
            }
        }

        private void ReleaseCubeMaterials()
        {
            foreach (Material material in cubeColors) Destroy(material);
            cubeColors.Clear();
        }

        public void SelectCubeFace(int face, bool show)
        {
            if (!show)
            {
                if (cubeOutline != null) cubeOutline.enabled = false;
                return;
            }
            if (cubelets.Count == 0) return;
            if (cubeOutline == null)
            {
                cubeOutline = new GameObject("Selected cube face").AddComponent<LineRenderer>();
                cubeOutline.transform.SetParent(Content, false);
                cubeOutline.useWorldSpace = false;
                cubeOutline.alignment = LineAlignment.TransformZ;
                cubeOutline.loop = true;
                cubeOutline.sharedMaterial = Resources.Load<Material>("BoardEffect");
                cubeOutline.shadowCastingMode = ShadowCastingMode.Off;
                cubeOutline.receiveShadows = false;
                cubeOutline.widthMultiplier = .031f;
                cubeOutline.positionCount = 4;
                const float edge = 1.457f;
                cubeOutline.SetPositions(new[]
                {
                    new Vector3(-edge, -edge), new Vector3(-edge, edge),
                    new Vector3(edge, edge), new Vector3(edge, -edge)
                });
                var tint = new MaterialPropertyBlock();
                tint.SetColor("_Color", new Color(.86f, 1f, .97f, .86f));
                cubeOutline.SetPropertyBlock(tint);
            }
            Vector3 normal = CubeTopology.Normal(face);
            cubeOutline.transform.SetLocalPositionAndRotation(normal * 1.58f,
                Quaternion.LookRotation(normal, CubeTopology.Up(face)));
            cubeOutline.enabled = true;
        }

        public IEnumerator AnimateCubeFace(int face, bool clockwise)
        {
            var layer = new GameObject("Turning layer").transform;
            layer.SetParent(Content, false);
            var moving = new List<Transform>(9);
            foreach (Transform block in cubelets)
            {
                if (!CubeTopology.OnLayer(Vector3Int.RoundToInt(block.localPosition), face)) continue;
                moving.Add(block);
                block.SetParent(layer, true);
            }

            const float duration = .32f;
            Vector3 axis = CubeTopology.Normal(face);
            float angle = clockwise ? 90 : -90;
            for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                layer.localRotation = Quaternion.AngleAxis(Mathf.SmoothStep(0, angle, elapsed / duration), axis);
                yield return null;
            }
            layer.localRotation = Quaternion.AngleAxis(angle, axis);
            foreach (Transform block in moving)
            {
                block.SetParent(Content, true);
                block.localPosition = Vector3Int.RoundToInt(block.localPosition);
            }
            Destroy(layer.gameObject);

            var movedCells = new Dictionary<Vector2Int, StarterCell>(cells.Count);
            foreach (var entry in cells)
            {
                Vector2Int destination = CubeTopology.RotateCell(entry.Key, face, clockwise);
                entry.Value.Relocate(destination);
                movedCells.Add(destination, entry.Value);
            }
            cells.Clear();
            foreach (var entry in movedCells) cells.Add(entry.Key, entry.Value);
            Physics.SyncTransforms();
        }

        private GameObject CreateSolidSurface(GameObject prefab)
        {
            GameObject surface = Instantiate(prefab, Content, false);
            surface.AddComponent<MeshCollider>().sharedMesh = surface.GetComponent<MeshFilter>().sharedMesh;
            return surface;
        }

        private void LateUpdate()
        {
            if (infiniteView == null) return;

            var plane = new Plane(Content.forward, Content.position);
            Ray first = infiniteView.ViewportPointToRay(Vector3.zero);
            Ray last = infiniteView.ViewportPointToRay(new Vector3(1, 1));
            if (!plane.Raycast(first, out float firstDistance) || !plane.Raycast(last, out float lastDistance))
                return;

            Vector3 min = Content.InverseTransformPoint(first.GetPoint(firstDistance));
            Vector3 max = Content.InverseTransformPoint(last.GetPoint(lastDistance));
            int left = Mathf.FloorToInt(min.x) - 1;
            int bottom = Mathf.FloorToInt(min.y) - 1;
            var area = new RectInt(left, bottom, Mathf.CeilToInt(max.x) - left + 2, Mathf.CeilToInt(max.y) - bottom + 2);
            if (area.Equals(visibleArea)) return;
            visibleArea = area;

            hiddenCells.Clear();
            foreach (Vector2Int coordinate in cells.Keys)
            {
                if (!area.Contains(coordinate)) hiddenCells.Add(coordinate);
            }
            foreach (Vector2Int coordinate in hiddenCells)
            {
                StarterCell cell = cells[coordinate];
                cell.gameObject.SetActive(false);
                recycledCells.Push(cell);
                cells.Remove(coordinate);
            }

            for (int y = area.yMin; y < area.yMax; y++)
            for (int x = area.xMin; x < area.xMax; x++)
            {
                var coordinate = new Vector2Int(x, y);
                if (cells.ContainsKey(coordinate)) continue;
                StarterCell cell = CreateCell(coordinate, new Vector3(x, y, 0),
                    Quaternion.Euler(0, 180, 0), Vector2.one);
                CellShown?.Invoke(cell);
            }

            float padding = Mathf.Max(area.width, area.height) + 2;
            infiniteBackground.localPosition = new Vector3(area.center.x, area.center.y, .13f);
            infiniteBackground.localScale = new Vector3(padding, padding, .05f);
        }

        private StarterCell CreateCell(Vector2Int coordinate, Vector3 position, Quaternion rotation, Vector2 size)
        {
            StarterCell cell = recycledCells.Count > 0 ? recycledCells.Pop() : Instantiate(cellPrefab, Content, false);
            cell.name = $"Cell ({coordinate.x}, {coordinate.y})";
            cell.transform.SetLocalPositionAndRotation(position, rotation);
            cell.Initialize(coordinate, size);
            cell.gameObject.SetActive(true);
            cells.Add(coordinate, cell);
            return cell;
        }
    }
}
