using System;
using System.Collections.Generic;
using TopologyStarter;
using UnityEngine;
using UnityEngine.UI;

namespace TicTacPlus.Tactics
{
    internal sealed class TacticsHud
    {
        private static readonly Color32 Ink = new Color32(246, 232, 205, 255);
        private static readonly Color32 Muted = new Color32(198, 180, 147, 255);
        private static readonly Color32 Panel = new Color32(38, 35, 29, 255);
        private static readonly Color32 Control = new Color32(65, 57, 44, 255);
        private static readonly Color32 ActiveControl = new Color32(113, 87, 47, 255);
        private static readonly Color32 Gold = new Color32(231, 184, 107, 255);
        private readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        private readonly GameObject palette, result;
        private readonly Button mode, opponent, guard, confirm;
        private readonly Button[] factions = new Button[Battle.FactionCount];
        private readonly Button[] tabs = new Button[3];
        private readonly BoardShape[] shapes = { BoardShape.Plane, BoardShape.Cylinder, BoardShape.Torus, BoardShape.Cone };
        private readonly Button[] maps = new Button[4];
        private readonly Button[] choices = new Button[4];
        private readonly Text[] choiceNames = new Text[4];
        private readonly Text[] choiceNotes = new Text[4];
        private readonly Text modeLabel, matchup, opponentLabel, headline, turn, treasury, factionNote, tabArmy,
            paletteTitle, selectedName, selectedInfo, unitActions, orderRules, mapInfo, confirmLabel, guidance, objective, key, resultTitle, resultDetail;
        private CommandTab currentTab;
        private bool resultDismissed;

