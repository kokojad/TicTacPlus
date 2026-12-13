using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TopologyStarter
{
    [RequireComponent(typeof(StarterUI), typeof(AchievementView))]
    [RequireComponent(typeof(CubeControls))]
    public sealed class MatchController : MonoBehaviour
    {
        private StarterUI ui;
        private AchievementProgress achievements;
        private CubeControls cubeControls;
        private MatchRules match;
        private Coroutine botTurns, humanRotation;
        private bool turningCube;
        private int turningFace;
        private bool IsBotTurn => ui.VersusBot && match != null &&
            match.Result == MatchResult.InProgress && match.Turn != Mark.Cross;

        private void Awake()
        {
            ui = GetComponent<StarterUI>();
            achievements = GetComponent<AchievementView>().Progress;
            cubeControls = GetComponent<CubeControls>();
        }

        private void OnEnable()
        {
            ui.StartRequested += BeginMatch;
            ui.ResetRequested += BeginMatch;
            ui.MatchExited += ExitMatch;
            ui.Board.CellShown += DrawCell;
            cubeControls.FaceChanged += FocusCubeFace;
            cubeControls.TurnRequested += RequestCubeTurn;
        }

        private void OnDisable()
        {
            ui.StartRequested -= BeginMatch;
            ui.ResetRequested -= BeginMatch;
            ui.MatchExited -= ExitMatch;
            ui.Board.CellShown -= DrawCell;
            cubeControls.FaceChanged -= FocusCubeFace;
            cubeControls.TurnRequested -= RequestCubeTurn;
            ExitMatch();
        }

        private void Update()
        {
            if (match == null || match.Result != MatchResult.InProgress || IsBotTurn || turningCube ||
                !Input.GetMouseButtonDown(0))
                return;

            Camera view = ui.View;
            if (!view.pixelRect.Contains(Input.mousePosition) ||
                (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
                return;

            Physics.SyncTransforms();
            Ray ray = view.ScreenPointToRay(Input.mousePosition);
            if (!Physics.Raycast(ray, out RaycastHit hit, view.farClipPlane)) return;
            StarterCell cell = hit.collider.GetComponentInParent<StarterCell>();
            if (cell != null) TryHumanMove(cell.Coordinate);
        }

        private void BeginMatch()
        {
            ExitMatch();
            match = new MatchRules(ui.Shape, ui.Width, ui.Height, ui.LineLength, ui.ParticipantCount, ui.MarkLifetime);
            achievements.BeginMatch();
            cubeControls.Show(match.Shape == BoardShape.Cube, match.ParticipantCount == 3);
            RefreshCubeControls();
        }

        private void ExitMatch()
        {
            if (botTurns != null)
            {
                StopCoroutine(botTurns);
                botTurns = null;
            }
            if (humanRotation != null)
            {
                StopCoroutine(humanRotation);
                humanRotation = null;
            }
            turningCube = false;
            if (cubeControls != null) cubeControls.Show(false);
            if (ui != null && ui.Board != null) ui.Board.SelectCubeFace(0, false);
            match = null;
        }

        private bool TryHumanMove(Vector2Int coordinate)
        {
            if (match == null || IsBotTurn || turningCube || !Play(coordinate)) return false;
            if (IsBotTurn) botTurns = StartCoroutine(PlayBots(coordinate));
            return true;
        }

        private IEnumerator PlayBots(Vector2Int lastMove)
        {
            while (IsBotTurn)
            {
                yield return new WaitForSecondsRealtime(.32f);
                if (match.TryChooseBotFace(out int face, out bool clockwise, ui.Difficulty) &&
                    match.TryRotateFace(face, clockwise))
                {
                    yield return AnimateCubeTurn(face, clockwise);
                    if (!IsBotTurn) break;
                    lastMove = CubeTopology.RotateCell(lastMove, face, clockwise);
                }
                if (!match.TryChooseBotMove(lastMove, out Vector2Int move, ui.Difficulty) || !Play(move)) break;
                lastMove = move;
            }
            botTurns = null;
        }

        private void FocusCubeFace(int face)
        {
            if (match == null || turningCube) return;
            ui.FocusCubeFace(face);
            RefreshCubeControls();
        }

        private void RequestCubeTurn(bool clockwise)
        {
            if (match == null || IsBotTurn || turningCube || !match.TryRotateFace(cubeControls.Face, clockwise))
                return;
            humanRotation = StartCoroutine(AnimateCubeTurn(cubeControls.Face, clockwise));
        }

        private IEnumerator AnimateCubeTurn(int face, bool clockwise)
        {
            turningCube = true;
            turningFace = face;
            RefreshCubeControls();
            yield return ui.Board.AnimateCubeFace(face, clockwise);
            turningCube = false;
            humanRotation = null;
            ShowMatchState();
        }

        private void RefreshCubeControls()
        {
            if (match.Shape != BoardShape.Cube) return;
            bool humanTurn = match.Result == MatchResult.InProgress && !IsBotTurn && !turningCube;
            bool bot = ui.VersusBot && match.Turn != Mark.Cross;
            string hint = turningCube ? (bot ? "Бот поворачивает грань…" : "Грань поворачивается…")
                : humanTurn ? (match.CanRotateFace ? "Один поворот перед знаком" : "Теперь поставь знак") : "";
            cubeControls.SetState(humanTurn, humanTurn && match.CanRotateFace, hint, turningCube ? turningFace : (int?)null);
            ui.Board.SelectCubeFace(cubeControls.Face, humanTurn);
        }

        private bool Play(Vector2Int coordinate)
        {
            bool humanCross = ui.VersusBot && match.Turn == Mark.Cross;
            bool checkDefense = humanCross && achievements.NeedsBlocks;
            bool blocksRing = checkDefense && match.IsWinningMove(coordinate, Mark.Ring);
            bool blocksTriangle = checkDefense && match.ParticipantCount == 3 && match.IsWinningMove(coordinate, Mark.Triangle);
            if (!match.TryPlay(coordinate)) return false;
            if (humanCross)
            {
                bool defended = (blocksRing && !match.HasWinningMove(Mark.Ring)) ||
                    (blocksTriangle && !match.HasWinningMove(Mark.Triangle));
                achievements.RecordPlacement(match, coordinate, defended);
            }
            if (ui.Board.TryGetCell(coordinate, out StarterCell cell))
            {
                Mark placed = match.At(coordinate);
                cell.SetMark(ui.Board.PrefabFor(placed), placed);
            }
            if (match.LastExpiredCell is Vector2Int expired && ui.Board.TryGetCell(expired, out StarterCell oldCell))
                oldCell.FadeMark();

            ShowMatchState();
            return true;
        }

        private void ShowMatchState()
        {
            RefreshCubeControls();
            if (match.Result == MatchResult.InProgress)
            {
                ui.SetTurn(match.Turn);
                return;
            }

            for (int i = 0; i < match.WinningCells.Count; i++)
            {
                if (!ui.Board.TryGetCell(match.WinningCells[i], out StarterCell winningCell)) continue;
                DrawCell(winningCell);
                winningCell.PulseWin(i * .055f);
            }

            if (ui.VersusBot) achievements.RecordResult(match);
            ui.SetResult(match.Winner, match.SimultaneousWin);
        }

        private void DrawCell(StarterCell cell)
        {
            Mark mark = match?.At(cell.Coordinate) ?? Mark.Empty;
            cell.SetMark(ui.Board.PrefabFor(mark));
            bool highlighted = false;
            if (match != null)
            {
                foreach (Vector2Int coordinate in match.WinningCells)
                {
                    if (coordinate != cell.Coordinate) continue;
                    highlighted = true;
                    break;
                }
            }
            cell.SetHighlighted(highlighted);
        }
    }
}
