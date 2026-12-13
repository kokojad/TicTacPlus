using System;
using System.Collections.Generic;
using TopologyStarter;
using UnityEngine;

namespace TicTacPlus.Tactics
{
    public enum Side { None, Azure, Scarlet }
    public enum Faction { Crosses, Circles, Triangles, Squares }
    public enum WarriorKind { Guard, Spear, Archer }
    public enum BuildingKind { Keep, Barracks, Forge, Tower, Market }
    public enum Land { Plain, Cover, Rock, Banner }
    public enum OrderKind { Move, Strike, Guard, Build, Recruit, Pass }

    public abstract class BattlePiece
    {
        public Side Side { get; }
        public Faction Faction { get; }
        public Vector2Int Position { get; internal set; }
        public int Health { get; internal set; }
        public int MaxHealth { get; }
        public bool Alive => Health > 0;

        protected BattlePiece(Side side, Faction faction, Vector2Int position, int health)
        {
            Side = side;
            Faction = faction;
            Position = position;
            MaxHealth = Health = health;
        }
    }

    public sealed class Warrior : BattlePiece
    {
        public WarriorKind Kind { get; }
        public bool Moved { get; internal set; }
        public bool Acted { get; internal set; }
        public bool Guarding { get; internal set; }
        public bool AwaitingOrders { get; internal set; }

        internal Warrior(Side side, Faction faction, WarriorKind kind, Vector2Int position)
            : base(side, faction, position, kind switch
            {
                WarriorKind.Guard => faction == Faction.Squares ? 6 : 5,
                WarriorKind.Spear => 4,
                _ => 3
            })
        {
            Kind = kind;
        }
    }

    public sealed class Building : BattlePiece
    {
        public BuildingKind Kind { get; }

        internal Building(Side side, Faction faction, BuildingKind kind, Vector2Int position)
            : base(side, faction, position, kind switch
            {
                BuildingKind.Keep => 12,
                BuildingKind.Tower => 6,
                _ => 4
            })
        {
            Kind = kind;
        }
    }

    public readonly struct BattleOrder
    {
        public readonly OrderKind Kind;
        public readonly Warrior Unit;
        public readonly Vector2Int Tile;
        public readonly BuildingKind Structure;
        public readonly WarriorKind Recruit;

        public BattleOrder(OrderKind kind, Warrior unit = null, Vector2Int tile = default,
            BuildingKind structure = BuildingKind.Barracks, WarriorKind recruit = WarriorKind.Guard)
        {
            Kind = kind;
            Unit = unit;
            Tile = tile;
            Structure = structure;
            Recruit = recruit;
        }
    }

    public sealed class Battle
    {
        public const int Width = 13;
        public const int Height = 11;
        public const int FactionCount = 4;
        public const int OrdersPerTurn = 3;
        public const int StartingGold = 7;
        public const int StartingPerKind = 2;
        public const int ArmyLimit = 9;
        public const int UpgradeRadius = 2;
        public static readonly Vector2Int Banner = new Vector2Int(Width / 2, Height / 2);
        private static readonly Vector2Int[] Steps = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
        private static readonly BuildingKind[] Buildable = { BuildingKind.Barracks, BuildingKind.Forge, BuildingKind.Tower, BuildingKind.Market };
        private readonly List<Warrior> warriors = new List<Warrior>();
        private readonly List<Building> buildings = new List<Building>();
        private readonly Faction[] factions = new Faction[3];
        private readonly int[] gold = { 0, StartingGold, StartingGold };

        public IReadOnlyList<Warrior> Warriors => warriors;
        public IReadOnlyList<Building> Buildings => buildings;
        public Side Active { get; private set; } = Side.Azure;
        public Side Winner { get; private set; }
        public Side Claim { get; private set; }
        public int Orders { get; private set; }
        public int Round { get; private set; } = 1;
        public bool Started { get; private set; }
        public BoardShape Shape { get; }
        public bool CanChangeMap => !Started && Active == Side.Azure && warriors.Count == 0 && buildings.Count == 2;
        private Side FirstSide => FactionOf(Side.Scarlet) == Faction.Crosses ? Side.Scarlet : Side.Azure;

