using System;
using System.Collections.Generic;
using UnityEngine;

namespace TopologyStarter
{
    public enum BoardShape { Plane, Cylinder, Torus, Cone, Infinite, Cube }
    public enum Mark { Empty, Cross, Ring, Triangle }
    public enum MatchResult { InProgress, Won, Draw }
    public enum BotDifficulty { Easy, Normal, Hard }

    public sealed class MatchRules
    {
        private static readonly Vector2Int[] Directions =
        {
            Vector2Int.right, Vector2Int.up, Vector2Int.one, new Vector2Int(1, -1)
        };

        private Dictionary<Vector2Int, Mark> marks = new Dictionary<Vector2Int, Mark>();
        private readonly List<Vector2Int> winningCells = new List<Vector2Int>();
        private readonly Queue<Vector2Int>[] marksByAge;

        public const int MinSize = 3;
        public const int MaxWidth = 16;
        public const int MaxHeight = 12;
        public const int MinLine = 3;
        public const int MaxLine = 12;
        public const int MinParticipants = 2;
        public const int MaxParticipants = 3;
        public const int MaxMarkLifetime = 12;
        private const int InfinitePlanningLimit = 96;
        private const long ThreatValue = 1L << 30;

        public BoardShape Shape { get; }
        public int Width { get; }
        public int Height { get; }
        public int LineLength { get; }
        public int ParticipantCount { get; }
        public int MarkLifetime { get; }
        public Mark Turn { get; private set; } = Mark.Cross;
        public Mark Winner { get; private set; }
        public MatchResult Result { get; private set; }
        public bool SimultaneousWin { get; private set; }
        public bool CanRotateFace => Shape == BoardShape.Cube && Result == MatchResult.InProgress && !rotatedThisTurn;
        public Vector2Int? LastExpiredCell { get; private set; }
        public IReadOnlyList<Vector2Int> WinningCells => winningCells;
        private bool IsInfinite => Shape == BoardShape.Infinite;
        private int RowCount => Shape == BoardShape.Cube ? CubeTopology.Size * CubeTopology.FaceCount : Height;
        private bool rotatedThisTurn;

        public MatchRules(BoardShape shape, int width, int height, int lineLength,
            int participantCount = MinParticipants, int markLifetime = 0)
        {
            Shape = shape;
            Width = shape == BoardShape.Cube ? CubeTopology.Size : Mathf.Clamp(width, MinSize, MaxWidth);
            Height = shape == BoardShape.Cube ? CubeTopology.Size : Mathf.Clamp(height, MinSize, MaxHeight);
            LineLength = Mathf.Clamp(lineLength, MinLine, LineLimit(shape, Width, Height));
            ParticipantCount = Mathf.Clamp(participantCount, MinParticipants, MaxParticipants);
            if (!IsInfinite && markLifetime > 0)
            {
                MarkLifetime = Mathf.Clamp(markLifetime, LineLength, MaxMarkLifetime);
                marksByAge = new Queue<Vector2Int>[ParticipantCount + 1];
                for (int player = 1; player <= ParticipantCount; player++)
                    marksByAge[player] = new Queue<Vector2Int>(MarkLifetime);
            }
        }

        public static int LineLimit(BoardShape shape, int width, int height)
        {
            if (shape == BoardShape.Infinite) return MaxLine;
            if (shape == BoardShape.Cube) return CubeTopology.Size;
            if (shape != BoardShape.Torus) return Mathf.Min(MaxLine, Mathf.Max(width, height));

            // A torus diagonal repeats after the least common multiple of the two dimensions.
            int period = Mathf.Max(width, height);
            while (period < MaxLine && (period % width != 0 || period % height != 0))
                period++;
            return Mathf.Min(MaxLine, period);
        }

        public Mark At(Vector2Int cell) => marks.TryGetValue(cell, out Mark mark) ? mark : Mark.Empty;

        public bool IsWinningMove(Vector2Int cell, Mark player) =>
            Contains(cell) && At(cell) == Mark.Empty && HasLine(cell, player, expired: ExpiringCell(player));

