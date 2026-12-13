using System;
using System.Collections.Generic;
using UnityEngine;

namespace TopologyStarter
{
    public enum AchievementId { Defend, Letters, Crosses, FirstWin, Draw, TwoBots }

    public sealed class AchievementDefinition
    {
        public AchievementId Id { get; }
        public string Name { get; }
        public string Description { get; }
        public int Goal { get; }

        public AchievementDefinition(AchievementId id, string name, string description, int goal)
        {
            Id = id;
            Name = name;
            Description = description;
            Goal = goal;
        }
    }

    public sealed class AchievementProgress
    {
        private const string KeyPrefix = "topology.achievements.v1.";
        private const int LetterV = 1;
        private const int LetterZ = 2;
        private static readonly AchievementDefinition[] Definitions =
        {
            new AchievementDefinition(AchievementId.Defend, "Ты не пройдёшь",
                "Трижды сорви победу бота за один ход.", 3),
            new AchievementDefinition(AchievementId.Letters, "Запад и восток",
                "Нарисуй обе буквы из X. Для Z поставь цель от 4 в ряд.", 2),
            new AchievementDefinition(AchievementId.Crosses, "Крестовый поход",
                "Нарисуй три креста из X. Удобнее с целью 5 в ряд.", 3),
            new AchievementDefinition(AchievementId.FirstWin, "Первая победа",
                "Выиграй партию против бота.", 1),
            new AchievementDefinition(AchievementId.Draw, "На равных",
                "Закончи партию против бота вничью.", 1),
            new AchievementDefinition(AchievementId.TwoBots, "Один против двоих",
                "Победи в партии против двух ботов.", 1)
        };

        private static readonly Vector2Int[] V =
        {
            new Vector2Int(0, 2), new Vector2Int(4, 2), new Vector2Int(1, 1),
            new Vector2Int(3, 1), new Vector2Int(2, 0)
        };
        private static readonly Vector2Int[] Z =
        {
            new Vector2Int(0, 2), new Vector2Int(1, 2), new Vector2Int(2, 2),
            new Vector2Int(1, 1), new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(2, 0)
        };
        private static readonly Vector2Int[] Cross =
        {
            new Vector2Int(1, 3), new Vector2Int(0, 2), new Vector2Int(1, 2),
            new Vector2Int(2, 2), new Vector2Int(1, 1), new Vector2Int(1, 0)
        };

        private readonly HashSet<Vector2Int> crossesInMatch = new HashSet<Vector2Int>();

        public static IReadOnlyList<AchievementDefinition> All => Definitions;
        public event Action<AchievementDefinition> Unlocked;

        public bool NeedsBlocks => ProgressOf(AchievementId.Defend) < Definitions[(int)AchievementId.Defend].Goal;

        public void BeginMatch() => crossesInMatch.Clear();

        public int ProgressOf(AchievementId id) => ProgressOf(id, Read(id));

        public string DisplayProgress(AchievementDefinition achievement)
        {
            int raw = Read(achievement.Id);
            int progress = ProgressOf(achievement.Id, raw);
            if (progress >= achievement.Goal) return "Получено";
            if (achievement.Id == AchievementId.Letters)
                return $"V {((raw & LetterV) == 0 ? "—" : "✓")}    Z {((raw & LetterZ) == 0 ? "—" : "✓")}";
            return $"{progress} / {achievement.Goal}";
        }

        public void RecordPlacement(MatchRules match, Vector2Int coordinate, bool defended)
        {
            if (defended) AddProgress(AchievementId.Defend, 1);
            RecordLetters(match, coordinate);
            RecordCrosses(match, coordinate);
        }

        public void RecordResult(MatchRules match)
        {
            if (match.Result == MatchResult.Draw)
                AddProgress(AchievementId.Draw, 1);
            else if (match.Winner == Mark.Cross)
            {
                AddProgress(AchievementId.FirstWin, 1);
                if (match.ParticipantCount == 3) AddProgress(AchievementId.TwoBots, 1);
            }
        }

        private void RecordLetters(MatchRules match, Vector2Int coordinate)
        {
            int old = Read(AchievementId.Letters);
            int updated = old;
            if ((updated & LetterV) == 0 && HasPattern(match, coordinate, V)) updated |= LetterV;
            if ((updated & LetterZ) == 0 && HasPattern(match, coordinate, Z)) updated |= LetterZ;
            Save(AchievementId.Letters, old, updated);
        }

        private void RecordCrosses(MatchRules match, Vector2Int coordinate)
        {
            var definition = Definitions[(int)AchievementId.Crosses];
            int count = ProgressOf(definition.Id);
            if (count >= definition.Goal) return;

            foreach (Vector2Int part in Cross)
            {
                Vector2Int origin = coordinate - part;
                if (!Matches(match, origin, Cross) || !crossesInMatch.Add(origin)) continue;
                count++;
                if (count >= definition.Goal) break;
            }
            Save(definition.Id, Read(definition.Id), count);
        }

        private static bool HasPattern(MatchRules match, Vector2Int coordinate, Vector2Int[] pattern)
        {
            foreach (Vector2Int part in pattern)
            {
                if (Matches(match, coordinate - part, pattern)) return true;
            }
            return false;
        }

        private static bool Matches(MatchRules match, Vector2Int origin, Vector2Int[] pattern)
        {
            foreach (Vector2Int part in pattern)
            {
                Vector2Int cell = origin + part;
                if (match.Shape == BoardShape.Cube && (!CubeTopology.IsCell(origin) ||
                    !CubeTopology.IsCell(cell) || CubeTopology.FaceOf(cell) != CubeTopology.FaceOf(origin))) return false;
                if (match.At(cell) != Mark.Cross) return false;
            }
            return true;
        }

        private void AddProgress(AchievementId id, int amount)
        {
            int old = Read(id);
            Save(id, old, Mathf.Min(old + amount, Definitions[(int)id].Goal));
        }

        private static int Read(AchievementId id) => PlayerPrefs.GetInt(KeyPrefix + id, 0);

        private static int ProgressOf(AchievementId id, int value) => id == AchievementId.Letters
            ? (value & LetterV) + ((value & LetterZ) >> 1)
            : value;

        private void Save(AchievementId id, int old, int updated)
        {
            if (old == updated) return;
            PlayerPrefs.SetInt(KeyPrefix + id, updated);
            PlayerPrefs.Save();
            AchievementDefinition definition = Definitions[(int)id];
            if (ProgressOf(id, old) < definition.Goal && ProgressOf(id, updated) >= definition.Goal)
                Unlocked?.Invoke(definition);
        }
    }
}