        public Battle(Faction azure, Faction scarlet, BoardShape shape = BoardShape.Plane)
        {
            if (shape != BoardShape.Plane && shape != BoardShape.Cylinder && shape != BoardShape.Torus && shape != BoardShape.Cone)
                throw new ArgumentOutOfRangeException(nameof(shape));
            Shape = shape;
            if (azure == scarlet) scarlet = azure == Faction.Crosses ? Faction.Circles : Faction.Crosses;
            ApplyFaction(Side.Azure, azure);
            ApplyFaction(Side.Scarlet, scarlet);
        }

        public Faction FactionOf(Side side) => factions[(int)side];
        public int Gold(Side side) => gold[(int)side];

        public void SetFaction(Side side, Faction faction)
        {
            if (Started || (side != Active && (Active != Side.Azure || side != Side.Scarlet))) return;
            if (FactionOf(side) == faction) return;
            Side opponent = Other(side);
            if (FactionOf(opponent) == faction)
            {
                if (Active != Side.Azure) return;
                ApplyFaction(opponent, FactionOf(side));
            }
            ApplyFaction(side, faction);
        }

        private void ApplyFaction(Side side, Faction faction)
        {
            factions[(int)side] = faction;
            // Replace the pieces so faction-dependent health and heraldry update together.
            for (int i = 0; i < warriors.Count; i++)
            {
                Warrior unit = warriors[i];
                if (unit.Side == side) warriors[i] = new Warrior(side, faction, unit.Kind, unit.Position);
            }
            for (int i = 0; i < buildings.Count; i++)
            {
                Building building = buildings[i];
                if (building.Side == side) buildings[i] = new Building(side, faction, building.Kind, building.Position);
            }
            if (FindBuilding(side, BuildingKind.Keep) == null)
                buildings.Add(new Building(side, faction, BuildingKind.Keep, HomeTile(side, Width / 2, Shape == BoardShape.Torus ? 1 : 0)));
        }

        public int ArmySize(Side side)
        {
            int count = 0;
            foreach (Warrior unit in warriors)
                if (unit.Side == side && unit.Alive) count++;
            return count;
        }

        public int Reserve(WarriorKind kind)
        {
            int count = StartingPerKind;
            foreach (Warrior unit in warriors)
                if (unit.Side == Active && unit.Kind == kind) count--;
            return Mathf.Max(0, count);
        }

        public bool CanDeploy(WarriorKind kind, Vector2Int tile) =>
            !Started && Reserve(kind) > 0 && DeploymentTile(tile);

        public bool CanRelocate(Warrior unit, Vector2Int tile) =>
            !Started && unit != null && unit.Side == Active && warriors.Contains(unit) && DeploymentTile(tile);

        private bool DeploymentTile(Vector2Int tile) =>
            Contains(tile) && IsHome(Active, tile) && Ground(tile) != Land.Rock && At(tile) == null;

        public bool Deploy(WarriorKind kind, Vector2Int tile)
        {
            if (!CanDeploy(kind, tile)) return false;
            warriors.Add(new Warrior(Active, FactionOf(Active), kind, tile));
            return true;
        }

        public bool Relocate(Warrior unit, Vector2Int tile)
        {
            if (!CanRelocate(unit, tile)) return false;
            unit.Position = tile;
            return true;
        }

        public bool UndoDeployment(Vector2Int tile)
        {
            BattlePiece piece = At(tile);
            if (Started || piece == null || piece.Side != Active) return false;
            if (piece is Warrior unit) return warriors.Remove(unit);
            var building = (Building)piece;
            if (building.Kind == BuildingKind.Keep) return false;
            buildings.Remove(building);
            gold[(int)Active] += BuildCost(building.Kind);
            return true;
        }

        public bool Ready(bool prepareBot)
        {
            if (Started || ArmySize(Active) == 0) return false;
            if (Active == Side.Azure)
            {
                Active = Side.Scarlet;
                if (!prepareBot) return true;
                int middle = Width / 2;
                Deploy(WarriorKind.Guard, HomeTile(Active, middle, 2));
                Deploy(WarriorKind.Guard, HomeTile(Active, middle - 1, 2));
                Deploy(WarriorKind.Spear, HomeTile(Active, middle - 1, 1));
                Deploy(WarriorKind.Spear, HomeTile(Active, middle + 1, 1));
                Deploy(WarriorKind.Archer, HomeTile(Active, middle - 3, 1));
                Deploy(WarriorKind.Archer, HomeTile(Active, middle + 3, 1));
                Build(BuildingKind.Barracks, HomeTile(Active, middle - 2, 0));
                if (FactionOf(Active) == Faction.Triangles) Build(BuildingKind.Forge, HomeTile(Active, middle, Shape == BoardShape.Torus ? 0 : 1));
                if (FactionOf(Active) == Faction.Squares) Build(BuildingKind.Tower, HomeTile(Active, middle - 2, 1));
            }
            Active = FirstSide;
            Started = true;
            Orders = OrdersPerTurn;
            return true;
        }

