using System;
using System.IO;
using TopologyStarter;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace TopologyStarterEditor
{
    public static class BuildStarter
    {
        public const string ScenePath = "Assets/Scenes/TopologyStarter.unity";
        public const string TacticsScenePath = "Assets/Scenes/Tactics.unity";
        private const string Visuals = "Assets/Visuals/";
        private static readonly Color Ink = ColorOf("#F6E8CD");
        private static readonly Color Muted = ColorOf("#C6B493");
        private static readonly Color Panel = ColorOf("#26231D");
        private static readonly Color Control = ColorOf("#41392C");
        private static readonly Color Accent = ColorOf("#E7B86B");
        private const string TriangleColor = "#C9A6FF";

        private static Font font;

        public static void Build()
        {
            Directory.CreateDirectory(Visuals + "Materials");
            Directory.CreateDirectory(Visuals + "Meshes");
            Directory.CreateDirectory(Visuals + "Prefabs");
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            PlayerSettings.productName = "Topology | Крестики-нолики";
            PlayerSettings.defaultScreenWidth = 1440;
            PlayerSettings.defaultScreenHeight = 900;

            var game = new GameObject("GameRoot");
            var boardRoot = new GameObject("BoardRoot", typeof(BoardPreview));
            boardRoot.transform.SetParent(game.transform, false);
            var board = boardRoot.GetComponent<BoardPreview>();
            CreateVisuals(board);

            var view = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener), typeof(BoardCamera));
            view.tag = "MainCamera";
            var camera = view.GetComponent<Camera>();
            camera.rect = new Rect(.29f, 0, .71f, 1);
            camera.fieldOfView = 37;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = ColorOf("#0A131E");
            camera.nearClipPlane = .05f;
            camera.farClipPlane = 140;
            camera.allowHDR = false;
            view.GetComponent<BoardCamera>().Frame(BoardShape.Cylinder, 8, 5);

            var lighting = new GameObject("Lighting");
            AddLight(lighting.transform, "Key", new Vector3(42, -28, 0), 1.14f, ColorOf("#DAF5FF"));
            AddLight(lighting.transform, "Fill", new Vector3(28, 145, 0), .86f, ColorOf("#81ADFF"));
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ColorOf("#778C9C");

            var canvasObject = new GameObject("Interface", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(StarterUI), typeof(MatchController));
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1440, 900);
            scaler.matchWidthOrHeight = .8f;
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            CreateInterface(canvasObject, board, view.GetComponent<BoardCamera>());

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(TacticsScenePath, true),
                new EditorBuildSettingsScene(ScenePath, true)
            };
            AssetDatabase.SaveAssets();
            Debug.Log("Topology starter scene saved.");
        }

        private static void CreateVisuals(BoardPreview board)
        {
            Material tile = MakeMaterial("Tile", "#357D86");
            Material highlighted = MakeMaterial("Highlight", "#F8CB6C");
            Material body = MakeMaterial("Surface", "#173D52");
            Material crossMaterial = MakeMaterial("Cross", "#FCC46E");
            Material ringMaterial = MakeMaterial("Ring", "#72EBCF");

            var cell = new GameObject("Cell", typeof(StarterCell));
            var tileObject = Primitive(PrimitiveType.Cube, "Tile", cell.transform, new Vector3(.9f, .9f, .14f), tile, true);
            var anchor = new GameObject("MarkAnchor");
            anchor.transform.SetParent(cell.transform, false);
            anchor.transform.localPosition = new Vector3(0, 0, .11f);
            cell.GetComponent<StarterCell>().ConfigureVisuals(anchor.transform, tileObject.GetComponent<MeshRenderer>(), highlighted);
            GameObject cellAsset = SavePrefab(cell);

            var cross = new GameObject("Cross");
            foreach (float angle in new[] { -45f, 45f })
            {
                var bar = Primitive(PrimitiveType.Cube, "Bar", cross.transform, new Vector3(.69f, .115f, .065f), crossMaterial, false);
                bar.transform.localRotation = Quaternion.Euler(0, 0, angle);
            }
            GameObject crossAsset = SavePrefab(cross);

            var ring = new GameObject("Ring");
            var ringMesh = MeshObject("Band", Parametric("Ring", 40, 12,
                (u, v) => TorusPoint(u, v, .255f, .053f)), ringMaterial, ring.transform);
            ringMesh.transform.localRotation = Quaternion.Euler(90, 0, 0);
            GameObject ringAsset = SavePrefab(ring);

            var cylinder = Primitive(PrimitiveType.Cylinder, "CylinderSurface", null, Vector3.one, body, false);
            var torus = MeshObject("TorusSurface", Parametric("Torus", 96, 40,
                (u, v) => TorusPoint(u, v, 1.94f, .73f)), body, null);
            var cone = MeshObject("ConeSurface", CreateConeMesh(), body, null);
            var infinite = Primitive(PrimitiveType.Cube, "InfiniteSurface", null, new Vector3(400, 400, .05f), body, false);
            infinite.transform.localPosition = new Vector3(0, 0, .13f);

            var fields = new SerializedObject(board);
            Assign(fields, "cellPrefab", cellAsset.GetComponent<StarterCell>());
            Assign(fields, "crossPrefab", crossAsset);
            Assign(fields, "ringPrefab", ringAsset);
            Assign(fields, "trianglePrefab", CreateTrianglePrefab());
            Assign(fields, "cylinderSurface", SavePrefab(cylinder));
            Assign(fields, "torusSurface", SavePrefab(torus));
            Assign(fields, "coneSurface", SavePrefab(cone));
            Assign(fields, "infiniteSurface", SavePrefab(infinite));
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static GameObject CreateTrianglePrefab()
        {
            Material material = MakeMaterial("Triangle", TriangleColor);
            var triangle = new GameObject("Triangle");
            var points = new[] { new Vector2(0, .30f), new Vector2(-.27f, -.24f), new Vector2(.27f, -.24f) };
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 start = points[i];
                Vector2 end = points[(i + 1) % points.Length];
                Vector2 edge = end - start;
                var bar = Primitive(PrimitiveType.Cube, "Side", triangle.transform,
                    new Vector3(edge.magnitude + .025f, .1f, .065f), material, false);
                bar.transform.localPosition = (start + end) * .5f;
                bar.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(edge.y, edge.x) * Mathf.Rad2Deg);
            }
            return SavePrefab(triangle);
        }

        private static Vector3 TorusPoint(float u, float v, float radius, float tube)
        {
            float a = 2 * Mathf.PI * u;
            float b = 2 * Mathf.PI * v;
            float ringRadius = radius + tube * Mathf.Cos(b);
            return new Vector3(ringRadius * Mathf.Sin(a), tube * Mathf.Sin(b), -ringRadius * Mathf.Cos(a));
        }

        internal static Mesh CreateConeMesh() => Parametric("Cone", 96, 12, (u, v) =>
        {
            float radius = 2.03f * (1 - v);
            float angle = 2 * Mathf.PI * u;
            return new Vector3(radius * Mathf.Sin(angle), Mathf.Lerp(-2.2f, 2.2f, v), -radius * Mathf.Cos(angle));
        });

        private static Mesh Parametric(string name, int columns, int rows, Func<float, float, Vector3> point)
        {
            // Wrap columns without duplicating vertices so lighting is smooth across the seam.
            bool pointed = name == "Cone";
            int apex = columns * rows;
            var vertices = new Vector3[apex + (pointed ? 1 : 0)];
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
                vertices[y * columns + x] = point((float)x / columns, (float)y / rows);
            if (pointed) vertices[apex] = point(0, 1);

            var triangles = new int[columns * (rows * 6 - (pointed ? 3 : 0))];
            int i = 0;
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
            {
                int nextX = (x + 1) % columns;
                int a = y * columns + x;
                int b = y * columns + nextX;
                if (pointed && y == rows - 1)
                {
                    triangles[i++] = a;
                    triangles[i++] = apex;
                    triangles[i++] = b;
                    continue;
                }
                int nextY = (y + 1) % rows;
                int c = nextY * columns + x;
                int d = nextY * columns + nextX;
                triangles[i++] = a; triangles[i++] = c; triangles[i++] = b;
                triangles[i++] = b; triangles[i++] = c; triangles[i++] = d;
            }

            var mesh = new Mesh { name = name, vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            string assetPath = Visuals + "Meshes/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(mesh);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, assetPath);
            return mesh;
        }

        private static GameObject MeshObject(string name, Mesh mesh, Material material, Transform parent)
        {
            var game = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            game.transform.SetParent(parent, false);
            game.GetComponent<MeshFilter>().sharedMesh = mesh;
            game.GetComponent<MeshRenderer>().sharedMaterial = material;
            return game;
        }

        private static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 scale, Material material, bool collider)
        {
            GameObject game = GameObject.CreatePrimitive(type);
            game.name = name;
            game.transform.SetParent(parent, false);
            game.transform.localScale = scale;
            game.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!collider) UnityEngine.Object.DestroyImmediate(game.GetComponent<Collider>());
            return game;
        }

        private static GameObject SavePrefab(GameObject source)
        {
            var saved = PrefabUtility.SaveAsPrefabAsset(source, Visuals + "Prefabs/" + source.name + ".prefab");
            UnityEngine.Object.DestroyImmediate(source);
            return saved;
        }

        private static Material MakeMaterial(string name, string color)
        {
            string path = Visuals + "Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Standard"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.color = ColorOf(color);
            material.SetFloat("_Glossiness", .23f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void AddLight(Transform parent, string name, Vector3 rotation, float intensity, Color color)
        {
            var game = new GameObject(name, typeof(Light));
            game.transform.SetParent(parent, false);
            game.transform.localRotation = Quaternion.Euler(rotation);
            var light = game.GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = intensity;
            light.color = color;
        }

        private static void CreateInterface(GameObject canvas, BoardPreview board, BoardCamera camera)
        {
            var fields = new SerializedObject(canvas.GetComponent<StarterUI>());
            var panel = Rect(canvas.transform, "Settings");
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = new Vector2(.29f, 1);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            Image(panel, Panel, true);

            var side = SidePanel(panel, "Controls");
            Assign(fields, "settingsPanel", side.gameObject);
            Label(side, "КРЕСТИКИ-НОЛИКИ", 12, 24, 16, Accent, FontStyle.Bold);
            Label(side, "Форма поля", 65, 22, 16, Muted);
            Assign(fields, "shapeButton", MakeButton(side, "Shape", "Цилиндр", 93, 45, 0, 1, Control, Ink, out Text shapeLabel, true));
            Assign(fields, "shapeLabel", shapeLabel);
            Label(side, "Режим", 158, 22, 16, Muted);
            Assign(fields, "modeButton", MakeButton(side, "Mode", "Два игрока", 186, 45, 0, 1, Control, Ink, out Text modeLabel, true));
            Assign(fields, "modeLabel", modeLabel);

            CreateParticipantSelector(side, fields);
            CreateDifficultySelector(side, fields);
            CreateRulesOptions(side, fields);
            var options = CreateBoardOptions(side, fields);
            Stepper(options, fields, "width", "Ширина", 314, "8");
            Stepper(options, fields, "height", "Высота", 374, "5");
            Stepper(options, fields, "line", "Сколько в ряд", 434, "3");

            Assign(fields, "startButton", MakeButton(options, "Start", "Начать игру", 514, 49, 0, 1, Accent, Panel, out _));
            Assign(fields, "previewStatus", Label(options, "Предпросмотр поля", 601, 30, 19, Ink, FontStyle.Bold));
            var hint = Label(options, "Левый и правый края соединены.", 642, 62, 16, Muted);
            hint.alignment = TextAnchor.UpperLeft;
            hint.horizontalOverflow = HorizontalWrapMode.Wrap;
            Assign(fields, "hintLabel", hint);

            CreateMatchPanel(panel, fields);

            var footer = Rect(canvas.transform, "Camera controls");
            footer.anchorMin = new Vector2(.29f, 0);
            footer.anchorMax = new Vector2(1, 0);
            footer.offsetMin = new Vector2(18, 15);
            footer.offsetMax = new Vector2(-18, 51);
            var cameraHint = AddText(footer, "ЛКМ — ход  ·  ПКМ — вращать  ·  СКМ — перемещать  ·  Колесо — масштаб", 15, Ink);
            cameraHint.alignment = TextAnchor.MiddleCenter;
            Assign(fields, "cameraHint", cameraHint);
            Assign(fields, "resultPopup", CreateResultPopup(canvas.transform));
            CreateAchievements(canvas.transform, side);
            CreateTacticsButton(canvas.transform, fields);

            Assign(fields, "board", board);
            Assign(fields, "boardCamera", camera);
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void CreateTacticsButton(Transform canvas, SerializedObject fields)
        {
            var tab = Rect(canvas, "Strategy entry");
            tab.anchorMin = tab.anchorMax = Vector2.one;
            tab.pivot = Vector2.one;
            tab.anchoredPosition = new Vector2(-24, -23);
            tab.sizeDelta = new Vector2(198, 50);
            Button button = MakeButton(tab, "Open tactics", "Тактика", 0, 50, 0, 1, Accent, Panel, out _, true);
            Assign(fields, "tacticsButton", button);
        }

        internal static void CreateParticipantSelector(Transform settings, SerializedObject fields)
        {
            RectTransform row = At(settings, "ParticipantCount", 249, 46);
            AddText(At(row, "Label", 0, 46, 0, .53f), "Игроков", 16, Ink);
            var button = MakeButton(row, "Count", "2", 0, 46, .55f, 1f, Control, Ink, out Text value, true);
            Assign(fields, "participantButton", button);
            Assign(fields, "participantLabel", value);
        }

        internal static void CreateDifficultySelector(Transform settings, SerializedObject fields)
        {
            RectTransform row = At(settings, "Difficulty", 308, 46);
            AddText(At(row, "Label", 0, 46, 0, .45f), "Сложность", 16, Ink);
            var button = MakeButton(row, "Level", "Средняя", 0, 46, .45f, 1f, Control, Ink, out Text value, true);
            Assign(fields, "difficultyRow", row);
            Assign(fields, "difficultyButton", button);
            Assign(fields, "difficultyLabel", value);
            row.gameObject.SetActive(false);
        }

        internal static RectTransform CreateBoardOptions(Transform settings, SerializedObject fields)
        {
            var options = Rect(settings, "BoardOptions");
            options.anchorMin = Vector2.zero;
            options.anchorMax = Vector2.one;
            options.offsetMin = options.offsetMax = Vector2.zero;
            options.anchoredPosition = Vector2.down * 54;
            Assign(fields, "boardOptions", options);
            return options;
        }

        internal static void CreateRulesOptions(Transform settings, SerializedObject fields)
        {
            var options = Rect(settings, "RulesOptions");
            options.anchorMin = Vector2.zero;
            options.anchorMax = Vector2.one;
            options.offsetMin = options.offsetMax = Vector2.zero;
            Assign(fields, "rulesOptions", options);

            RectTransform row = At(options, "Rules", 308, 46);
            AddText(At(row, "Label", 0, 46, 0, .45f), "Правила", 16, Ink);
            var button = MakeButton(row, "Value", "Обычные", 0, 46, .45f, 1f, Control, Ink, out Text value, true);
            Assign(fields, "rulesButton", button);
            Assign(fields, "rulesLabel", value);
            Stepper(options, fields, "lifetime", "Срок знака", 362, "3");
            options.Find("lifetime").gameObject.SetActive(false);
        }

        private static void CreateMatchPanel(Transform panel, SerializedObject fields)
        {
            var match = SidePanel(panel, "Match");
            Assign(fields, "matchPanel", match.gameObject);
            Label(match, "КРЕСТИКИ-НОЛИКИ", 12, 24, 16, Accent, FontStyle.Bold);
            var details = Label(match, "Цилиндр · 8 × 5\nЦель: 3 в ряд", 61, 80, 17, Muted);
            Assign(fields, "matchDetails", details);
            Assign(fields, "matchStatus", Label(match, "Ход: X", 154, 56, 34, Ink, FontStyle.Bold));
            CreateResultDetails(match, fields);

            var cross = PlayerCard(match, "CrossPlayer", "X", "Игрок 1", 235, ColorOf("#FCC46E"), out _);
            var ring = PlayerCard(match, "RingPlayer", "O", "Игрок 2", 325, Accent, out Text opponent);
            Assign(fields, "crossActive", cross);
            Assign(fields, "ringActive", ring);
            Assign(fields, "opponentName", opponent);
            CreateThirdPlayerCard(match, fields);

            Assign(fields, "resetButton", MakeButton(match, "Reset", "Заново", 458, 49, 0, 1, Accent, Panel, out _));
            Assign(fields, "settingsButton", MakeButton(match, "Back", "К настройкам", 519, 45, 0, 1, Control, Ink, out _));
            CreateCubeControls(panel.parent, match);
            match.gameObject.SetActive(false);
        }

        internal static void CreateCubeControls(Transform canvas, Transform match)
        {
            var controls = canvas.GetComponent<CubeControls>();
            if (controls == null) controls = canvas.gameObject.AddComponent<CubeControls>();

            var panel = Rect(match, "Cube controls");
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = Vector2.one;
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            Label(panel, "Поворот грани на 90°", 578, 22, 16, Muted);
            var face = MakeButton(panel, "Select face", "Передняя", 607, 38, 0, 1, Control, Ink, out Text faceLabel, true);
            var left = MakeButton(panel, "Counterclockwise", "Против часовой", 654, 39, 0, .48f, Control, Ink, out Text leftLabel);
            var right = MakeButton(panel, "Clockwise", "По часовой", 654, 39, .52f, 1, Control, Ink, out Text rightLabel);
            leftLabel.fontSize = rightLabel.fontSize = 17;
            var hint = Label(panel, "Один поворот перед знаком", 702, 24, 15, Muted);

            var fields = new SerializedObject(controls);
            Assign(fields, "panel", panel);
            Assign(fields, "nextFace", face);
            Assign(fields, "faceLabel", faceLabel);
            Assign(fields, "clockwise", right);
            Assign(fields, "counterclockwise", left);
            Assign(fields, "hint", hint);
            fields.ApplyModifiedPropertiesWithoutUndo();
            panel.gameObject.SetActive(false);
        }

        internal static void CreateThirdPlayerCard(Transform match, SerializedObject fields)
        {
            var triangle = PlayerCard(match, "TrianglePlayer", "△", "Игрок 3", 415,
                ColorOf(TriangleColor), out Text player);
            Assign(fields, "triangleActive", triangle);
            Assign(fields, "thirdPlayerName", player);
            triangle.gameObject.SetActive(false);
        }

        internal static void CreateResultDetails(Transform match, SerializedObject fields)
        {
            var details = AddText(At(match, "ResultDetails", 205, 24), "", 17, Muted);
            Assign(fields, "resultDetails", details);
            details.gameObject.SetActive(false);
        }

        internal static ResultPopup CreateResultPopup(Transform canvas)
        {
            RectTransform overlay = Backdrop(canvas, "Match result");

            RectTransform card = Rect(overlay, "Dialog");
            card.anchorMin = card.anchorMax = new Vector2(.5f, .5f);
            card.anchoredPosition = Vector2.zero;
            card.sizeDelta = new Vector2(412, 200);
            Image(card, ColorOf("#172836"), false);
            var outline = card.gameObject.AddComponent<Outline>();
            outline.effectColor = ColorOf("#385366");
            outline.effectDistance = new Vector2(1, -1);

            Text title = AddText(At(card, "Title", 35, 48, .07f, .93f), "", 38, Ink, FontStyle.Bold);
            title.alignment = TextAnchor.MiddleCenter;
            Text details = AddText(At(card, "Description", 84, 31, .06f, .94f), "", 17, Muted);
            details.alignment = TextAnchor.MiddleCenter;
            Button close = MakeButton(card, "Close", "×", 12, 34, .88f, .96f, Control, Ink, out Text closeLabel);
            closeLabel.fontSize = 25;
            Button restart = MakeButton(card, "Restart", "Заново", 132, 45, .26f, .74f, Accent, Panel, out _);
            close.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = restart };
            restart.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = close };

            var popup = overlay.gameObject.AddComponent<ResultPopup>();
            var fields = new SerializedObject(popup);
            Assign(fields, "title", title);
            Assign(fields, "details", details);
            Assign(fields, "closeButton", close);
            Assign(fields, "restartButton", restart);
            fields.ApplyModifiedPropertiesWithoutUndo();
            overlay.gameObject.SetActive(false);
            return popup;
        }

        internal static void CreateAchievements(Transform canvas, Transform settings)
        {
            var view = canvas.GetComponent<AchievementView>();
            if (view == null) view = canvas.gameObject.AddComponent<AchievementView>();
            var fields = new SerializedObject(view);

            Button open = MakeButton(settings, "Achievements", "Достижения", 6, 34, .60f, 1, Control, Ink, out Text openLabel);
            openLabel.fontSize = 15;
            RectTransform overlay = Backdrop(canvas, "Achievements gallery");
            RectTransform panel = Rect(overlay, "Gallery");
            panel.anchorMin = panel.anchorMax = new Vector2(.5f, .5f);
            panel.sizeDelta = new Vector2(936, 443);
            Image(panel, Panel, false);

            AddText(At(panel, "Title", 19, 39, .037f, .85f), "Достижения", 30, Ink, FontStyle.Bold);
            AddText(At(panel, "Mode", 62, 24, .037f, .96f), "Получаются в игре против одного или двух ботов.", 16, Muted);
            Button close = MakeButton(panel, "Close", "×", 16, 34, .919f, .96f, Control, Ink, out Text closeLabel);
            closeLabel.fontSize = 24;
            close.navigation = new Navigation { mode = Navigation.Mode.None };

            var labels = fields.FindProperty("progressLabels");
            labels.arraySize = AchievementProgress.All.Count;
            var icons = fields.FindProperty("icons");
            icons.arraySize = labels.arraySize;
            for (int i = 0; i < labels.arraySize; i++)
            {
                AchievementDefinition achievement = AchievementProgress.All[i];
                float left = i % 2 == 0 ? .037f : .512f;
                var card = At(panel, achievement.Id.ToString(), 100 + 108 * (i / 2), 99, left, left + .451f);
                Image(card, Control, false);
                var icon = AddAchievementIcon(card, 64);
                icon.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Visuals}Achievements/{achievement.Id}.png");
                icons.GetArrayElementAtIndex(i).objectReferenceValue = icon;

                AddText(At(card, "Name", 8, 24, .20f, .96f), achievement.Name, 19, Ink, FontStyle.Bold);
                bool illustrated = achievement.Id == AchievementId.Crosses || achievement.Id == AchievementId.Letters;
                var description = AddText(At(card, "Description", 34, 39, .20f, illustrated ? .67f : .96f),
                    achievement.Description, 14, Muted);
                description.alignment = TextAnchor.UpperLeft;
                if (achievement.Id == AchievementId.Crosses)
                {
                    var pattern = AddText(At(card, "Cross pattern", 10, 73, .74f, .96f), "X\nXXX\nX\nX", 14, Ink);
                    pattern.alignment = TextAnchor.MiddleCenter;
                }
                else if (achievement.Id == AchievementId.Letters)
                {
                    var v = AddText(At(card, "V pattern", 17, 58, .69f, .83f), "X     X\nX X\nX", 14, Ink);
                    var z = AddText(At(card, "Z pattern", 17, 58, .84f, .96f), "XXX\nX\nXXX", 14, Ink);
                    v.alignment = z.alignment = TextAnchor.MiddleCenter;
                }
                var progress = AddText(At(card, "Progress", 75, 20, .20f, .96f), "", 15, Accent, FontStyle.Bold);
                labels.GetArrayElementAtIndex(i).objectReferenceValue = progress;
            }

            RectTransform toast = Rect(canvas, "Achievement unlocked");
            toast.anchorMin = toast.anchorMax = Vector2.one;
            toast.pivot = Vector2.one;
            toast.anchoredPosition = new Vector2(-22, -22);
            toast.sizeDelta = new Vector2(320, 70);
            Image(toast, Panel, false);
            var toastIcon = AddAchievementIcon(toast, 52);
            AddText(At(toast, "Title", 8, 21, .25f, .95f), "Достижение получено", 15, Accent, FontStyle.Bold);
            var toastName = AddText(At(toast, "Name", 30, 30, .25f, .95f), "", 20, Ink, FontStyle.Bold);

            Assign(fields, "openButton", open);
            Assign(fields, "closeButton", close);
            Assign(fields, "gallery", overlay.gameObject);
            Assign(fields, "toast", toast.gameObject);
            Assign(fields, "toastName", toastName);
            Assign(fields, "toastIcon", toastIcon);
            fields.ApplyModifiedPropertiesWithoutUndo();
            overlay.gameObject.SetActive(false);
            toast.gameObject.SetActive(false);
        }

        private static Image AddAchievementIcon(Transform parent, float size)
        {
            RectTransform rect = Rect(parent, "Icon");
            rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
            rect.pivot = new Vector2(0, .5f);
            rect.anchoredPosition = new Vector2(12, 0);
            rect.sizeDelta = new Vector2(size, size);
            var icon = Image(rect, Color.white, false);
            icon.preserveAspect = true;
            return icon;
        }

        private static RectTransform Backdrop(Transform canvas, string name)
        {
            RectTransform overlay = Rect(canvas, name);
            overlay.anchorMin = Vector2.zero;
            overlay.anchorMax = Vector2.one;
            overlay.offsetMin = overlay.offsetMax = Vector2.zero;
            Image(overlay, new Color(.015f, .035f, .05f, .7f), true);
            return overlay;
        }

        private static Outline PlayerCard(Transform parent, string name, string mark, string player,
            float top, Color markColor, out Text playerLabel)
        {
            var card = At(parent, name, top, 72, .015f, .985f);
            Image(card, Control, false);
            var outline = card.gameObject.AddComponent<Outline>();
            outline.effectColor = markColor;
            outline.effectDistance = new Vector2(2, -2);
            outline.useGraphicAlpha = false;
            outline.enabled = false;
            var markRect = At(card, "Mark", 0, 72, .055f, .22f);
            AddText(markRect, mark, 35, markColor, FontStyle.Bold);
            playerLabel = AddText(At(card, "Player", 0, 72, .27f, .97f), player, 20, Ink, FontStyle.Bold);
            return outline;
        }

        private static RectTransform SidePanel(Transform panel, string name)
        {
            var side = Rect(panel, name);
            side.anchorMin = new Vector2(0, 1);
            side.anchorMax = new Vector2(1, 1);
            side.offsetMin = new Vector2(25, -750);
            side.offsetMax = new Vector2(-25, -29);
            return side;
        }

        private static void Stepper(Transform side, SerializedObject fields, string key, string name, float top, string number)
        {
            RectTransform row = At(side, key, top, 46);
            if (key != "line") Assign(fields, key + "Row", row.gameObject);
            var nameText = AddText(At(row, "Label", 0, 46, 0, .53f), name, 16, Ink);
            nameText.horizontalOverflow = HorizontalWrapMode.Overflow;
            Assign(fields, key + "Minus", MakeButton(row, "Minus", "−", 0, 46, .55f, .68f, Control, Ink, out _));
            var value = AddText(At(row, "Value", 0, 46, .68f, .87f), number, 18, Ink, FontStyle.Bold);
            value.alignment = TextAnchor.MiddleCenter;
            Assign(fields, key + "Label", value);
            Assign(fields, key + "Plus", MakeButton(row, "Plus", "+", 0, 46, .87f, 1, Control, Ink, out _));
        }

        private static Button MakeButton(Transform parent, string name, string caption, float top, float height,
            float left, float right, Color background, Color foreground, out Text label, bool arrow = false)
        {
            var rect = At(parent, name, top, height, left, right);
            var image = Image(rect, background, true);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var buttonColors = button.colors;
            buttonColors.highlightedColor = ColorOf("#E1F7FF");
            buttonColors.pressedColor = ColorOf("#B1CCD8");
            button.colors = buttonColors;
            var textRect = Rect(rect, "Label");
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = arrow ? new Vector2(13, 0) : Vector2.zero;
            textRect.offsetMax = arrow ? new Vector2(-28, 0) : Vector2.zero;
            label = AddText(textRect, caption, 19, foreground, FontStyle.Bold);
            label.alignment = arrow ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            if (arrow)
            {
                var chevron = AddText(At(rect, "Next", 0, height, .89f, 1), "›", 23, Accent);
                chevron.alignment = TextAnchor.MiddleCenter;
            }
            return button;
        }

        private static Text Label(Transform parent, string value, float top, float height, int size, Color color,
            FontStyle style = FontStyle.Normal) => AddText(At(parent, value, top, height), value, size, color, style);

        private static Text AddText(RectTransform rect, string value, int size, Color color, FontStyle style = FontStyle.Normal)
        {
            font ??= Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.text = value;
            text.alignment = TextAnchor.MiddleLeft;
            text.raycastTarget = false;
            return text;
        }

        private static Image Image(RectTransform rect, Color color, bool raycast)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        private static RectTransform At(Transform parent, string name, float top, float height, float left = 0, float right = 1)
        {
            var rect = Rect(parent, name);
            rect.anchorMin = new Vector2(left, 1);
            rect.anchorMax = new Vector2(right, 1);
            rect.offsetMin = new Vector2(0, -top - height);
            rect.offsetMax = new Vector2(0, -top);
            return rect;
        }

        private static RectTransform Rect(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Assign(SerializedObject fields, string name, UnityEngine.Object value)
            => fields.FindProperty(name).objectReferenceValue = value;

        private static Color ColorOf(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color color);
            return color;
        }
    }
}
