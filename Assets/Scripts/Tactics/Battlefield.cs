using System;
using System.Collections;
using System.Collections.Generic;
using TopologyStarter;
using UnityEngine;
using UnityEngine.Rendering;

namespace TicTacPlus.Tactics
{
    internal sealed class Battlefield : IDisposable
    {
        public const float RailWidth = .30f;
        private readonly Transform root;
        private readonly Transform effects;
        private readonly Camera camera;
        private readonly List<Mesh> mapMeshes = new List<Mesh>();
        private Transform map;
        private BoardShape shape;
        private float pitch, yaw, zoom;
        private bool orbiting;
        private Vector2 lastMouse;
        private readonly Dictionary<Collider, Vector2Int> picks = new Dictionary<Collider, Vector2Int>();
        private readonly Dictionary<Collider, BattlePiece> piecePicks = new Dictionary<Collider, BattlePiece>();
        private readonly Dictionary<BattlePiece, Transform> models = new Dictionary<BattlePiece, Transform>();
        private readonly Dictionary<BattlePiece, Transform> bars = new Dictionary<BattlePiece, Transform>();
        private readonly Dictionary<Warrior, Renderer> bonuses = new Dictionary<Warrior, Renderer>();
        private readonly Dictionary<Color32, Material> materials = new Dictionary<Color32, Material>();
        private readonly MeshRenderer[,] ground = new MeshRenderer[Battle.Width, Battle.Height];
        private readonly Material[,] baseGround = new Material[Battle.Width, Battle.Height];
        private readonly Material moveColor, strikeColor, focusColor, territoryColor, auraColor, formationColor, upgradeColor;
        private MeshRenderer flag;

        private static readonly Color32 Azure = new Color32(56, 205, 182, 255);
        private static readonly Color32 Scarlet = new Color32(230, 101, 105, 255);
        private static readonly Color32 Gold = new Color32(244, 191, 100, 255);
        private static readonly Color32 Steel = new Color32(195, 220, 227, 255);
        private static readonly Color32 Dark = new Color32(35, 48, 65, 255);
        private static readonly Color32 Stone = new Color32(141, 130, 108, 255);
        private static readonly Color32 Timber = new Color32(94, 60, 42, 255);
        private static readonly Color32 Plaster = new Color32(213, 182, 134, 255);