        private int HomeOffset => Shape == BoardShape.Torus ? 1 : 0;
        private Vector2Int HomeTile(Side side, int x, int depth)
        {
            int row = HomeOffset + depth;
            return new Vector2Int(x, side == Side.Azure ? row : Height - 1 - row);
        }

        public bool IsHome(Side side, Vector2Int tile)
        {
            int depth = side == Side.Azure ? tile.y : Height - 1 - tile.y;
            return depth >= HomeOffset && depth < HomeOffset + 3;
        }
        public static bool Contains(Vector2Int cell) => cell.x >= 0 && cell.x < Width && cell.y >= 0 && cell.y < Height;
        public static Side Other(Side side) => side == Side.Azure ? Side.Scarlet : Side.Azure;
        public int Distance(Vector2Int a, Vector2Int b)
        {
            Vector2Int delta = Delta(a, b);
            return Mathf.Abs(delta.x) + Mathf.Abs(delta.y);
        }

        internal Vector2Int Delta(Vector2Int from, Vector2Int to)
        {
            Vector2Int delta = to - from;
            if (Shape != BoardShape.Plane) delta.x = Wrap(delta.x + Width / 2, Width) - Width / 2;
            if (Shape == BoardShape.Torus) delta.y = Wrap(delta.y + Height / 2, Height) - Height / 2;
            return delta;
        }

        private Vector2Int Normalize(Vector2Int cell)
        {
            if (Shape != BoardShape.Plane) cell.x = Wrap(cell.x, Width);
            if (Shape == BoardShape.Torus) cell.y = Wrap(cell.y, Height);
            return cell;
        }

        private static int Wrap(int coordinate, int length) => (coordinate % length + length) % length;
        public static int BuildCost(BuildingKind kind) => kind == BuildingKind.Barracks || kind == BuildingKind.Market ? 4 : 3;
        public static int RecruitCost(WarriorKind kind) => kind == WarriorKind.Archer ? 3 : 2;

        public static Land Ground(Vector2Int cell)
        {
            if (cell == Banner) return Land.Banner;
            int dx = Mathf.Abs(cell.x - Banner.x);
            int dy = Mathf.Abs(cell.y - Banner.y);
            if ((dy == 0 && dx == 4) || (dy == 1 && dx == 2)) return Land.Rock;
            if ((dy == 1 && dx == 3) || (dy == 2 && dx == 1) || (dy == 0 && dx == 5)) return Land.Cover;
            return Land.Plain;
        }

        public BattlePiece At(Vector2Int cell)
        {
            cell = Normalize(cell);
            foreach (Warrior unit in warriors)
                if (unit.Position == cell) return unit;
            foreach (Building building in buildings)
                if (building.Position == cell) return building;
            return null;
        }

        public Building FindBuilding(Side side, BuildingKind kind)
        {
            foreach (Building building in buildings)
                if (building.Side == side && building.Kind == kind) return building;
            return null;
        }

        public int Income(Side side) => 2 + (FactionOf(side) == Faction.Circles ? 1 : 0) +
            (FindBuilding(side, BuildingKind.Market) != null ? 2 : 0) + (Claim == side ? 1 : 0);

        public bool CanChooseBuilding(BuildingKind kind) => Winner == Side.None && (!Started || Orders > 0) &&
            kind != BuildingKind.Keep && FindBuilding(Active, kind) == null && Gold(Active) >= BuildCost(kind);

        public bool CanBuild(BuildingKind kind, Vector2Int tile)
        {
            if (!CanChooseBuilding(kind) || !Contains(tile) || At(tile) != null || Ground(tile) != Land.Plain)
                return false;
            if (IsHome(Active, tile)) return true;
            if (!Started || IsHome(Other(Active), tile)) return false;
            foreach (Vector2Int step in Steps)
                if (At(tile + step) is Warrior builder && builder.Side == Active) return true;
            return false;
        }