        public bool HasWinningMove(Mark player)
        {
            Vector2Int? expired = ExpiringCell(player);
            foreach (Vector2Int cell in Candidates())
            {
                if ((cell == expired || At(cell) == Mark.Empty) && HasLine(cell, player, expired: expired))
                    return true;
            }
            return false;
        }

        public bool TryPlay(Vector2Int cell)
        {
            if (Result != MatchResult.InProgress || !Contains(cell) || At(cell) != Mark.Empty)
                return false;

            LastExpiredCell = null;
            rotatedThisTurn = false;
            marks.Add(cell, Turn);
            marksByAge?[(int)Turn].Enqueue(cell);
            if (HasLine(cell, Turn, winningCells))
            {
                Winner = Turn;
                Result = MatchResult.Won;
                return true;
            }

            Mark nextTurn = NextTurn(Turn);
            LastExpiredCell = ExpiringCell(nextTurn);
            if (LastExpiredCell.HasValue)
                marks.Remove(marksByAge[(int)nextTurn].Dequeue());

            // A full board can become playable again at the start of the next turn.
            if (!IsInfinite && marks.Count == Width * RowCount)
                Result = MatchResult.Draw;
            else
                Turn = nextTurn;
            return true;
        }

        public bool TryRotateFace(int face, bool clockwise)
        {
            if (!CanRotateFace || face < 0 || face >= CubeTopology.FaceCount) return false;
            marks = RotatedMarks(face, clockwise);
            rotatedThisTurn = true;
            LastExpiredCell = null;

            if (marksByAge != null)
            {
                for (int player = 1; player <= ParticipantCount; player++)
                {
                    Queue<Vector2Int> queue = marksByAge[player];
                    for (int i = 0; i < queue.Count; i++)
                        queue.Enqueue(CubeTopology.RotateCell(queue.Dequeue(), face, clockwise));
                }
            }

            int winners = FindCubeLines(marks, out Mark winner, winningCells);
            if (winners != 0)
            {
                SimultaneousWin = (winners & (winners - 1)) != 0;
                Winner = SimultaneousWin ? Mark.Empty : winner;
                Result = SimultaneousWin ? MatchResult.Draw : MatchResult.Won;
            }
            return true;
        }

        public bool TryChooseBotFace(out int face, out bool clockwise, BotDifficulty difficulty = BotDifficulty.Normal)
        {
            face = -1;
            clockwise = false;
            if (!CanRotateFace || Turn == Mark.Cross || marks.Count == 0) return false;

            bool random = difficulty == BotDifficulty.Easy;
            if (random ? UnityEngine.Random.Range(0, 4) != 0 : HasWinningMove(Turn))
                return false;

            int bestScore = random ? 0 : CubePositionScore(marks, difficulty);
            int options = 0;
            int botWin = 1 << (int)Turn;
            for (int option = 0; option < CubeTopology.FaceCount * 2; option++)
            {
                int candidateFace = option / 2;
                bool candidateDirection = option % 2 == 0;
                Dictionary<Vector2Int, Mark> layout = RotatedMarks(candidateFace, candidateDirection);
                int winners = FindCubeLines(layout, out _);
                if (winners == botWin && !random)
                {
                    face = candidateFace;
                    clockwise = candidateDirection;
                    return true;
                }
                if (winners != 0 && winners != botWin) continue;

                if (random)
                {
                    if (!MovesMarks(layout) || UnityEngine.Random.Range(0, ++options) != 0) continue;
                }
                else
                {
                    int score = CubePositionScore(layout, difficulty, candidateFace, candidateDirection);
                    if (score <= bestScore) continue;
                    bestScore = score;
                }
                face = candidateFace;
                clockwise = candidateDirection;
            }
            return face >= 0;
        }

        private bool MovesMarks(Dictionary<Vector2Int, Mark> layout)
        {
            foreach (var entry in marks)
            {
                if (!layout.TryGetValue(entry.Key, out Mark mark) || mark != entry.Value) return true;
            }
            return false;
        }