        public Battlefield(Transform root)
        {
            this.root = root;
            var cameraObject = new GameObject("Камера поля", typeof(Camera));
            cameraObject.transform.SetParent(root, false);
            camera = cameraObject.GetComponent<Camera>();
            camera.rect = new Rect(RailWidth, .057f, 1 - RailWidth, .804f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(31, 39, 30, 255);
            camera.orthographic = true;
            camera.nearClipPlane = .05f;
            camera.farClipPlane = 60;
            camera.allowHDR = false;

            var lightObject = new GameObject("Свет поля", typeof(Light));
            lightObject.transform.SetParent(root, false);
            lightObject.transform.rotation = Quaternion.Euler(48, -32, 0);
            var light = lightObject.GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.03f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color32(115, 116, 95, 255);

            effects = new GameObject("Боевые эффекты").transform;
            effects.SetParent(root, false);
            moveColor = Paint(new Color32(55, 119, 108, 255));
            strikeColor = Paint(new Color32(177, 79, 64, 255));
            focusColor = Paint(new Color32(173, 132, 66, 255));
            territoryColor = Paint(new Color32(96, 116, 77, 255));
            auraColor = Paint(new Color32(101, 92, 136, 255));
            formationColor = Paint(Gold);
            upgradeColor = Paint(new Color32(192, 154, 243, 255));
        }

        public void SetShape(BoardShape next)
        {
            if (map != null && shape == next) return;
            if (map != null)
            {
                map.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(map.gameObject);
                ReleaseMapMeshes();
            }
            shape = next;
            map = new GameObject("Карта боя").transform;
            map.SetParent(root, false);
            picks.Clear();
            pitch = shape == BoardShape.Plane ? 57 : shape == BoardShape.Torus ? 43 : 20;
            yaw = -13;
            zoom = 1;
            orbiting = false;
            Frame(false);

            var earth = new Color32(62, 49, 37, 255);
            if (shape == BoardShape.Plane)
            {
                BuildScenery();
                Part(map, "Основание", PrimitiveType.Cube, new Vector3(0, -.26f, 0),
                    new Vector3(Battle.Width + .2f, .34f, Battle.Height + .2f), earth);
            }
            else
            {
                var span = new Rect(-.5f, -.5f, Battle.Width, Battle.Height);
                SurfaceMesh("Основание", BattleSurface.Patch(shape, span, Battle.Width * 4, Battle.Height * 4, -.045f), earth);
                if (shape == BoardShape.Cylinder)
                    Part(map, "Каменное ядро", PrimitiveType.Cylinder, Vector3.zero, BattleSurface.CylinderBody, earth, true);
                if (shape == BoardShape.Cone)
                    SurfaceMesh("Вершина", BattleSurface.ConeCap(), earth);
            }

            for (int y = 0; y < Battle.Height; y++)
            for (int x = 0; x < Battle.Width; x++)
            {
                var cell = new Vector2Int(x, y);
                Land land = Battle.Ground(cell);
                Color32 color = land switch
                {
                    Land.Cover => new Color32(66, 92, 54, 255),
                    Land.Rock => new Color32(79, 78, 70, 255),
                    Land.Banner => new Color32(128, 104, 61, 255),
                    _ => (x + y) % 2 == 0 ? new Color32(93, 100, 64, 255) : new Color32(79, 88, 59, 255)
                };
                string tileName = $"Клетка {x}, {y}";
                Transform tile = shape == BoardShape.Plane
                    ? Part(map, tileName, PrimitiveType.Cube, new Vector3(x - (Battle.Width - 1) * .5f, -.07f, y - (Battle.Height - 1) * .5f),
                        new Vector3(.94f, .14f, .94f), color, true)
                    : SurfaceMesh(tileName, BattleSurface.Patch(shape, new Rect(x - .46f, y - .46f, .92f, .92f), 4, 4, .005f), color);
                ground[x, y] = tile.GetComponent<MeshRenderer>();
                baseGround[x, y] = ground[x, y].sharedMaterial;
                picks.Add(tile.GetComponent<Collider>(), cell);
                if (land == Land.Cover)
                {
                    Transform site = Site("Укрытие", cell);
                    Part(site, "Укрытие", PrimitiveType.Cube, new Vector3(-.29f, .11f, .27f),
                        new Vector3(.24f, .23f, .29f), new Color32(52, 103, 70, 255)).localRotation = Quaternion.Euler(0, 20, 0);
                    Part(site, "Куст", PrimitiveType.Sphere, new Vector3(.27f, .11f, .27f),
                        new Vector3(.25f, .24f, .28f), new Color32(68, 128, 83, 255));
                }
                else if (land == Land.Rock)
                {
                    Transform rock = Part(Site("Камни", cell), "Скала", PrimitiveType.Cube, Vector3.up * .19f,
                        new Vector3(.62f, .39f, .56f), new Color32(96, 101, 116, 255));
                    rock.localRotation = Quaternion.Euler(6, x == 1 ? 17 : -19, 8);
                }
            }

            Transform standard = Site("Точка захвата", Battle.Banner);
            var banner = new Vector3(-.31f, 0, .27f);
            Part(standard, "Древко", PrimitiveType.Cylinder, banner + Vector3.up * .38f,
                new Vector3(.037f, .38f, .037f), Steel);
            flag = Part(standard, "Знамя", PrimitiveType.Cube, banner + new Vector3(.17f, .64f, 0),
                new Vector3(.34f, .23f, .025f), Gold).GetComponent<MeshRenderer>();
        }

        private void BuildScenery()
        {
            Part(map, "Равнина", PrimitiveType.Cube, new Vector3(0, -.53f, .4f),
                new Vector3(20f, .18f, 16.4f), new Color32(49, 61, 36, 255));
            var wall = new GameObject("Крепостная стена").transform;
            wall.SetParent(map, false);
            wall.localPosition = Vector3.forward * 1.95f;
            var stone = new Color32(111, 106, 92, 255);
            var coping = new Color32(141, 130, 108, 255);
            foreach (float x in new[] { -3.2f, 3.2f })
            {
                Part(wall, "Башня", PrimitiveType.Cube, new Vector3(x, .73f, 4.65f),
                    new Vector3(1.05f, 2.45f, 1.05f), stone);
                Part(wall, "Венец башни", PrimitiveType.Cube, new Vector3(x, 1.98f, 4.65f),
                    new Vector3(1.18f, .26f, 1.18f), coping);
                for (int a = -1; a <= 1; a++)
                for (int b = -1; b <= 1; b++)
                {
                    if (Mathf.Abs(a) != 1 && Mathf.Abs(b) != 1) continue;
                    Part(wall, "Зубец", PrimitiveType.Cube, new Vector3(x + a * .43f, 2.21f, 4.65f + b * .43f),
                        new Vector3(.30f, .24f, .30f), coping);
                }
                Part(wall, "Бойница", PrimitiveType.Cube, new Vector3(x, 1.35f, 4.12f),
                    new Vector3(.13f, .42f, .018f), Dark);
            }
            Part(wall, "Куртина", PrimitiveType.Cube, new Vector3(0, .35f, 4.92f),
                new Vector3(6f, 1.65f, .52f), stone);
            for (int row = 0; row < 3; row++)
            for (int block = -4; block <= 4; block++)
            {
                if (Mathf.Abs(block) < 2) continue;
                float x = block * .52f + (row % 2 == 0 ? 0 : .25f);
                Part(wall, "Кладка", PrimitiveType.Cube, new Vector3(x, -.12f + row * .38f, 4.646f),
                    new Vector3(.49f, .24f, .043f), block % 2 == 0 ? coping : stone);
            }
            for (int x = -6; x <= 6; x++)
                Part(wall, "Стенной зубец", PrimitiveType.Cube, new Vector3(x * .44f, 1.23f, 4.92f),
                    new Vector3(.27f, .27f, .5f), coping);
            Part(wall, "Дубовые ворота", PrimitiveType.Cube, new Vector3(0, .25f, 4.65f),
                new Vector3(.79f, 1.12f, .05f), new Color32(77, 57, 37, 255));
            for (int x = -2; x <= 2; x++)
                Part(wall, "Доска ворот", PrimitiveType.Cube, new Vector3(x * .15f, .25f, 4.615f),
                    new Vector3(.117f, 1.08f, .028f), new Color32(103, 76, 46, 255));
            foreach (float x in new[] { -7.3f, 7.45f })
            foreach (float z in new[] { -4.1f, .3f, 4.45f })
            {
                Part(map, "Дерево", PrimitiveType.Cylinder, new Vector3(x, .19f, z),
                    new Vector3(.12f, .60f, .12f), new Color32(83, 64, 42, 255));
                Part(map, "Крона", PrimitiveType.Sphere, new Vector3(x, .92f, z),
                    new Vector3(.75f, 1.02f, .76f), new Color32(57, 84, 49, 255));
                Part(map, "Крона", PrimitiveType.Sphere, new Vector3(x + .22f, 1.05f, z + .14f),
                    new Vector3(.49f, .70f, .54f), new Color32(77, 102, 57, 255));
            }
        }

        private SurfaceTile Pose(Vector2 tile) => BattleSurface.Sample(shape, tile.x, tile.y);

        private Transform Site(string label, Vector2Int tile)
        {
            var anchor = new GameObject(label).transform;
            anchor.SetParent(map, false);
            Place(anchor, Pose(tile));
            return anchor;
        }

        private static void Place(Transform model, SurfaceTile pose, float lift = 0)
        {
            model.SetPositionAndRotation(pose.Center + pose.Normal * (lift * pose.Scale), pose.Rotation);
            model.localScale = Vector3.one * pose.Scale;
        }

        private Transform SurfaceMesh(string label, Mesh mesh, Color32 color)
        {
            mapMeshes.Add(mesh);
            var surface = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
            surface.transform.SetParent(map, false);
            surface.GetComponent<MeshFilter>().sharedMesh = mesh;
            surface.GetComponent<MeshRenderer>().sharedMaterial = Paint(color);
            surface.GetComponent<MeshCollider>().sharedMesh = mesh;
            return surface.transform;
        }

        public void Frame(bool readInput)
        {
            if (readInput)
            {
                Vector2 mouse = Input.mousePosition;
                bool overMap = camera.pixelRect.Contains(mouse);
                if (Input.GetMouseButtonDown(2) && overMap) orbiting = true;
                if (!Input.GetMouseButton(2)) orbiting = false;
                if (orbiting)
                {
                    Vector2 drag = mouse - lastMouse;
                    if (!Input.GetMouseButtonDown(2))
                    {
                        yaw -= drag.x * .27f;
                        pitch = Mathf.Clamp(pitch + drag.y * .24f, shape == BoardShape.Plane ? 24 : -76, 86);
                    }
                }
                lastMouse = mouse;
                if (overMap) zoom = Mathf.Clamp(zoom * Mathf.Exp(-Input.mouseScrollDelta.y * .11f), .37f, 1.55f);
            }
            var margin = shape switch
            {
                BoardShape.Plane => new Vector2(8.35f, 7.55f),
                BoardShape.Cylinder => new Vector2(3.35f, 5.9f),
                BoardShape.Torus => new Vector2(5.65f, 5.05f),
                _ => new Vector2(4.15f, 6.1f)
            };
            camera.orthographicSize = zoom * Mathf.Max(margin.y, margin.x / Mathf.Max(.1f, camera.aspect));
            Quaternion direction = Quaternion.Euler(pitch, yaw, 0);
            camera.transform.SetPositionAndRotation(direction * (Vector3.back * 24), direction);
        }

        public void FaceHome(Side side)
        {
            if (shape != BoardShape.Torus) return;
            pitch = side == Side.Azure ? 43 : -67;
            yaw = side == Side.Azure ? -13 : 167;
            Frame(false);
        }

        public bool Pick(Vector2 screen, out Vector2Int cell)
        {
            cell = default;
            if (!camera.pixelRect.Contains(screen)) return false;
            Physics.SyncTransforms();
            if (!Physics.Raycast(camera.ScreenPointToRay(screen), out RaycastHit hit, 40)) return false;
            if (piecePicks.TryGetValue(hit.collider, out BattlePiece piece))
            {
                cell = piece.Position;
                return true;
            }
            return picks.TryGetValue(hit.collider, out cell);
        }

        public void Show(Battle battle, Func<Vector2Int, TileMark> mark)
        {
            var obsolete = new List<BattlePiece>();
            foreach (var pair in models)
            {
                if (battle.At(pair.Key.Position) != pair.Key)
                {
                    piecePicks.Remove(pair.Value.GetComponent<BoxCollider>());
                    pair.Value.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(pair.Value.gameObject);
                    obsolete.Add(pair.Key);
                }
            }
            foreach (BattlePiece piece in obsolete)
            {
                models.Remove(piece);
                bars.Remove(piece);
                if (piece is Warrior unit) bonuses.Remove(unit);
            }
            foreach (Building building in battle.Buildings)
            {
                if (!models.ContainsKey(building)) CreateBuilding(building);
                Place(models[building], Pose(building.Position));
                ShowHealth(building);
            }
            foreach (Warrior unit in battle.Warriors)
            {
                if (!models.ContainsKey(unit)) CreateWarrior(unit);
                Place(models[unit], Pose(unit.Position));
                ShowHealth(unit);
                bool hasFormation = battle.Wall(unit) || battle.Wedge(unit) || battle.Spread(unit) || unit.Guarding;
                bool hasUpgrade = battle.NearBuilding(unit, BuildingKind.Forge) || battle.NearBuilding(unit, BuildingKind.Tower);
                Renderer effect = bonuses[unit];
                effect.enabled = hasFormation || hasUpgrade;
                effect.sharedMaterial = hasUpgrade ? upgradeColor : formationColor;
            }

            for (int y = 0; y < Battle.Height; y++)
            for (int x = 0; x < Battle.Width; x++)
            {
                ground[x, y].sharedMaterial = mark(new Vector2Int(x, y)) switch
                {
                    TileMark.Focus => focusColor,
                    TileMark.Available => moveColor,
                    TileMark.Target => strikeColor,
                    TileMark.Aura => auraColor,
                    TileMark.Territory => territoryColor,
                    _ => baseGround[x, y]
                };
            }
            flag.sharedMaterial = Paint(battle.Claim == Side.Azure ? Azure : battle.Claim == Side.Scarlet ? Scarlet : Gold);
        }

        private void ShowHealth(BattlePiece piece)
        {
            Transform bar = bars[piece];
            bar.localScale = new Vector3((piece is Building ? .69f : .47f) * piece.Health / piece.MaxHealth, .021f, .085f);
        }

        public IEnumerator Arrive(BattlePiece piece)
        {
            if (!models.TryGetValue(piece, out Transform model)) yield break;
            SurfaceTile end = Pose(piece.Position);
            if (piece is Building)
            {
                for (float time = 0; time < .19f; time += Time.unscaledDeltaTime)
                {
                    if (model == null || !model.gameObject.activeSelf) yield break;
                    Place(model, end, -.35f * (1 - time / .19f));
                    yield return null;
                }
                if (model == null || !model.gameObject.activeSelf) yield break;
                Place(model, end);
            }
            yield return Burst(end.Center + end.Normal * .15f, end.Rotation, piece is Building ? Gold : Team(piece.Side));
        }

        public IEnumerator Move(Battle battle, Warrior unit, Vector2Int from, List<Vector2Int> path)
        {
            Transform model = models[unit];
            foreach (Vector2Int tile in path)
            {
                Vector2 delta = battle.Delta(from, tile);
                for (float time = 0; time < .115f; time += Time.unscaledDeltaTime)
                {
                    float t = time / .115f;
                    Place(model, Pose((Vector2)from + delta * t), .09f * Mathf.Sin(t * Mathf.PI));
                    yield return null;
                }
                Place(model, Pose(tile));
                from = tile;
            }
        }

        public IEnumerator Strike(Battle battle, Warrior attacker, BattlePiece target)
        {
            Transform figure = models[attacker];
            Vector2 start = attacker.Position;
            Vector2 delta = battle.Delta(attacker.Position, target.Position);
            SurfaceTile origin = Pose(start);
            Transform trail = attacker.Kind == WarriorKind.Archer
                ? Part(effects, "Стрела", PrimitiveType.Cube, origin.Center + origin.Normal * .57f, new Vector3(.034f, .034f, .29f), Steel)
                : null;
            for (float time = 0; time < .23f; time += Time.unscaledDeltaTime)
            {
                float t = time / .23f;
                float arc = Mathf.Sin(Mathf.PI * t);
                if (trail != null)
                {
                    SurfaceTile flight = Pose(start + delta * t);
                    Vector3 direction = Pose(start + delta * (t + .025f)).Center - flight.Center;
                    trail.SetPositionAndRotation(flight.Center + flight.Normal * ((.53f + .27f * arc) * flight.Scale),
                        Quaternion.LookRotation(direction, flight.Normal));
                }
                else
                    Place(figure, Pose(start + delta.normalized * (.26f * arc)));
                yield return null;
            }
            Place(figure, origin);
            if (trail != null) UnityEngine.Object.Destroy(trail.gameObject);
            SurfaceTile hit = Pose(target.Position);
            Vector3 impact = hit.Center + hit.Normal * (.39f * hit.Scale);
            yield return Burst(impact, hit.Rotation, new Color32(255, 176, 88, 255));
            if (!target.Alive && target is Building)
            {
                models[target].localScale *= .66f;
                yield return Burst(impact - hit.Normal * .16f, hit.Rotation, Stone);
            }
        }

        public IEnumerator Fortify(Warrior unit)
        {
            bonuses[unit].enabled = true;
            SurfaceTile pose = Pose(unit.Position);
            yield return Burst(pose.Center + pose.Normal * .21f, pose.Rotation, Gold);
        }

        private IEnumerator Burst(Vector3 center, Quaternion orientation, Color32 color)
        {
            var pieces = new Transform[7];
            for (int i = 0; i < pieces.Length; i++)
                pieces[i] = Part(effects, "Искра", PrimitiveType.Cube, center, Vector3.one * .07f, color);
            for (float time = 0; time < .24f; time += Time.unscaledDeltaTime)
            {
                float t = time / .24f;
                for (int i = 0; i < pieces.Length; i++)
                {
                    float angle = i * 2 * Mathf.PI / pieces.Length;
                    var direction = new Vector3(Mathf.Cos(angle), .4f + .2f * (i % 3), Mathf.Sin(angle));
                    pieces[i].position = center + orientation * direction * (.09f + .38f * t);
                    pieces[i].localScale = Vector3.one * (.085f * (1 - t));
                    pieces[i].localRotation = Quaternion.Euler(0, angle * Mathf.Rad2Deg + t * 80, 35);
                }
                yield return null;
            }
            foreach (Transform piece in pieces) UnityEngine.Object.Destroy(piece.gameObject);
        }

        public void ClearEffects()
        {
            foreach (Transform effect in effects)
            {
                effect.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(effect.gameObject);
            }
        }

        private static Color32 Team(Side side) => side == Side.Azure ? Azure : Scarlet;

        private static Color32 FactionTrim(Faction faction) => faction switch
        {
            Faction.Crosses => new Color32(224, 181, 87, 255),
            Faction.Triangles => new Color32(154, 199, 224, 255),
            Faction.Squares => new Color32(234, 224, 193, 255),
            _ => new Color32(191, 157, 221, 255)
        };

        private void CreateBuilding(Building building)
        {
            var model = new GameObject(building.Kind.ToString()).transform;
            model.SetParent(root, false);
            models.Add(building, model);
            float height = building.Kind switch
            {
                BuildingKind.Keep => 1.12f,
                BuildingKind.Tower => .95f,
                BuildingKind.Forge => .66f,
                BuildingKind.Barracks => .64f,
                _ => .57f
            };
            Pickable(model, building, new Vector3(.73f, height, .64f));
            Color32 team = Team(building.Side);
            Color32 trim = FactionTrim(building.Faction);
            Part(model, "Площадка", PrimitiveType.Cube, new Vector3(0, .045f, .02f),
                new Vector3(.84f, .09f, .79f), Timber);
            Part(model, "Цвет стороны", PrimitiveType.Cube, new Vector3(0, .095f, .02f),
                new Vector3(.80f, .027f, .76f), team);
            Part(model, "Основа полосы прочности", PrimitiveType.Cube, new Vector3(0, .039f, -.414f),
                new Vector3(.74f, .022f, .108f), Dark);
            bars.Add(building, Part(model, "Прочность", PrimitiveType.Cube, new Vector3(0, .054f, -.414f),
                new Vector3(.69f, .021f, .085f), team));

            switch (building.Kind)
            {
                case BuildingKind.Keep:
                    Part(model, "Донжон", PrimitiveType.Cube, new Vector3(0, .44f, .04f),
                        new Vector3(.48f, .68f, .51f), Stone);
                    foreach (float x in new[] { -.265f, .265f })
                    {
                        Part(model, "Угловая башня", PrimitiveType.Cube, new Vector3(x, .48f, .075f),
                            new Vector3(.22f, .79f, .49f), Plaster);
                        Part(model, "Парапет", PrimitiveType.Cube, new Vector3(x, .89f, .075f),
                            new Vector3(.26f, .11f, .53f), Stone);
                        foreach (float z in new[] { -.14f, .08f, .29f })
                            Part(model, "Зубец", PrimitiveType.Cube, new Vector3(x, .98f, z),
                                new Vector3(.19f, .10f, .12f), Plaster);
                    }
                    Part(model, "Ворота", PrimitiveType.Cube, new Vector3(0, .27f, -.222f),
                        new Vector3(.22f, .34f, .03f), Timber);
                    AddHeraldry(model, building.Faction, team, new Vector3(0, .65f, -.232f));
                    Part(model, "Древко башни", PrimitiveType.Cylinder, new Vector3(0, .99f, .15f),
                        new Vector3(.032f, .22f, .032f), Steel);
                    Part(model, "Флаг крепости", PrimitiveType.Cube, new Vector3(.15f, 1.15f, .15f),
                        new Vector3(.29f, .17f, .025f), team);
                    break;
                case BuildingKind.Tower:
                    Part(model, "Смотровая башня", PrimitiveType.Cube, new Vector3(0, .47f, .02f),
                        new Vector3(.44f, .75f, .43f), Stone);
                    Part(model, "Верхняя площадка", PrimitiveType.Cube, new Vector3(0, .84f, .02f),
                        new Vector3(.64f, .12f, .60f), Plaster);
                    for (int x = -1; x <= 1; x++)
                    foreach (float z in new[] { -.225f, .265f })
                        Part(model, "Зубец", PrimitiveType.Cube, new Vector3(x * .22f, .94f, z),
                            new Vector3(.15f, .13f, .11f), Stone);
                    Part(model, "Бойница", PrimitiveType.Cube, new Vector3(0, .63f, -.203f),
                        new Vector3(.076f, .19f, .025f), Dark);
                    Part(model, "Вымпел", PrimitiveType.Cube, new Vector3(.15f, .61f, -.205f),
                        new Vector3(.14f, .31f, .025f), team);
                    break;
                case BuildingKind.Market:
                    foreach (float x in new[] { -.29f, .29f })
                    foreach (float z in new[] { -.22f, .23f })
                        Part(model, "Стойка навеса", PrimitiveType.Cube, new Vector3(x, .34f, z),
                            new Vector3(.056f, .48f, .056f), Timber);
                    Part(model, "Прилавок", PrimitiveType.Cube, new Vector3(0, .20f, -.11f),
                        new Vector3(.62f, .20f, .28f), Timber);
                    for (int x = -3; x <= 3; x++)
                    {
                        Color32 cloth = x % 2 == 0 ? team : Plaster;
                        Part(model, "Полоса навеса", PrimitiveType.Cube, new Vector3(x * .105f, .57f, 0),
                            new Vector3(.105f, .04f, .64f), cloth).localRotation = Quaternion.Euler(12, 0, 0);
                    }
                    Part(model, "Товары", PrimitiveType.Sphere, new Vector3(-.17f, .32f, -.15f),
                        new Vector3(.14f, .13f, .13f), Gold);
                    Part(model, "Бочка", PrimitiveType.Cylinder, new Vector3(.195f, .235f, -.29f),
                        new Vector3(.16f, .14f, .16f), trim);
                    break;
                default:
                    bool smithy = building.Kind == BuildingKind.Forge;
                    Part(model, "Стены", PrimitiveType.Cube, new Vector3(0, .295f, .035f),
                        new Vector3(.62f, .40f, .52f), smithy ? Stone : Plaster);
                    foreach (float x in new[] { -.168f, .168f })
                        Part(model, "Скат крыши", PrimitiveType.Cube, new Vector3(x, .59f, .02f),
                            new Vector3(.42f, .075f, .67f), smithy ? Dark : team).localRotation = Quaternion.Euler(0, 0, x < 0 ? 32 : -32);
                    Part(model, "Дверь", PrimitiveType.Cube, new Vector3(0, .234f, -.232f),
                        new Vector3(.17f, .27f, .028f), Timber);
                    if (smithy)
                    {
                        Part(model, "Дымоход", PrimitiveType.Cube, new Vector3(.215f, .70f, .19f),
                            new Vector3(.14f, .45f, .15f), Stone);
                        Part(model, "Уголь в горне", PrimitiveType.Cube, new Vector3(-.192f, .28f, -.235f),
                            new Vector3(.14f, .105f, .027f), new Color32(247, 126, 54, 255));
                    }
                    else
                    {
                        AddHeraldry(model, building.Faction, team, new Vector3(0, .50f, -.315f));
                        foreach (float x in new[] { -.25f, .25f })
                            Part(model, "Копьё у казармы", PrimitiveType.Cube, new Vector3(x, .35f, -.26f),
                                new Vector3(.026f, .49f, .035f), Steel).localRotation = Quaternion.Euler(0, 0, x > 0 ? 13 : -13);
                    }
                    break;
            }
        }

        private void AddHeraldry(Transform model, Faction faction, Color32 team, Vector3 center, float scale = 1)
        {
            Part(model, "Гербовое поле", PrimitiveType.Cube, center, new Vector3(.23f, .23f, .027f) * scale, team);
            Color32 trim = FactionTrim(faction);
            center.z -= .021f * scale;
            if (faction == Faction.Crosses)
            {
                foreach (float angle in new[] { -45f, 45f })
                    Part(model, "Крестик", PrimitiveType.Cube, center, new Vector3(.19f, .028f, .014f) * scale, trim)
                        .localRotation = Quaternion.Euler(0, 0, angle);
                return;
            }
            int sides = faction == Faction.Circles ? 12 : faction == Faction.Triangles ? 3 : 4;
            float start = faction == Faction.Squares ? Mathf.PI / 4 : Mathf.PI / 2;
            float radius = (faction == Faction.Squares ? .095f : .084f) * scale;
            for (int i = 0; i < sides; i++)
            {
                float a = start + i * 2 * Mathf.PI / sides;
                float b = start + (i + 1) * 2 * Mathf.PI / sides;
                var from = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * radius;
                var to = new Vector3(Mathf.Cos(b), Mathf.Sin(b), 0) * radius;
                Vector3 edge = to - from;
                Part(model, "Край знака", PrimitiveType.Cube, center + (from + to) * .5f,
                    new Vector3(edge.magnitude + .016f * scale, .022f * scale, .014f * scale), trim)
                    .localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(edge.y, edge.x) * Mathf.Rad2Deg);
            }
        }