        public bool Build(BuildingKind kind, Vector2Int tile)
        {
            if (!CanBuild(kind, tile)) return false;
            buildings.Add(new Building(Active, FactionOf(Active), kind, tile));
            gold[(int)Active] -= BuildCost(kind);
            if (Started) Orders--;
            return true;
        }

        public bool CanChooseRecruit(WarriorKind kind) => Started && Winner == Side.None && Orders > 0 &&
            Gold(Active) >= RecruitCost(kind) && ArmySize(Active) < ArmyLimit && FindBuilding(Active, BuildingKind.Barracks) != null;

        public bool CanRecruit(WarriorKind kind, Vector2Int tile)
        {
            if (!CanChooseRecruit(kind) || !Contains(tile) || At(tile) != null ||
                Ground(tile) == Land.Rock || Ground(tile) == Land.Banner) return false;
            return Distance(tile, FindBuilding(Active, BuildingKind.Barracks).Position) == 1;
        }

        public bool Recruit(WarriorKind kind, Vector2Int tile)
        {
            if (!CanRecruit(kind, tile)) return false;
            warriors.Add(new Warrior(Active, FactionOf(Active), kind, tile) { Moved = true, Acted = true, AwaitingOrders = true });
            gold[(int)Active] -= RecruitCost(kind);
            Orders--;
            return true;
        }

        public bool CanOrder(Warrior unit) => Started && Winner == Side.None && Orders > 0 &&
            unit != null && unit.Side == Active && warriors.Contains(unit);

        public bool Wall(Warrior unit) =>
            unit.Kind != WarriorKind.Archer && (ShieldPair(unit, unit.Position + Vector2Int.left) ||
                                               ShieldPair(unit, unit.Position + Vector2Int.right));

        private bool ShieldPair(Warrior unit, Vector2Int cell) => At(cell) is Warrior ally && ally.Side == unit.Side &&
            ally.Kind != WarriorKind.Archer && (unit.Kind == WarriorKind.Guard || ally.Kind == WarriorKind.Guard);

        public bool Wedge(Warrior unit) => WedgeFrom(unit, unit.Position);

        private bool WedgeFrom(Warrior unit, Vector2Int from)
        {
            int rear = unit.Side == Side.Azure ? -1 : 1;
            return unit.Kind != WarriorKind.Archer &&
                IsAlly(unit, from + new Vector2Int(-1, rear)) && IsAlly(unit, from + new Vector2Int(1, rear));
        }

        private bool IsAlly(Warrior unit, Vector2Int cell) =>
            At(cell) is Warrior ally && ally != unit && ally.Side == unit.Side;

        public bool Spread(Warrior unit) => SpreadFrom(unit, unit.Position);

        private bool SpreadFrom(Warrior unit, Vector2Int position)
        {
            if (unit.Kind != WarriorKind.Archer) return false;
            foreach (Vector2Int direction in Steps)
                if (IsAlly(unit, position + direction)) return false;
            return true;
        }

        public bool NearBuilding(Warrior unit, BuildingKind kind) => WithinBuilding(unit.Side, unit.Position, kind);

        private bool WithinBuilding(Side side, Vector2Int position, BuildingKind kind)
        {
            Building building = FindBuilding(side, kind);
            return building != null && Distance(building.Position, position) <= UpgradeRadius;
        }

        public int Attack(Warrior unit) => 2 + (Wedge(unit) ? 1 : 0) + (NearBuilding(unit, BuildingKind.Forge) ? 1 : 0)
            + (unit.Kind == WarriorKind.Spear && unit.Faction == Faction.Triangles ? 1 : 0);

        public int Armour(Warrior unit) =>
            (Wall(unit) ? 1 : 0) + (unit.Guarding ? 1 : 0) + (NearBuilding(unit, BuildingKind.Tower) ? 1 : 0);

        public int Range(Warrior unit) => RangeFrom(unit, unit.Position);

        private int RangeFrom(Warrior unit, Vector2Int position)
        {
            if (unit.Kind != WarriorKind.Archer) return unit.Kind == WarriorKind.Spear ? 2 : 1;
            return 3 + (SpreadFrom(unit, position) ? 1 : 0) + (WithinBuilding(unit.Side, position, BuildingKind.Tower) ? 1 : 0);
        }

