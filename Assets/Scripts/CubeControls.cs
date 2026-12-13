using System;
using UnityEngine;
using UnityEngine.UI;

namespace TopologyStarter
{
    public sealed class CubeControls : MonoBehaviour
    {
        private static readonly string[] Names =
            { "Передняя", "Правая", "Задняя", "Левая", "Верхняя", "Нижняя" };

        [SerializeField] private RectTransform panel;
        [SerializeField] private Button nextFace, clockwise, counterclockwise;
        [SerializeField] private Text faceLabel, hint;

        public int Face { get; private set; }
        public event Action<int> FaceChanged;
        public event Action<bool> TurnRequested;

        private void Awake()
        {
            nextFace.onClick.AddListener(() =>
            {
                Face = (Face + 1) % CubeTopology.FaceCount;
                faceLabel.text = Names[Face];
                FaceChanged?.Invoke(Face);
            });
            clockwise.onClick.AddListener(() => TurnRequested?.Invoke(true));
            counterclockwise.onClick.AddListener(() => TurnRequested?.Invoke(false));
        }

        public void Show(bool visible, bool thirdPlayer = false)
        {
            panel.gameObject.SetActive(visible);
            if (!visible) return;
            panel.anchoredPosition = thirdPlayer ? Vector2.down * 90 : Vector2.zero;
            Face = 0;
            faceLabel.text = Names[Face];
        }

        public void SetState(bool canSelect, bool canTurn, string message, int? movingFace = null)
        {
            nextFace.interactable = canSelect;
            clockwise.interactable = counterclockwise.interactable = canTurn;
            faceLabel.text = Names[movingFace ?? Face];
            hint.text = message;
        }
    }
}