        private void CreateWarrior(Warrior unit)
        {
            var model = new GameObject(unit.Kind.ToString()).transform;
            model.SetParent(root, false);
            models.Add(unit, model);
            Pickable(model, unit, new Vector3(.51f, .74f, .48f));
            Color32 team = Team(unit.Side);
            Part(model, "Подставка", PrimitiveType.Cylinder, new Vector3(0, .037f, 0),
                new Vector3(.59f, .037f, .59f), Dark);
            Part(model, "Цвет отряда", PrimitiveType.Cylinder, new Vector3(0, .073f, 0),
                new Vector3(.54f, .019f, .54f), team);
            bars.Add(unit, Part(model, "Здоровье", PrimitiveType.Cube, new Vector3(0, .04f, -.34f),
                new Vector3(.47f, .021f, .085f), team));
            var shieldGlow = Part(model, "Защита", PrimitiveType.Cylinder, new Vector3(0, .021f, 0),
                new Vector3(.68f, .014f, .68f), Gold);
            bonuses.Add(unit, shieldGlow.GetComponent<Renderer>());

            var body = new GameObject("Боец").transform;
            body.SetParent(model, false);
            if (unit.Side == Side.Scarlet) body.localRotation = Quaternion.Euler(0, 180, 0);
            foreach (float x in new[] { -.085f, .085f })
                Part(body, "Сапог", PrimitiveType.Cube, new Vector3(x, .18f, .01f),
                    new Vector3(.125f, .20f, .165f), Dark);
            Part(body, "Доспех", PrimitiveType.Cube, new Vector3(0, .38f, 0),
                new Vector3(.34f, .33f, .23f), team);
            Part(body, "Пояс", PrimitiveType.Cube, new Vector3(0, .275f, .01f),
                new Vector3(.35f, .07f, .24f), Dark);
            Part(body, "Лицо", PrimitiveType.Cube, new Vector3(0, .607f, .025f),
                new Vector3(.18f, .15f, .17f), new Color32(231, 183, 142, 255));
            Part(body, "Шлем", PrimitiveType.Cube, new Vector3(0, .692f, 0),
                new Vector3(.235f, .11f, .205f), FactionTrim(unit.Faction));
            AddHeraldry(model, unit.Faction, team, new Vector3(0, .416f, -.126f), .80f);

            if (unit.Kind == WarriorKind.Guard)
            {
                Part(body, "Щит", PrimitiveType.Cube, new Vector3(-.23f, .39f, .21f),
                    new Vector3(.22f, .36f, .07f), Steel);
                Part(body, "Герб", PrimitiveType.Cube, new Vector3(-.23f, .39f, .252f),
                    new Vector3(.12f, .25f, .017f), team);
                Part(body, "Меч", PrimitiveType.Cube, new Vector3(.21f, .47f, .14f),
                    new Vector3(.056f, .39f, .042f), Steel).localRotation = Quaternion.Euler(0, 0, -17);
            }
            else if (unit.Kind == WarriorKind.Spear)
            {
                Part(body, "Копьё", PrimitiveType.Cylinder, new Vector3(.23f, .57f, .10f),
                    new Vector3(.038f, .46f, .038f), new Color32(147, 103, 65, 255));
                Part(body, "Наконечник", PrimitiveType.Cube, new Vector3(.23f, 1.03f, .10f),
                    new Vector3(.087f, .15f, .055f), Steel);
            }
            else
            {
                var bow = Part(body, "Лук", PrimitiveType.Cube, new Vector3(.22f, .48f, .19f),
                    new Vector3(.06f, .29f, .045f), Gold);
                foreach (float y in new[] { -.12f, .12f })
                    Part(bow.parent, "Плечо лука", PrimitiveType.Cube, new Vector3(.185f, .48f + y, .19f),
                        new Vector3(.052f, .13f, .043f), Gold).localRotation = Quaternion.Euler(0, 0, y > 0 ? 40 : -40);
                Part(body, "Тетива", PrimitiveType.Cube, new Vector3(.15f, .48f, .19f),
                    new Vector3(.023f, .32f, .023f), Steel);
            }
        }

