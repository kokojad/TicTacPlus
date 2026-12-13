using System;
using System.Collections.Generic;
using UnityEngine;

namespace TopologyStarter
{
    internal static class CubeTopology
    {
        public const int Size = 3;
        public const int FaceCount = 6;

        private static readonly Vector3Int[] Normals =
        {
            Vector3Int.back, Vector3Int.right, Vector3Int.forward,
            Vector3Int.left, Vector3Int.up, Vector3Int.down
        };

        private static readonly Vector2Int[] LineDirections =
        {
            Vector2Int.right, Vector2Int.up, Vector2Int.one, new Vector2Int(1, -1)
        };
        private static readonly List<Line>[] LinesByCell = new List<Line>[Size * Size * FaceCount];
        public static IReadOnlyList<Line> Lines { get; }

        static CubeTopology()
        {
            for (int i = 0; i < LinesByCell.Length; i++) LinesByCell[i] = new List<Line>();
            var lines = new List<Line>();
            for (int y = 0; y < Size * FaceCount; y++)
            for (int x = 0; x < Size; x++)
            {
                var middle = new Vector2Int(x, y);
                foreach (Vector2Int direction in LineDirections)
                {
                    if (!StepAcrossEdge(middle, -direction, out Vector2Int first) ||
                        !StepAcrossEdge(middle, direction, out Vector2Int last)) continue;
                    var line = new Line(first, middle, last);
                    lines.Add(line);
                    LinesByCell[Index(first)].Add(line);
                    LinesByCell[Index(middle)].Add(line);
                    LinesByCell[Index(last)].Add(line);
                }
            }
            Lines = lines;
        }

        public readonly struct Line
        {
            public readonly Vector2Int First, Middle, Last;

            public Line(Vector2Int first, Vector2Int middle, Vector2Int last)
            {
                First = first;
                Middle = middle;
                Last = last;
            }

            public Vector2Int this[int index] => index == 0 ? First : index == 1 ? Middle : Last;
        }

        public static Vector3Int Normal(int face) => Normals[face];
        public static Vector3Int Up(int face) => face == 4 ? Vector3Int.forward
            : face == 5 ? Vector3Int.back : Vector3Int.up;

        public static int FaceOf(Vector2Int cell) => cell.y / Size;
        public static Vector2Int Cell(int face, int x, int row) => new Vector2Int(x, face * Size + row);
        public static int Index(Vector2Int cell) => cell.y * Size + cell.x;
        public static IReadOnlyList<Line> LinesThrough(Vector2Int cell) => LinesByCell[Index(cell)];

        public static bool IsCell(Vector2Int cell) =>
            cell.x >= 0 && cell.x < Size && cell.y >= 0 && cell.y < Size * FaceCount;

        public static Vector3Int Position(Vector2Int cell)
        {
            int face = FaceOf(cell);
            Vector3Int normal = Normal(face);
            Vector3Int up = Up(face);
            return normal + (cell.x - 1) * Cross(up, normal) + (cell.y % Size - 1) * up;
        }

        public static bool OnLayer(Vector3Int position, int face) => Dot(position, Normal(face)) == 1;

        public static Vector3Int RotatePoint(Vector3Int point, int face, bool clockwise)
        {
            Vector3Int axis = Normal(face);
            Vector3Int tangent = clockwise ? Cross(axis, point) : Cross(point, axis);
            return Dot(point, axis) * axis + tangent;
        }

        public static Vector2Int RotateCell(Vector2Int cell, int face, bool clockwise)
        {
            Vector3Int position = Position(cell);
            if (!OnLayer(position, face)) return cell;
            Vector3Int normal = RotatePoint(Normal(FaceOf(cell)), face, clockwise);
            position = RotatePoint(position, face, clockwise);
            return FromSurface(position, normal);
        }

        private static bool StepAcrossEdge(Vector2Int cell, Vector2Int step, out Vector2Int neighbor)
        {
            int face = FaceOf(cell);
            int x = cell.x + step.x;
            int row = cell.y % Size + step.y;
            bool crossesColumn = x < 0 || x >= Size;
            bool crossesRow = row < 0 || row >= Size;
            if (!crossesColumn && !crossesRow)
            {
                neighbor = Cell(face, x, row);
                return true;
            }

            // A line through the exact corner has no unique next face to unfold.
            if (crossesColumn && crossesRow)
            {
                neighbor = default;
                return false;
            }

            Vector3Int up = Up(face);
            Vector3Int right = Cross(up, Normal(face));
            Vector3Int normal = crossesColumn ? step.x * right : step.y * up;
            Vector3Int alongEdge = crossesColumn ? step.y * up : step.x * right;
            neighbor = FromSurface(Position(cell) + alongEdge, normal);
            return true;
        }

        private static Vector2Int FromSurface(Vector3Int position, Vector3Int normal)
        {
            int destination = Array.IndexOf(Normals, normal);
            Vector3Int up = Up(destination);
            return Cell(destination, Dot(position, Cross(up, normal)) + 1, Dot(position, up) + 1);
        }

        private static int Dot(Vector3Int a, Vector3Int b) => a.x * b.x + a.y * b.y + a.z * b.z;

        private static Vector3Int Cross(Vector3Int a, Vector3Int b) => new Vector3Int(
            a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    }
}
