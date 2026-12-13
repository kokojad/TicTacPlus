using System;
using TicTacPlus.Tactics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TopologyStarter
{
    public sealed class StarterUI : MonoBehaviour
    {
        private static readonly string[] Shapes = { "Плоскость", "Цилиндр", "Тор", "Конус", "Бесконечное поле", "Кубик Рубика" };
        private static readonly string[] Signs = { "", "X", "O", "△" };
        private static readonly string[] DifficultyNames = { "Лёгкая", "Средняя", "Сложная" };
        private static readonly Color VictoryColor = new Color32(113, 239, 202, 255);
        private static readonly Color DefeatColor = new Color32(255, 164, 157, 255);
        private static readonly string[] ShapeHints =
        {
            "Обычное поле с четырьмя краями.",
            "Левый и правый края соединены.",
            "Края соединены по обеим осям.",
            "Каждый ряд замкнут в кольцо. Вершина вне поля.",
            "Перемещайте камеру, чтобы открыть новые клетки.",
            "Линии продолжаются через рёбра. Перед знаком можно повернуть одну грань."
        };

        [SerializeField] private BoardPreview board;
        [SerializeField] private BoardCamera boardCamera;
        [SerializeField] private ResultPopup resultPopup;
        [SerializeField] private Text shapeLabel, modeLabel, participantLabel, difficultyLabel, rulesLabel;
        [SerializeField] private Text widthLabel, heightLabel, lineLabel, lifetimeLabel;
        [SerializeField] private Text previewStatus, hintLabel, matchStatus, resultDetails, matchDetails, opponentName, thirdPlayerName, cameraHint;
        [SerializeField] private Outline crossActive, ringActive, triangleActive;
        [SerializeField] private GameObject settingsPanel, matchPanel, widthRow, heightRow, lifetimeRow;
        [SerializeField] private RectTransform difficultyRow, rulesOptions, boardOptions;
        [SerializeField] private Button shapeButton, modeButton, participantButton, difficultyButton, rulesButton;
        [SerializeField] private Button startButton, resetButton, settingsButton, tacticsButton;
        [SerializeField] private Button widthMinus, widthPlus, heightMinus, heightPlus, lineMinus, linePlus, lifetimeMinus, lifetimePlus;

        public BoardShape Shape { get; private set; } = BoardShape.Cylinder;
        public bool VersusBot { get; private set; }
        public BotDifficulty Difficulty { get; private set; } = BotDifficulty.Normal;
        public int ParticipantCount { get; private set; } = MatchRules.MinParticipants;
        public int Width { get; private set; } = 8;
        public int Height { get; private set; } = 5;
        public int LineLength => Shape == BoardShape.Cube ? CubeTopology.Size : lineLength;
        public int MarkLifetime => useExpiringMarks && Shape != BoardShape.Infinite
            ? Mathf.Max(LineLength, preferredLifetime) : 0;

        public bool IsMatchActive { get; private set; }
        public BoardPreview Board => board;
        public Camera View => boardCamera.View;
        private bool HasThirdPlayer => ParticipantCount == MatchRules.MaxParticipants;
        private bool useExpiringMarks;
        private int lineLength = MatchRules.MinLine;
        private int preferredLifetime = MatchRules.MinLine;
        private Color turnColor;
        private Vector2 resetPosition, settingsPosition;

        // The board and its cell list are ready when these events are raised.
        public event Action PreviewChanged;
        public event Action StartRequested;
        public event Action ResetRequested;
        public event Action MatchExited;

        private void Awake()
        {
            turnColor = matchStatus.color;
            resetPosition = ((RectTransform)resetButton.transform).anchoredPosition;
            settingsPosition = ((RectTransform)settingsButton.transform).anchoredPosition;
            shapeButton.onClick.AddListener(() =>
            {
                Shape = (BoardShape)(((int)Shape + 1) % Shapes.Length);
                RefreshPreview();
            });
            modeButton.onClick.AddListener(() =>
            {
                VersusBot = !VersusBot;
                RefreshLabels();
                PreviewChanged?.Invoke();
            });
            participantButton.onClick.AddListener(() =>
            {
                ParticipantCount = HasThirdPlayer ? MatchRules.MinParticipants : MatchRules.MaxParticipants;
                RefreshLabels();
                PreviewChanged?.Invoke();
            });
            difficultyButton.onClick.AddListener(() =>
            {
                Difficulty = (BotDifficulty)(((int)Difficulty + 1) % DifficultyNames.Length);
                RefreshLabels();
                PreviewChanged?.Invoke();
            });
            rulesButton.onClick.AddListener(() =>
            {
                useExpiringMarks = !useExpiringMarks;
                RefreshLabels();
                PreviewChanged?.Invoke();
            });
            widthMinus.onClick.AddListener(() => ChangeSize(-1, 0));
            widthPlus.onClick.AddListener(() => ChangeSize(1, 0));
            heightMinus.onClick.AddListener(() => ChangeSize(0, -1));
            heightPlus.onClick.AddListener(() => ChangeSize(0, 1));
            lineMinus.onClick.AddListener(() => ChangeLine(-1));
            linePlus.onClick.AddListener(() => ChangeLine(1));
            lifetimeMinus.onClick.AddListener(() => ChangeLifetime(-1));
            lifetimePlus.onClick.AddListener(() => ChangeLifetime(1));
            startButton.onClick.AddListener(() => BeginMatch(StartRequested));
            resetButton.onClick.AddListener(() => BeginMatch(ResetRequested));
            resultPopup.RestartRequested += () => BeginMatch(ResetRequested);
            settingsButton.onClick.AddListener(ReturnToSettings);
            tacticsButton.onClick.AddListener(() => SceneManager.LoadScene(TacticsGame.SceneName));
        }

        private void Start() => RefreshPreview();

        public void SetTurn(Mark turn)
        {
            HighlightPlayer(turn);
            matchStatus.color = turnColor;
            resultDetails.gameObject.SetActive(false);
            SetStatus($"Ход: {Signs[(int)turn]}");
        }

        public void SetResult(Mark winner, bool simultaneousWin = false)
        {
            HighlightPlayer(winner);
            bool defeat = VersusBot && winner != Mark.Empty && winner != Mark.Cross;
            resultDetails.gameObject.SetActive(defeat);
            if (defeat) resultDetails.text = $"Победил бот {Signs[(int)winner]}";
            matchStatus.color = defeat ? DefeatColor : winner == Mark.Empty ? turnColor : VictoryColor;

            string title = winner switch
            {
                Mark.Empty => "Ничья",
                _ when defeat => "Поражение",
                _ when !VersusBot => $"Победа {Signs[(int)winner]}",
                _ => "Победа"
            };
            string description = winner == Mark.Empty
                ? (simultaneousWin ? "Поворот собрал линии у нескольких игроков" : "На поле не осталось свободных клеток")
                : defeat ? resultDetails.text : $"Собрано {LineLength} в ряд";
            SetStatus(title);
            resultPopup.Show(title, description, matchStatus.color);
        }

        private void HighlightPlayer(Mark mark)
        {
            crossActive.enabled = mark == Mark.Cross;
            ringActive.enabled = mark == Mark.Ring;
            triangleActive.enabled = mark == Mark.Triangle;
        }

        public void SetStatus(string message)
        {
            Text status = IsMatchActive ? matchStatus : previewStatus;
            status.text = message;
        }

        private void BeginMatch(Action requested)
        {
            resultPopup.Close();
            IsMatchActive = true;
            settingsPanel.SetActive(false);
            matchPanel.SetActive(true);
            tacticsButton.gameObject.SetActive(false);
            UpdatePlayerCards();
            string size = Shape switch
            {
                BoardShape.Infinite => "",
                BoardShape.Cube => " · 6 граней 3 × 3",
                _ => $" · {Width} × {Height}"
            };
            matchDetails.text = $"{Shapes[(int)Shape]}{size}\nЦель: {LineLength} в ряд";
            if (Shape == BoardShape.Cube) matchDetails.text += ", в том числе через рёбра";
            if (VersusBot) matchDetails.text += $"\nСложность — {DifficultyNames[(int)Difficulty].ToLowerInvariant()}";
            if (MarkLifetime > 0) matchDetails.text += $"\nХодов на знак — {MarkLifetime}";
            RebuildBoard();
            SetTurn(Mark.Cross);
            requested?.Invoke();
        }

        private void UpdatePlayerCards()
        {
            opponentName.text = VersusBot ? (HasThirdPlayer ? "Бот 1" : "Бот") : "Игрок 2";
            thirdPlayerName.text = VersusBot ? "Бот 2" : "Игрок 3";
            triangleActive.gameObject.SetActive(HasThirdPlayer);

            var trianglePosition = ((RectTransform)triangleActive.transform).anchoredPosition;
            var ringPosition = ((RectTransform)ringActive.transform).anchoredPosition;
            Vector2 offset = HasThirdPlayer ? Vector2.up * (trianglePosition.y - ringPosition.y) : Vector2.zero;
            ((RectTransform)resetButton.transform).anchoredPosition = resetPosition + offset;
            ((RectTransform)settingsButton.transform).anchoredPosition = settingsPosition + offset;
        }

        private void ReturnToSettings()
        {
            resultPopup.Close();
            IsMatchActive = false;
            matchPanel.SetActive(false);
            settingsPanel.SetActive(true);
            tacticsButton.gameObject.SetActive(true);
            MatchExited?.Invoke();
            RefreshPreview();
        }

        private void ChangeSize(int dx, int dy)
        {
            Width = Mathf.Clamp(Width + dx, MatchRules.MinSize, MatchRules.MaxWidth);
            Height = Mathf.Clamp(Height + dy, MatchRules.MinSize, MatchRules.MaxHeight);
            RefreshPreview();
        }

        private void ChangeLine(int delta)
        {
            if (Shape == BoardShape.Cube) return;
            lineLength += delta;
            ClampLine();
            RefreshLabels();
            PreviewChanged?.Invoke();
        }

        private void ChangeLifetime(int delta)
        {
            preferredLifetime = Mathf.Clamp(MarkLifetime + delta, LineLength, MatchRules.MaxMarkLifetime);
            RefreshLabels();
            PreviewChanged?.Invoke();
        }

        private void ClampLine()
        {
            if (Shape != BoardShape.Cube)
                lineLength = Mathf.Clamp(lineLength, MatchRules.MinLine, MatchRules.LineLimit(Shape, Width, Height));
        }

        private void RefreshPreview()
        {
            ClampLine();
            RefreshLabels();
            RebuildBoard();
            SetStatus("Предпросмотр поля");
            PreviewChanged?.Invoke();
        }

        private void RebuildBoard()
        {
            boardCamera.Frame(Shape, Width, Height);
            board.Show(Shape, Width, Height, View);
        }

        public void FocusCubeFace(int face) => boardCamera.FocusCubeFace(face);

        private void RefreshLabels()
        {
            shapeLabel.text = Shapes[(int)Shape];
            participantLabel.text = ParticipantCount.ToString();
            modeLabel.text = VersusBot
                ? (HasThirdPlayer ? "Против двух ботов" : "Против бота")
                : (HasThirdPlayer ? "Три игрока" : "Два игрока");
            difficultyRow.gameObject.SetActive(VersusBot);
            difficultyLabel.text = DifficultyNames[(int)Difficulty];
            bool finite = Shape != BoardShape.Infinite;
            int lifetime = MarkLifetime;
            UpdateRuleOptions(finite, lifetime);
            widthLabel.text = Width.ToString();
            heightLabel.text = Height.ToString();
            lineLabel.text = LineLength.ToString();
            hintLabel.text = ShapeHints[(int)Shape];
            bool editableSize = finite && Shape != BoardShape.Cube;
            widthRow.SetActive(editableSize);
            heightRow.SetActive(editableSize);
            widthMinus.interactable = Width > MatchRules.MinSize;
            widthPlus.interactable = Width < MatchRules.MaxWidth;
            heightMinus.interactable = Height > MatchRules.MinSize;
            heightPlus.interactable = Height < MatchRules.MaxHeight;
            lineMinus.interactable = LineLength > MatchRules.MinLine;
            linePlus.interactable = LineLength < MatchRules.LineLimit(Shape, Width, Height);
            cameraHint.text = finite
                ? "ЛКМ — ход  ·  ПКМ — вращать  ·  СКМ — перемещать  ·  Колесо — масштаб"
                : "ЛКМ — ход  ·  СКМ — перемещать  ·  Колесо — масштаб";
        }

        private void UpdateRuleOptions(bool finite, int lifetime)
        {
            bool expiring = lifetime > 0;
            rulesOptions.gameObject.SetActive(finite);
            rulesLabel.text = expiring ? "Исчезающие" : "Обычные";
            lifetimeRow.SetActive(expiring);
            lifetimeLabel.text = lifetime.ToString();
            lifetimeMinus.interactable = lifetime > LineLength;
            lifetimePlus.interactable = lifetime < MatchRules.MaxMarkLifetime;

            float rowStep = difficultyRow.sizeDelta.y + 8;
            float offset = VersusBot ? rowStep : 0;
            rulesOptions.anchoredPosition = Vector2.down * offset;
            if (finite) offset += rowStep;
            if (expiring) offset += rowStep;
            if (Shape == BoardShape.Cube) offset -= 120;
            boardOptions.anchoredPosition = Vector2.down * offset;
        }
    }
}