        private void Pickable(Transform model, BattlePiece piece, Vector3 size)
        {
            var collider = model.gameObject.AddComponent<BoxCollider>();
            collider.size = size;
            collider.center = Vector3.up * (size.y * .5f);
            piecePicks.Add(collider, piece);
        }

        private Transform Part(Transform parent, string name, PrimitiveType shape, Vector3 position, Vector3 size,
            Color32 color, bool pickable = false)
        {
            GameObject part = GameObject.CreatePrimitive(shape);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Paint(color);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            if (!pickable)
            {
                Collider collider = part.GetComponent<Collider>();
                collider.enabled = false;
                UnityEngine.Object.Destroy(collider);
            }
            return part.transform;
        }

        private Material Paint(Color32 color)
        {
            if (materials.TryGetValue(color, out Material material)) return material;
            material = new Material(Shader.Find("Standard")) { color = color };
            material.SetFloat("_Glossiness", .13f);
            materials.Add(color, material);
            return material;
        }

        public void Dispose()
        {
            ReleaseMapMeshes();
            foreach (Material material in materials.Values) UnityEngine.Object.Destroy(material);
        }

        private void ReleaseMapMeshes()
        {
            foreach (Mesh mesh in mapMeshes) UnityEngine.Object.Destroy(mesh);
            mapMeshes.Clear();
        }
    }
}