        public TacticsHud(Transform root, Action classic, Action toggleMode, Action<Faction> chooseFaction, Action changeOpponent,
            Action<BoardShape> chooseMap, Action<CommandTab> chooseTab, Action<WarriorKind> chooseWarrior, Action<BuildingKind> chooseBuilding,
            Action end, Action hold, Action restart)
        {
            var canvas = new GameObject("Экран тактики", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.transform.SetParent(root, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1440, 900);
            scaler.matchWidthOrHeight = 1;

            var rail = Rect(canvas.transform, "Панель");
            rail.anchorMin = Vector2.zero;
            rail.anchorMax = new Vector2(Battlefield.RailWidth, 1);
            rail.offsetMin = rail.offsetMax = Vector2.zero;
            Background(rail, Panel);
            var content = Layer(rail, "Команды");
            content.offsetMin = new Vector2(22, 0);
            content.offsetMax = new Vector2(-22, 0);
            headline = Text(Row(content, "Этап", 93, 39), "", 28, Ink, true);
            turn = Text(Row(content, "Ход", 135, 23), "", 16, Muted);
            treasury = Text(Row(content, "Казна", 161, 29), "", 17, Gold, true);
            for (int i = 0; i < factions.Length; i++)
            {
                Faction choice = (Faction)i;
                factions[i] = Button(content, FactionGlyph(choice), 203, 38, i * .255f, i * .255f + .235f,
                    Control, Ink, () => chooseFaction(choice), out Text glyph);
                glyph.fontSize = 23;
            }
            matchup = Text(Row(content, "Фракция противника", 203, 38), "", 17, Ink, true);
            factionNote = Text(Row(content, "Преимущество фракции", 244, 36), "", 15, Muted);
            factionNote.alignment = TextAnchor.UpperLeft;

            tabs[0] = Button(content, "Войска", 285, 35, 0, .318f, Control, Ink, () => chooseTab(CommandTab.Army), out tabArmy);
            tabs[1] = Button(content, "Здания", 285, 35, .341f, .659f, Control, Ink, () => chooseTab(CommandTab.Buildings), out _);
            tabs[2] = Button(content, "Наём", 285, 35, .682f, 1, Control, Ink, () => chooseTab(CommandTab.Recruitment), out _);

            var palettePanel = Layer(content, "Варианты");
            palette = palettePanel.gameObject;
            paletteTitle = Text(Row(palettePanel, "Инструкция", 329, 34), "", 15, Muted);
            for (int i = 0; i < choices.Length; i++)
            {
                int index = i;
                choices[i] = Button(palettePanel, "Вариант", 368 + i * 55, 49, 0, 1, Control, Ink, () =>
                {
                    if (currentTab == CommandTab.Buildings) chooseBuilding((BuildingKind)(index + 1));
                    else chooseWarrior((WarriorKind)index);
                }, out Text name);
                choiceNames[i] = name;
                var nameRect = name.rectTransform;
                nameRect.anchorMin = new Vector2(.045f, .43f);
                nameRect.anchorMax = new Vector2(.955f, .94f);
                name.alignment = TextAnchor.MiddleLeft;
                choiceNotes[i] = Text(Row(choices[i].transform, "Описание", 25, 19, .045f, .955f), "", 14, Muted);
            }

            var card = Row(content, "Выбранный объект", 593, 108);
            Background(card, Control);
            selectedName = Text(Row(card, "Название объекта", 6, 25, .045f, .955f), "", 17, Ink, true);
            selectedInfo = Text(Row(card, "Свойства объекта", 34, 54, .045f, .955f), "", 15, Muted);
            selectedInfo.alignment = TextAnchor.UpperLeft;
            unitActions = Text(Row(card, "Действия бойца", 86, 20, .045f, .955f), "", 13, Gold, true);
            guard = Button(content, "Укрепиться · 1 приказ", 705, 33, 0, 1, Control, Ink, hold, out _);
            orderRules = Text(Row(content, "Расход приказов", 704, 40), "", 14, Muted);
            confirm = Button(content, "Готов к бою", 747, 43, 0, 1, Gold, Panel, end, out confirmLabel);
            guidance = Text(Row(content, "Подсказка", 801, 49), "", 15, Muted);
            guidance.alignment = TextAnchor.UpperLeft;

            var top = Row(canvas.transform, "Навигация", 0, 76);
            Background(top, Panel);
            Background(Row(top, "Латунная кромка", 73, 2), new Color32(133, 100, 54, 255));
            Button(top, "К классике", 18, 40, .017f, .143f, Control, Ink, classic, out _);
            Text(Row(top, "Название", 15, 44, .160f, .50f), "ТАКТИКА   ·   ОСАДА КРЕПОСТИ", 22, Gold, true);
            opponent = Button(top, "Фракция бота", 18, 40, .506f, .695f, Control, Ink, changeOpponent, out opponentLabel);
            mode = Button(top, "Против бота", 18, 40, .711f, .830f, Control, Ink, toggleMode, out modeLabel);
            Button(top, "Новая партия", 18, 40, .846f, .98f, Control, Ink, restart, out _);

            var mapRail = Row(canvas.transform, "Поверхность карты", 76, 49, Battlefield.RailWidth, 1);
            Background(mapRail, Panel);
            var mapContent = Layer(mapRail, "Выбор карты");
            mapContent.offsetMin = new Vector2(12, 0);
            mapContent.offsetMax = new Vector2(-12, 0);
            string[] mapNames = { "Плоскость", "Цилиндр", "Тор", "Конус" };
            for (int i = 0; i < maps.Length; i++)
            {
                BoardShape shape = shapes[i];
                maps[i] = Button(mapContent, mapNames[i], 6, 34, i * .171f, i * .171f + .159f,
                    Control, Ink, () => chooseMap(shape), out _);
            }
            mapInfo = Text(Row(mapContent, "Размер карты", 4, 39, .695f, 1), "", 14, Muted);
            mapInfo.alignment = TextAnchor.MiddleRight;

            var footer = Rect(canvas.transform, "Управление");
            footer.anchorMin = new Vector2(Battlefield.RailWidth, 0);
            footer.anchorMax = new Vector2(1, 0);
            footer.offsetMin = new Vector2(18, 5);
            footer.offsetMax = new Vector2(-18, 50);
            objective = Text(Row(footer, "Цель", 0, 23), "", 16, Gold, true);
            objective.alignment = TextAnchor.MiddleCenter;
            key = Text(Row(footer, "Управление", 23, 21), "", 13, Ink);
            key.alignment = TextAnchor.MiddleCenter;

            var overlay = Layer(canvas.transform, "Итог битвы");
            result = overlay.gameObject;
            Background(overlay, new Color(.035f, .026f, .018f, .73f));
            var resultCard = Rect(overlay, "Карточка итога");
            resultCard.anchorMin = resultCard.anchorMax = new Vector2(.5f, .5f);
            resultCard.sizeDelta = new Vector2(446, 211);
            Background(resultCard, Panel);
            Background(Row(resultCard, "Латунная кромка", 0, 3), Gold);
            resultTitle = Text(Row(resultCard, "Исход", 24, 54, .06f, .94f), "", 33, Gold, true);
            resultTitle.alignment = TextAnchor.MiddleCenter;
            resultDetail = Text(Row(resultCard, "Причина", 87, 43, .06f, .94f), "", 17, Muted);
            resultDetail.alignment = TextAnchor.MiddleCenter;
            Button(resultCard, "×", 13, 32, .88f, .96f, Control, Ink, () =>
            {
                resultDismissed = true;
                result.SetActive(false);
            }, out _);
            Button(resultCard, "Заново", 145, 44, .20f, .80f, Gold, Panel, restart, out _);
        }

        public void Show(Battle model, BattlePiece selected, CommandTab tab, bool placing, WarriorKind warriorChoice,
            BuildingKind buildingChoice, bool versusBot, bool busy, string message)
        {
            currentTab = tab;
            bool botTurn = model.Started && versusBot && model.Active == Side.Scarlet && model.Winner == Side.None;
            bool human = !busy && !botTurn && model.Winner == Side.None;
            bool factionSelect = !model.Started && human;
            modeLabel.text = versusBot ? "Против бота" : "Два игрока";
            mode.interactable = factionSelect && model.Active == Side.Azure;
            opponent.gameObject.SetActive(mode.interactable && versusBot);
            Faction botFaction = model.FactionOf(Side.Scarlet);
            opponentLabel.text = $"Бот · {FactionGlyph(botFaction)} {FactionName(botFaction)}  ›";
            Faction activeFaction = model.FactionOf(model.Active);
            Faction rival = model.FactionOf(Battle.Other(model.Active));
            for (int i = 0; i < factions.Length; i++)
            {
                Button option = factions[i];
                option.gameObject.SetActive(!model.Started);
                option.interactable = factionSelect && (model.Active == Side.Azure || (Faction)i != rival);
                SetActiveColor(option, (Faction)i == activeFaction);
            }
            matchup.gameObject.SetActive(model.Started);
            matchup.text = $"Соперник · {FactionGlyph(rival)} {FactionName(rival)}";
            factionNote.text = $"{FactionName(activeFaction)}. {FactionBonus(activeFaction)}";
            headline.text = model.Started ? $"Ход {FactionName(activeFaction, true)}" : "Расстановка";
            turn.text = model.Started ? $"Раунд {model.Round}  ·  Осталось приказов {model.Orders} из {Battle.OrdersPerTurn}"
                : $"{(model.Active == Side.Azure ? "Бирюзовые" : "Алые")}   ·   Воинов {model.ArmySize(model.Active)}/{3 * Battle.StartingPerKind}";
            treasury.text = $"Золото {model.Gold(model.Active)}   ·   +{model.Income(model.Active)} за ход";
            objective.text = model.Claim == Side.None ? "Цель — разрушить крепость врага. Знамя даёт +1 золото за ход."
                : $"Цель — разрушить крепость врага. Знамя у {FactionName(model.FactionOf(model.Claim), true)}.";
            key.text = (model.Started ? "ЛКМ — ход или атака   ·   " : "ЛКМ — расставить   ·   ПКМ — убрать   ·   ") +
                "СКМ — вращать   ·   Колесо — масштаб   ·   Esc — снять выбор";
            for (int i = 0; i < maps.Length; i++)
            {
                maps[i].interactable = human && model.CanChangeMap;
                SetActiveColor(maps[i], shapes[i] == model.Shape);
            }
            string boundary = model.Shape switch
            {
                BoardShape.Torus => "Замкнуты обе оси",
                BoardShape.Cylinder or BoardShape.Cone => "Замкнуты боковые края",
                _ => "Открытые края"
            };
            mapInfo.text = $"{Battle.Width} × {Battle.Height}  ·  {boundary}" +
                (!model.Started && !model.CanChangeMap ? "\nКарту выбирают до расстановки" : "");

            tabArmy.text = model.Started ? "Приказы" : "Войска";
            tabs[2].gameObject.SetActive(model.Started);
            SetSpan(tabs[0], 0, model.Started ? .318f : .486f);
            SetSpan(tabs[1], model.Started ? .341f : .514f, model.Started ? .659f : 1);
            for (int i = 0; i < tabs.Length; i++)
            {
                tabs[i].interactable = human;
                SetActiveColor(tabs[i], i == (int)tab);
            }

            bool buildings = tab == CommandTab.Buildings;
            bool hiring = tab == CommandTab.Recruitment;
            palette.SetActive(!model.Started || buildings || hiring);
            paletteTitle.text = buildings ? "Выберите здание и свободную клетку." : hiring
                ? (model.FindBuilding(model.Active, BuildingKind.Barracks) == null ? "Для найма нужна казарма." : $"Выберите воина. В отряде {model.ArmySize(model.Active)}/{Battle.ArmyLimit}.")
                : "Выберите воина и клетку на своей стороне.";
            for (int i = 0; i < choices.Length; i++)
            {
                Button choice = choices[i];
                choice.gameObject.SetActive(buildings || i < 3);
                if (buildings)
                {
                    BuildingKind kind = (BuildingKind)(i + 1);
                    bool owned = model.FindBuilding(model.Active, kind) != null;
                    string buildCost = owned ? "построено" : Battle.BuildCost(kind) + " зол." + (model.Started ? " + 1 приказ" : "");
                    choiceNames[i].text = $"{BuildingName(kind)}   ·   {buildCost}";
                    choiceNotes[i].text = BuildingEffect(kind);
                    choice.interactable = human && model.CanChooseBuilding(kind);
                    SetActiveColor(choice, placing && kind == buildingChoice);
                }
                else if (i < 3)
                {
                    WarriorKind kind = (WarriorKind)i;
                    choiceNames[i].text = $"{KindName(kind)}   ·   {(hiring ? Battle.RecruitCost(kind) + " зол. + 1 приказ" : "осталось " + model.Reserve(kind))}";
                    choiceNotes[i].text = kind switch
                    {
                        WarriorKind.Guard => "Прикрывает соседа в стене щитов",
                        WarriorKind.Spear => "Бьёт на две клетки, в том числе по диагонали",
                        _ => "Дальше стреляет в рассыпном строю"
                    };
                    choice.interactable = human && (hiring ? model.CanChooseRecruit(kind) : model.Reserve(kind) > 0);
                    SetActiveColor(choice, placing && kind == warriorChoice);
                }
            }

            unitActions.text = "";
            if (selected is Warrior unit)
            {
                selectedName.text = KindName(unit.Kind);
                selectedInfo.text = WarriorStats(model, unit);
                if (model.Started && unit.Side == model.Active)
                    unitActions.text = unit.AwaitingOrders ? "Новобранец действует со следующего хода"
                        : $"Перемещение {(unit.Moved ? 0 : 1)}/1   ·   Атака или укрепление {(unit.Acted ? 0 : 1)}/1";
            }
            else if (selected is Building structure)
            {
                selectedName.text = BuildingName(structure.Kind);
                selectedInfo.text = $"Прочность {structure.Health}/{structure.MaxHealth}\n{BuildingEffect(structure.Kind)}";
            }
            else
            {
                selectedName.text = model.Started ? "Построения" : "Бонусы за расстановку";
                selectedInfo.text = "Стена щитов  +1 защита\nКлин  +1 урон переднему бойцу\nРассыпной строй  +1 дальность лучнику";
            }
            var card = (RectTransform)selectedName.transform.parent;
            bool showOrders = model.Started && tab == CommandTab.Army;
            float cardTop = showOrders ? 345 : 593;
            card.anchoredPosition = new Vector2(0, -cardTop - 54);
            guard.gameObject.SetActive(showOrders);
            SetTop(guard, cardTop + 116, 33);
            guard.interactable = human && selected is Warrior warrior && model.CanOrder(warrior) && !warrior.Acted;
            orderRules.gameObject.SetActive(model.Started);
            orderRules.text = "Движение, атака, укрепление, строительство\nи наём тратят по 1 приказу из общего запаса.";
            orderRules.rectTransform.anchoredPosition = new Vector2(0, -(showOrders ? 603 : 704) - 20);
            confirm.interactable = human && (model.Started || model.ArmySize(model.Active) > 0);
            bool handoff = model.Active == Side.Azure && !versusBot;
            confirmLabel.text = model.Started ? (model.Orders > 0 ? "Завершить ход" : "Завершить ход · 0 приказов")
                : handoff ? "Передать расстановку" : "Начать бой";
            SetTop(confirm, showOrders ? 504 : 747, 43);
            RectTransform guide = guidance.rectTransform;
            float guideTop = showOrders ? 553 : 801;
            guide.anchoredPosition = new Vector2(0, -guideTop - 24.5f);
            guidance.text = botTurn ? "Соперник отдаёт приказы…" : message.Length > 0 ? message
                : model.Started && model.Orders == 0 ? "Приказы закончились. Завершите ход."
                : buildings ? (model.Started ? "Стройте в тылу или рядом со своим воином в центре. Здание стоит один приказ." : "Здания можно размещать в тылу. ПКМ возвращает золото.")
                : hiring ? "Выберите свободную клетку у казармы. Новобранец действует со следующего хода."
                : model.Started ? "Выберите бойца. Бирюзовые клетки — движение, красные — атака, в том числе по диагонали."
                : "Поставьте хотя бы одного бойца. В стартовом запасе по два воина каждого вида.";

            if (model.Winner == Side.None) resultDismissed = false;
            result.SetActive(model.Winner != Side.None && !resultDismissed);
            if (model.Winner == Side.None) return;
            resultTitle.text = versusBot ? (model.Winner == Side.Azure ? "Победа" : "Поражение") : $"Победа {FactionName(model.FactionOf(model.Winner), true)}";
            resultTitle.color = versusBot && model.Winner == Side.Scarlet ? new Color32(235, 137, 121, 255) : Gold;
            resultDetail.text = $"Крепость {FactionName(model.FactionOf(Battle.Other(model.Winner)), true)} разрушена";
            headline.text = resultTitle.text;
            turn.text = resultDetail.text;
        }

        private static string WarriorStats(Battle model, Warrior unit)
        {
            var bonuses = new List<string>();
            if (model.Wall(unit)) bonuses.Add("стена щитов");
            if (model.Wedge(unit)) bonuses.Add("клин");
            if (model.Spread(unit)) bonuses.Add("рассыпной строй");
            if (model.NearBuilding(unit, BuildingKind.Forge)) bonuses.Add("кузница");
            if (model.NearBuilding(unit, BuildingKind.Tower)) bonuses.Add("башня");
            if (unit.Guarding) bonuses.Add("укрепление");
            if (Battle.Ground(unit.Position) == Land.Cover) bonuses.Add("укрытие от стрел");
            return $"Здоровье {unit.Health}/{unit.MaxHealth}  ·  Урон {model.Attack(unit)}\n" +
                $"Защита {model.Armour(unit)}  ·  Дальность {model.Range(unit)}\n" + string.Join(", ", bonuses);
        }

        public static string KindName(WarriorKind kind) => kind switch
        {
            WarriorKind.Guard => "Щитоносец",
            WarriorKind.Spear => "Копейщик",
            _ => "Лучник"
        };

        private static string BuildingName(BuildingKind kind) => kind switch
        {
            BuildingKind.Keep => "Крепость",
            BuildingKind.Barracks => "Казарма",
            BuildingKind.Forge => "Кузница",
            BuildingKind.Tower => "Башня",
            _ => "Рынок"
        };

        private static string BuildingEffect(BuildingKind kind) => kind switch
        {
            BuildingKind.Keep => "Её разрушение решает исход битвы",
            BuildingKind.Barracks => "Найм на соседних клетках",
            BuildingKind.Forge => "+1 урон в радиусе двух клеток",
            BuildingKind.Tower => "+1 защита и дальность лучников рядом",
            _ => "+2 золота за ход"
        };

        private static string FactionGlyph(Faction faction) => faction switch
        {
            Faction.Crosses => "×",
            Faction.Circles => "○",
            Faction.Triangles => "△",
            _ => "□"
        };

        private static string FactionName(Faction faction, bool genitive = false) => faction switch
        {
            Faction.Crosses => genitive ? "крестиков" : "Крестики",
            Faction.Circles => genitive ? "кружков" : "Кружки",
            Faction.Triangles => genitive ? "треугольников" : "Треугольники",
            _ => genitive ? "квадратов" : "Квадраты"
        };

        private static string FactionBonus(Faction faction) => faction switch
        {
            Faction.Crosses => "Всегда ходят первыми в бою.",
            Faction.Circles => "+1 золото за ход со второго раунда.",
            Faction.Triangles => "Копейщики наносят +1 урона.",
            _ => "Щитоносцы получают +1 к здоровью."
        };

        private static void SetActiveColor(Button button, bool active) => button.GetComponent<Image>().color = active ? ActiveControl : Control;

        private static void SetSpan(Button button, float left, float right)
        {
            var rect = (RectTransform)button.transform;
            rect.anchorMin = new Vector2(left, 1);
            rect.anchorMax = new Vector2(right, 1);
        }

        private static void SetTop(Button button, float top, float height)
        {
            var rect = (RectTransform)button.transform;
            rect.offsetMin = new Vector2(0, -top - height);
            rect.offsetMax = new Vector2(0, -top);
        }

        private Button Button(Transform parent, string label, float top, float height, float left, float right,
            Color background, Color foreground, Action action, out Text text)
        {
            var rect = Row(parent, label, top, height, left, right);
            Background(rect, background);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            var colors = button.colors;
            colors.highlightedColor = new Color(.91f, .87f, .75f);
            colors.pressedColor = new Color(.75f, .69f, .57f);
            colors.disabledColor = new Color(.70f, .67f, .58f, .54f);
            button.colors = colors;
            text = Text(Layer(rect, "Подпись"), label, 16, foreground, true);
            text.alignment = TextAnchor.MiddleCenter;
            button.onClick.AddListener(() => action());
            return button;
        }

        private Text Text(RectTransform rect, string value, int size, Color color, bool bold = false)
        {
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.text = value;
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.color = color;
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;
            return label;
        }

        private static void Background(RectTransform rect, Color color) => rect.gameObject.AddComponent<Image>().color = color;

        private static RectTransform Row(Transform parent, string name, float top, float height, float left = 0, float right = 1)
        {
            RectTransform rect = Rect(parent, name);
            rect.anchorMin = new Vector2(left, 1);
            rect.anchorMax = new Vector2(right, 1);
            rect.offsetMin = new Vector2(0, -top - height);
            rect.offsetMax = new Vector2(0, -top);
            return rect;
        }

        private static RectTransform Layer(Transform parent, string name)
        {
            var rect = Rect(parent, name);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static RectTransform Rect(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }
    }
}