        private int CubePositionScore(Dictionary<Vector2Int, Mark> layout, BotDifficulty difficulty,
            int face = -1, bool clockwise = false)
        {
            Mark next = NextTurn(Turn);
            Mark following = NextTurn(next);
            int ownWins = CubeThreats(layout, Turn, face, clockwise);
            int nextWins = CubeThreats(layout, next, face, clockwise);
            int followingWins = following == Turn ? 0 : CubeThreats(layout, following, face, clockwise);
            int attack = difficulty == BotDifficulty.Hard ? 8 : 4;
            return (ownWins > 0 ? 10000 : 0) + attack * ownWins - 12 * nextWins - 6 * followingWins;
        }

        private int CubeThreats(Dictionary<Vector2Int, Mark> layout, Mark player, int face, bool clockwise)
        {
            Vector2Int? expired = ExpiringCell(player);
            if (face >= 0 && expired.HasValue) expired = CubeTopology.RotateCell(expired.Value, face, clockwise);
            ulong winningMoves = 0;
            foreach (CubeTopology.Line line in CubeTopology.Lines)
            {
                if (TryCountCubeLine(line, layout, player, null, expired, out int occupied, out Vector2Int empty) &&
                    occupied == CubeTopology.Size - 1)
                    winningMoves |= 1UL << CubeTopology.Index(empty);
            }
            int count = 0;
            for (; winningMoves != 0; winningMoves &= winningMoves - 1) count++;
            return count;
        }

        private Dictionary<Vector2Int, Mark> RotatedMarks(int face, bool clockwise)
        {
            var result = new Dictionary<Vector2Int, Mark>(marks.Count);
            foreach (var entry in marks)
                result.Add(CubeTopology.RotateCell(entry.Key, face, clockwise), entry.Value);
            return result;
        }

        private static int FindCubeLines(Dictionary<Vector2Int, Mark> layout, out Mark winner,
            List<Vector2Int> highlights = null)
        {
            highlights?.Clear();
            int winners = 0;
            winner = Mark.Empty;
            foreach (CubeTopology.Line line in CubeTopology.Lines)
            {
                if (!layout.TryGetValue(line.First, out Mark player) || !layout.TryGetValue(line.Middle, out Mark second) ||
                    !layout.TryGetValue(line.Last, out Mark third) || player != second || player != third)
                    continue;
                winner = player;
                winners |= 1 << (int)player;
                if (highlights == null) continue;
                for (int i = 0; i < CubeTopology.Size; i++)
                {
                    if (!highlights.Contains(line[i])) highlights.Add(line[i]);
                }
            }
            return winners;
        }

        private Vector2Int? ExpiringCell(Mark player, int newMarks = 0)
        {
            Queue<Vector2Int> playerMarks = marksByAge?[(int)player];
            return playerMarks != null && playerMarks.Count + newMarks >= MarkLifetime
                ? playerMarks.Peek() : (Vector2Int?)null;
        }

        public bool TryChooseBotMove(Vector2Int lastMove, out Vector2Int move,
            BotDifficulty difficulty = BotDifficulty.Normal)
        {
            move = default;
            if (Result != MatchResult.InProgress || Turn == Mark.Cross) return false;
            if (difficulty == BotDifficulty.Easy) return TryChooseRandomMove(out move);

            Mark nextOpponent = NextTurn(Turn);
            Mark followingOpponent = NextTurn(nextOpponent);
            Vector2Int? nextExpiry = ExpiringCell(nextOpponent);
            Vector2Int? followingExpiry = ExpiringCell(followingOpponent);
            Vector2Int? nextBlock = null;
            Vector2Int? followingBlock = null;
            Vector2Int? fallback = null;
            long fallbackDistance = long.MaxValue;
            var planningMoves = difficulty == BotDifficulty.Hard ? new List<Vector2Int>() : null;
            foreach (Vector2Int cell in Candidates())
            {
                if (At(cell) != Mark.Empty) continue;
                if (HasLine(cell, Turn))
                {
                    move = cell;
                    return true;
                }

                if (!nextBlock.HasValue && HasLine(cell, nextOpponent, expired: nextExpiry)) nextBlock = cell;
                if (!nextBlock.HasValue && !followingBlock.HasValue && followingOpponent != Turn &&
                    HasLine(cell, followingOpponent, expired: followingExpiry))
                    followingBlock = cell;
                planningMoves?.Add(cell);
                long distance = Distance(cell, lastMove);
                if (distance < fallbackDistance)
                {
                    fallbackDistance = distance;
                    fallback = cell;
                }
            }

            Vector2Int? choice = nextBlock ?? followingBlock;
            if (!choice.HasValue && fallback.HasValue)
                choice = planningMoves == null ? fallback : ChooseStrategicMove(planningMoves, lastMove);
            move = choice.GetValueOrDefault();
            return choice.HasValue;
        }

