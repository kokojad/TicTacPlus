using System.Collections;
using System.Collections.Generic;
using TopologyStarter;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace TicTacPlus.Tactics
{
    internal enum CommandTab { Army, Buildings, Recruitment }
    internal enum TileMark { None, Territory, Available, Target, Aura, Focus }

    public sealed class TacticsGame : MonoBehaviour
    {
        public const string SceneName = "Tactics";
        private Battle battle;
        private Battlefield field;
        private TacticsHud hud;
        private BattlePiece selected;
        private CommandTab tab;
        private WarriorKind warriorChoice;
        private BuildingKind buildingChoice;
        private Coroutine bot;
        private bool versusBot = true;
        private bool busy;
        private bool placing;
        private string message = "";
        private bool BotTurn => versusBot && battle.Started && battle.Active == Side.Scarlet && battle.Winner == Side.None;
        private bool CanControl => !busy && !BotTurn && battle.Winner == Side.None;

        private void Awake()
        {
            if (EventSystem.current == null)
                new GameObject("События", typeof(EventSystem), typeof(StandaloneInputModule)).transform.SetParent(transform, false);
            field = new Battlefield(transform);
            hud = new TacticsHud(transform, () => SceneManager.LoadScene("TopologyStarter"),
                ToggleMode, ChooseFaction, NextBotFaction, ChangeMap, SetTab, PickWarrior, PickBuilding, Confirm, Fortify, Restart);
            Restart();
        }

        private void OnDestroy() => field?.Dispose();

        private void Update()
        {
            field.Frame(true);
            if (!CanControl) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                ClearSelection();
                Refresh();
            }
            bool click = Input.GetMouseButtonDown(0);
            bool remove = !battle.Started && Input.GetMouseButtonDown(1);
            if ((!click && !remove) ||
                (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) ||
                !field.Pick(Input.mousePosition, out Vector2Int tile)) return;
            if (remove)
            {
                if (!battle.UndoDeployment(tile)) return;
                ClearSelection();
                message = "Клетка освобождена.";
                Refresh();
                return;
            }
            SelectTile(tile);
        }

        private void SelectTile(Vector2Int tile)
        {
            BattlePiece piece = battle.At(tile);
            Warrior unit = selected as Warrior;
            if (piece != null)
            {
                if (!placing && battle.CanStrike(unit, piece))
                {
                    StartCoroutine(PlayerOrder(new BattleOrder(OrderKind.Strike, unit, tile)));
                    return;
                }
                ClearSelection();
                selected = piece;
                Refresh();
                return;
            }

            if (placing && tab == CommandTab.Buildings)
            {
                StartCoroutine(PlayerOrder(new BattleOrder(OrderKind.Build, tile: tile, structure: buildingChoice)));
                return;
            }
            if (placing && battle.Started)
            {
                StartCoroutine(PlayerOrder(new BattleOrder(OrderKind.Recruit, tile: tile, recruit: warriorChoice)));
                return;
            }
            if (battle.Started && unit != null)
            {
                if (!battle.CanOrder(unit)) return;
                if (unit.Moved)
                {
                    message = unit.AwaitingOrders ? "Новобранец сможет действовать в следующий ход."
                        : "Этот воин уже перемещался в этом ходу.";
                    ShowHud();
                    return;
                }
                StartCoroutine(PlayerOrder(new BattleOrder(OrderKind.Move, unit, tile)));
                return;
            }
            if (!battle.Started && (placing || unit != null))
            {
                bool placed = placing ? battle.Deploy(warriorChoice, tile) : battle.Relocate(unit, tile);
                message = placed ? "" : "Выберите свободную клетку на своей стороне.";
                if (placed && placing)
                {
                    if (battle.Reserve(warriorChoice) == 0) placing = false;
                    Refresh();
                    StartCoroutine(field.Arrive(battle.At(tile)));
                    return;
                }
                Refresh();
            }
        }

        private void ToggleMode()
        {
            if (battle.Started || battle.Active != Side.Azure || busy) return;
            versusBot = !versusBot;
            Refresh();
        }

        private void ChooseFaction(Faction faction)
        {
            if (!CanControl || battle.Started) return;
            battle.SetFaction(battle.Active, faction);
            ClearSelection();
            Refresh();
        }

        private void NextBotFaction()
        {
            if (!CanControl || battle.Started || !versusBot || battle.Active != Side.Azure) return;
            int next = ((int)battle.FactionOf(Side.Scarlet) + 1) % Battle.FactionCount;
            if ((Faction)next == battle.FactionOf(Side.Azure)) next = (next + 1) % Battle.FactionCount;
            battle.SetFaction(Side.Scarlet, (Faction)next);
            Refresh();
        }

        private void SetTab(CommandTab choice)
        {
            if (!CanControl) return;
            tab = choice;
            ClearSelection();
            Refresh();
        }

        private void PickWarrior(WarriorKind kind)
        {
            if (!CanControl || (battle.Started ? !battle.CanChooseRecruit(kind) : battle.Reserve(kind) == 0)) return;
            ClearSelection();
            warriorChoice = kind;
            placing = true;
            Refresh();
        }

        private void PickBuilding(BuildingKind kind)
        {
            if (!CanControl || !battle.CanChooseBuilding(kind)) return;
            ClearSelection();
            buildingChoice = kind;
            placing = true;
            Refresh();
        }

        private void Confirm()
        {
            if (!CanControl) return;
            if (battle.Started) Pass();
            else if (battle.Ready(versusBot))
            {
                if (!versusBot) field.FaceHome(battle.Active);
                tab = CommandTab.Army;
                ClearSelection();
                Refresh();
            }
            ScheduleBot();
        }

        private void ChangeMap(BoardShape shape)
        {
            if (CanControl && battle.CanChangeMap && battle.Shape != shape) ResetMatch(shape);
        }

        private void Restart() => ResetMatch(battle?.Shape ?? BoardShape.Plane);

        private void ResetMatch(BoardShape shape)
        {
            StopAllCoroutines();
            bot = null;
            busy = false;
            field.ClearEffects();
            battle = new Battle(battle?.FactionOf(Side.Azure) ?? Faction.Crosses, battle?.FactionOf(Side.Scarlet) ?? Faction.Circles, shape);
            field.SetShape(shape);
            tab = CommandTab.Army;
            ClearSelection();
            Refresh();
        }

        private void ClearSelection()
        {
            selected = null;
            placing = false;
            message = "";
        }

        private void Fortify()
        {
            if (CanControl && selected is Warrior unit && battle.CanOrder(unit) && !unit.Acted)
                StartCoroutine(PlayerOrder(new BattleOrder(OrderKind.Guard, unit)));
        }

        private IEnumerator PlayerOrder(BattleOrder order)
        {
            yield return Execute(order);
            ScheduleBot();
        }

        private void ScheduleBot()
        {
            if (BotTurn && bot == null) bot = StartCoroutine(Bot());
        }

        private IEnumerator Bot()
        {
            while (BotTurn)
            {
                yield return new WaitForSecondsRealtime(.32f);
                yield return Execute(battle.ChooseOrder());
            }
            bot = null;
        }

        private IEnumerator Execute(BattleOrder order)
        {
            if (order.Kind == OrderKind.Pass)
            {
                Pass();
                yield break;
            }
            busy = true;
            ShowHud();
            switch (order.Kind)
            {
                case OrderKind.Move:
                    Vector2Int from = order.Unit.Position;
                    if (battle.Move(order.Unit, order.Tile, out List<Vector2Int> path))
                    {
                        message = order.Tile == Battle.Banner ? "Знамя захвачено. Оно даёт +1 золото за ход." : "Перемещение стоило 1 приказ.";
                        ShowHud();
                        yield return field.Move(battle, order.Unit, from, path);
                    }
                    else message = "Клетка недоступна для движения.";
                    break;
                case OrderKind.Strike:
                    BattlePiece target = battle.At(order.Tile);
                    int damage = battle.Strike(order.Unit, target);
                    if (damage > 0)
                    {
                        message = target.Alive ? $"Атака стоила 1 приказ. Нанесено {damage} урона."
                            : target is Building ? "Здание разрушено. Потрачен 1 приказ." : "Вражеский воин повержен. Потрачен 1 приказ.";
                        if (battle.Winner == Side.None) ShowHud();
                        yield return field.Strike(battle, order.Unit, target);
                    }
                    else message = "Цель вне дальности или закрыта препятствием.";
                    break;
                case OrderKind.Guard:
                    if (battle.Guard(order.Unit))
                    {
                        message = "За 1 приказ воин получил +1 к защите до вашего следующего хода.";
                        ShowHud();
                        yield return field.Fortify(order.Unit);
                    }
                    break;
                case OrderKind.Build:
                    if (battle.Build(order.Structure, order.Tile))
                    {
                        placing = false;
                        selected = BotTurn ? null : battle.At(order.Tile);
                        message = battle.Started ? "Строительство стоило 1 приказ. Здание готово." : "Здание готово. Бонус действует сразу.";
                        Refresh();
                        yield return field.Arrive(battle.At(order.Tile));
                    }
                    else message = "Для строительства выберите подсвеченную клетку.";
                    break;
                case OrderKind.Recruit:
                    if (battle.Recruit(order.Recruit, order.Tile))
                    {
                        placing = false;
                        selected = BotTurn ? null : battle.At(order.Tile);
                        message = $"Наём стоил 1 приказ. Осталось {battle.Orders} из {Battle.OrdersPerTurn}.";
                        Refresh();
                        yield return field.Arrive(battle.At(order.Tile));
                    }
                    else message = "Найм доступен на свободной клетке рядом с казармой.";
                    break;
            }
            busy = false;
            if (BotTurn && battle.Orders == 0) Pass();
            else Refresh();
        }

        private void Pass()
        {
            battle.Pass();
            tab = CommandTab.Army;
            ClearSelection();
            Refresh();
        }

        private void Refresh()
        {
            Warrior unit = selected as Warrior;
            var reachable = battle.Reachable(unit);
            field.Show(battle, tile => Mark(tile, unit, reachable));
            ShowHud();
        }

        private TileMark Mark(Vector2Int tile, Warrior unit, Dictionary<Vector2Int, Vector2Int> reachable)
        {
            if (tile == selected?.Position) return TileMark.Focus;
            if (placing)
            {
                bool legal = tab == CommandTab.Buildings ? battle.CanBuild(buildingChoice, tile)
                    : battle.Started ? battle.CanRecruit(warriorChoice, tile) : battle.CanDeploy(warriorChoice, tile);
                if (legal) return TileMark.Available;
            }
            if (battle.CanStrike(unit, battle.At(tile))) return TileMark.Target;
            if (reachable.ContainsKey(tile) || battle.CanRelocate(unit, tile)) return TileMark.Available;
            if (selected is Building building)
            {
                int radius = building.Kind == BuildingKind.Barracks ? 1 : Battle.UpgradeRadius;
                if ((building.Kind == BuildingKind.Barracks || building.Kind == BuildingKind.Forge || building.Kind == BuildingKind.Tower)
                    && battle.Distance(building.Position, tile) <= radius) return TileMark.Aura;
            }
            return !battle.Started && battle.IsHome(battle.Active, tile) ? TileMark.Territory : TileMark.None;
        }

        private void ShowHud() => hud.Show(battle, selected, tab, placing, warriorChoice, buildingChoice, versusBot, busy, message);
    }
}