        public Dictionary<Vector2Int, Vector2Int> Reachable(Warrior unit)
        {
            var parents = new Dictionary<Vector2Int, Vector2Int>();
            if (!CanOrder(unit) || unit.Moved) return parents;
            var pending = new Queue<(Vector2Int Cell, int Steps)>();
            parents.Add(unit.Position, unit.Position);
            pending.Enqueue((unit.Position, 0));
            while (pending.Count > 0)
            {
                var (cell, steps) = pending.Dequeue();
                if (steps == 2) continue;
                foreach (Vector2Int step in Steps)
                {
                    Vector2Int next = Normalize(cell + step);
                    if (!Contains(next) || parents.ContainsKey(next) || At(next) != null || Ground(next) == Land.Rock)
                        continue;
                    parents.Add(next, cell);
                    pending.Enqueue((next, steps + 1));
                }
            }
            parents.Remove(unit.Position);
            return parents;
        }

        public bool Move(Warrior unit, Vector2Int target, out List<Vector2Int> path)
        {
            path = null;
            var parents = Reachable(unit);
            if (!parents.ContainsKey(target)) return false;
            path = new List<Vector2Int>();
            for (Vector2Int step = target; step != unit.Position; step = parents[step]) path.Add(step);
            path.Reverse();
            unit.Position = target;
            unit.Moved = true;
            if (target == Banner) Claim = unit.Side;
            if (Claim == unit.Side && !(At(Banner) is Warrior)) Claim = Side.None;
            Orders--;
            return true;
        }

        public bool CanStrike(Warrior unit, BattlePiece target) =>
            CanOrder(unit) && !unit.Acted && target != null && At(target.Position) == target &&
            CanReachTarget(unit, unit.Position, target);

        private bool CanReachTarget(Warrior unit, Vector2Int from, BattlePiece target)
        {
            if (target.Side == unit.Side) return false;
            Vector2Int delta = Delta(from, target.Position);
            int dx = Mathf.Abs(delta.x), dy = Mathf.Abs(delta.y);
            int distance = Mathf.Max(dx, dy);
            if (distance > RangeFrom(unit, from)) return false;
            if (unit.Kind == WarriorKind.Spear && dx != 0 && dy != 0 && dx != dy) return false;
            return distance == 1 || ClearShot(unit, from, from + delta);
        }

        private bool ClearShot(Warrior unit, Vector2Int from, Vector2Int to)
        {
            int dx = Mathf.Abs(to.x - from.x), dy = Mathf.Abs(to.y - from.y);
            int sx = Math.Sign(to.x - from.x), sy = Math.Sign(to.y - from.y);
            int error = dx - dy;
            while (from != to)
            {
                int twice = error * 2;
                if (twice > -dy) { error -= dy; from.x += sx; }
                if (twice < dx) { error += dx; from.y += sy; }
                if (from == to) return true;
                BattlePiece blocker = At(from);
                if (Ground(Normalize(from)) == Land.Rock || (blocker != null && blocker != unit)) return false;
            }
            return true;
        }

        public int Damage(Warrior attacker, BattlePiece target)
        {
            int defence = target is Warrior defender ? Armour(defender) : 0;
            if (attacker.Kind == WarriorKind.Archer && Ground(target.Position) == Land.Cover) defence++;
            return Mathf.Max(1, Attack(attacker) - defence);
        }

        public int Strike(Warrior unit, BattlePiece target)
        {
            if (!CanStrike(unit, target)) return 0;
            int damage = Mathf.Min(target.Health, Damage(unit, target));
            target.Health -= damage;
            unit.Acted = true;
            Orders--;
            if (target.Alive) return damage;
            if (target is Warrior casualty)
            {
                warriors.Remove(casualty);
                if (casualty.Position == Banner) Claim = Side.None;
            }
            else if (target is Building building)
            {
                buildings.Remove(building);
                if (building.Kind == BuildingKind.Keep) Winner = unit.Side;
            }
            return damage;
        }

        public bool Guard(Warrior unit)
        {
            if (!CanOrder(unit) || unit.Acted) return false;
            unit.Guarding = unit.Acted = true;
            Orders--;
            return true;
        }