        private bool TryChooseRandomMove(out Vector2Int move)
        {
            move = default;
            int available = 0;
            foreach (Vector2Int cell in Candidates())
            {
                if (At(cell) != Mark.Empty) continue;
                if (UnityEngine.Random.Range(0, ++available) == 0) move = cell;
            }
            return available > 0;
        }

        private Vector2Int ChooseStrategicMove(List<Vector2Int> candidates, Vector2Int lastMove)
        {
            int count = candidates.Count;
            if (IsInfinite && count > InfinitePlanningLimit)
            {
                candidates.Sort((left, right) => Distance(left, lastMove).CompareTo(Distance(right, lastMove)));
                count = InfinitePlanningLimit;
            }

            var winningReplies = new HashSet<Vector2Int>();
            Vector2Int bestMove = candidates[0];
            long bestScore = long.MinValue;
            long bestDistance = long.MaxValue;
            Vector2Int? ownExpiry = ExpiringCell(Turn, 1);
            for (int i = 0; i < count; i++)
            {
                Vector2Int cell = candidates[i];
                long score = 2 * ScorePotential(cell, Turn, winningReplies, ownExpiry);
                for (Mark opponent = NextTurn(Turn); opponent != Turn; opponent = NextTurn(opponent))
                    score += ScorePotential(cell, opponent, winningReplies, ExpiringCell(opponent));
                long distance = Distance(cell, lastMove);
                if (score < bestScore || (score == bestScore && distance >= bestDistance)) continue;
                bestMove = cell;
                bestScore = score;
                bestDistance = distance;
            }
            return bestMove;
        }

        private long ScorePotential(Vector2Int cell, Mark mark, HashSet<Vector2Int> winningReplies,
            Vector2Int? expired)
        {
            winningReplies.Clear();
            long score = 0;
            if (Shape == BoardShape.Cube)
            {
                foreach (CubeTopology.Line line in CubeTopology.LinesThrough(cell))
                {
                    if (!TryCountCubeLine(line, marks, mark, cell, expired, out int occupied, out Vector2Int empty)) continue;
                    score += 1L << (2 * (occupied - 1));
                    if (occupied == LineLength - 1) winningReplies.Add(empty);
                }
                return score + ThreatValue * winningReplies.Count * winningReplies.Count;
            }

            foreach (Vector2Int direction in Directions)
            {
                Vector2Int start = cell;
                for (int offset = 0; offset < LineLength; offset++)
                {
                    if (offset > 0 && (!TryStep(start, -direction, out start) || start == cell)) break;
                    if (!TryScoreWindow(start, direction, cell, mark, expired, out int occupied, out Vector2Int empty)) continue;
                    score += 1L << (2 * (occupied - 1));
                    if (occupied == LineLength - 1) winningReplies.Add(empty);
                }
            }
            // Separate winning squares give the opponent more than one threat to answer.
            return score + ThreatValue * winningReplies.Count * winningReplies.Count;
        }

        private static bool TryCountCubeLine(CubeTopology.Line line, Dictionary<Vector2Int, Mark> layout, Mark player,
            Vector2Int? placed, Vector2Int? expired, out int occupied, out Vector2Int empty)
        {
            occupied = 0;
            empty = default;
            for (int i = 0; i < CubeTopology.Size; i++)
            {
                Vector2Int cell = line[i];
                if (cell == placed) occupied++;
                else if (cell == expired || !layout.TryGetValue(cell, out Mark existing)) empty = cell;
                else if (existing == player) occupied++;
                else return false;
            }
            return true;
        }