        public void Pass()
        {
            if (!Started || Winner != Side.None) return;
            Active = Other(Active);
            Orders = OrdersPerTurn;
            if (Active == FirstSide) Round++;
            if (Round > 1) gold[(int)Active] += Income(Active);
            foreach (Warrior unit in warriors)
            {
                if (unit.Side == Active) unit.Moved = unit.Acted = unit.Guarding = unit.AwaitingOrders = false;
            }
        }

        public BattleOrder ChooseOrder()
        {
            var best = new BattleOrder(OrderKind.Pass);
            if (!Started || Winner != Side.None || Orders == 0) return best;
            int score = 0;
            Vector2Int enemyKeep = FindBuilding(Other(Active), BuildingKind.Keep).Position;
            Vector2Int objective = Claim == Side.None && ArmySize(Active) > 1 ? Banner : enemyKeep;

            void Consider(BattleOrder order, int priority)
            {
                if (priority <= score) return;
                score = priority;
                best = order;
            }

            var targets = new List<BattlePiece>();
            foreach (Warrior unit in warriors)
                if (unit.Side != Active) targets.Add(unit);
            foreach (Building building in buildings)
                if (building.Side != Active) targets.Add(building);
            foreach (Warrior unit in warriors)
            {
                if (!CanOrder(unit)) continue;
                foreach (BattlePiece enemy in targets)
                {
                    if (!CanReachTarget(unit, unit.Position, enemy) || unit.Acted) continue;
                    int damage = Damage(unit, enemy);
                    int priority = 24 + 3 * damage + (damage >= enemy.Health ? 18 : 0);
                    if (enemy.Position == Banner) priority += 12;
                    if (enemy.Position == enemyKeep) priority += damage >= enemy.Health ? 100 : 6;
                    Consider(new BattleOrder(OrderKind.Strike, unit, enemy.Position), priority);
                }
                foreach (Vector2Int tile in Reachable(unit).Keys)
                {
                    if (unit.Position == Banner && ArmySize(Active) > 2) continue;
                    int priority = 4 * (Distance(unit.Position, objective) - Distance(tile, objective));
                    if (tile == Banner) priority += 20;
                    if (Ground(tile) == Land.Cover && unit.Kind == WarriorKind.Archer) priority += 2;
                    if (WedgeFrom(unit, tile)) priority += 2;
                    if (Orders > 1 && !unit.Acted)
                    {
                        foreach (BattlePiece target in targets)
                        {
                            if (!CanReachTarget(unit, tile, target)) continue;
                            priority += 7;
                            break;
                        }
                    }
                    Consider(new BattleOrder(OrderKind.Move, unit, tile), priority);
                }
                if (!unit.Acted && unit.Position == Banner) Consider(new BattleOrder(OrderKind.Guard, unit), 2);
            }

            Building barracks = FindBuilding(Active, BuildingKind.Barracks);
            if (barracks != null && ArmySize(Active) < 6)
            {
                WarriorKind hire = FactionOf(Active) == Faction.Triangles && ArmySize(Active) > 1 ? WarriorKind.Spear : WarriorKind.Guard;
                foreach (Vector2Int step in Steps)
                {
                    Vector2Int tile = Normalize(barracks.Position + step);
                    if (CanRecruit(hire, tile))
                        Consider(new BattleOrder(OrderKind.Recruit, tile: tile, recruit: hire),
                            12 + (6 - ArmySize(Active)) * 4 - Distance(tile, enemyKeep));
                }
            }
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                var tile = new Vector2Int(x, y);
                foreach (BuildingKind kind in Buildable)
                {
                    if (!CanBuild(kind, tile)) continue;
                    int allies = 0;
                    foreach (Warrior unit in warriors)
                        if (unit.Side == Active && Distance(unit.Position, tile) <= UpgradeRadius) allies++;
                    int rank = kind switch
                    {
                        BuildingKind.Barracks => 24 - Distance(tile, enemyKeep),
                        BuildingKind.Market => 11 + (FactionOf(Active) == Faction.Circles ? 5 : 0) - Mathf.Abs(tile.y - HomeTile(Active, x, 0).y),
                        BuildingKind.Forge => 2 + allies * 4,
                        _ => 2 + allies * 3
                    };
                    Consider(new BattleOrder(OrderKind.Build, tile: tile, structure: kind), rank);
                }
            }
            return best;
        }
    }
}