        private bool TryScoreWindow(Vector2Int start, Vector2Int direction, Vector2Int played, Mark mark,
            Vector2Int? expired, out int occupied, out Vector2Int empty)
        {
            occupied = 0;
            empty = default;
            Vector2Int cell = start;
            for (int i = 0; i < LineLength; i++)
            {
                if (i > 0 && (!TryStep(cell, direction, out cell) || cell == start)) return false;
                Mark existing = cell == played ? mark : cell == expired ? Mark.Empty : At(cell);
                if (existing == mark) occupied++;
                else if (existing == Mark.Empty) empty = cell;
                else return false;
            }
            return true;
        }

        private long Distance(Vector2Int from, Vector2Int to)
        {
            long dx = Math.Abs((long)from.x - to.x);
            long dy = Math.Abs((long)from.y - to.y);
            if (Shape == BoardShape.Cube)
                return CubeTopology.FaceOf(from) == CubeTopology.FaceOf(to)
                    ? Math.Max(dx, dy) : CubeTopology.Size + Math.Abs(from.x - 1) + Math.Abs(from.y % CubeTopology.Size - 1);
            if (!IsInfinite && Shape != BoardShape.Plane) dx = Math.Min(dx, Width - dx);
            if (Shape == BoardShape.Torus) dy = Math.Min(dy, Height - dy);
            return Math.Max(dx, dy);
        }

        private Mark NextTurn(Mark mark) => (Mark)((int)mark % ParticipantCount + 1);

        private IEnumerable<Vector2Int> Candidates()
        {
            if (!IsInfinite)
            {
                for (int y = 0; y < RowCount; y++)
                for (int x = 0; x < Width; x++)
                    yield return new Vector2Int(x, y);
                yield break;
            }

            var seen = new HashSet<Vector2Int>();
            foreach (Vector2Int occupied in marks.Keys)
            foreach (Vector2Int direction in Directions)
            {
                // Every immediate win or block borders an existing mark.
                Vector2Int next = occupied + direction;
                if (seen.Add(next)) yield return next;
                next = occupied - direction;
                if (seen.Add(next)) yield return next;
            }
        }

        private bool HasLine(Vector2Int origin, Mark mark, List<Vector2Int> line = null, Vector2Int? expired = null)
        {
            if (Shape == BoardShape.Cube)
            {
                line?.Clear();
                foreach (CubeTopology.Line candidate in CubeTopology.LinesThrough(origin))
                {
                    if (!TryCountCubeLine(candidate, marks, mark, origin, expired, out int occupied, out _) ||
                        occupied != LineLength) continue;
                    line?.Add(candidate.First);
                    line?.Add(candidate.Middle);
                    line?.Add(candidate.Last);
                    return true;
                }
                return false;
            }

            foreach (Vector2Int direction in Directions)
            {
                line?.Clear();
                line?.Add(origin);
                int count = 1;
                Vector2Int forwardEnd = origin;
                while (count < LineLength && TryStep(forwardEnd, direction, out Vector2Int next)
                       && next != origin && next != expired && At(next) == mark)
                {
                    forwardEnd = next;
                    count++;
                    line?.Add(next);
                }

                // On a cycle the reverse scan first overlaps the forward run at its endpoint.
                Vector2Int reverseEnd = origin;
                while (count < LineLength && TryStep(reverseEnd, -direction, out Vector2Int previous)
                       && previous != forwardEnd && previous != expired && At(previous) == mark)
                {
                    reverseEnd = previous;
                    count++;
                    line?.Add(previous);
                }

                if (count == LineLength) return true;
            }

            line?.Clear();
            return false;
        }

        private bool Contains(Vector2Int cell) => IsInfinite ||
            (cell.x >= 0 && cell.x < Width && cell.y >= 0 && cell.y < RowCount);

        private bool TryStep(Vector2Int from, Vector2Int direction, out Vector2Int next)
        {
            next = from + direction;
            if (!IsInfinite && Shape != BoardShape.Plane)
            {
                if (next.x < 0) next.x = Width - 1;
                else if (next.x >= Width) next.x = 0;
            }
            if (Shape == BoardShape.Torus)
            {
                if (next.y < 0) next.y = Height - 1;
                else if (next.y >= Height) next.y = 0;
            }
            return Contains(next);
        }
    }
}
