using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TopologyStarter
{
    public sealed class ResultPopup : MonoBehaviour
    {
        [SerializeField] private Text title, details;
        [SerializeField] private Button closeButton, restartButton;

        private CanvasGroup appearance;
        private Transform dialog;
        private Vector3 dialogScale;
        private Coroutine opening;

        public event Action RestartRequested;

        private void Awake()
        {
            if (!TryGetComponent(out appearance)) appearance = gameObject.AddComponent<CanvasGroup>();
            dialog = title.transform.parent;
            dialogScale = dialog.localScale;
            closeButton.onClick.AddListener(Close);
            restartButton.onClick.AddListener(() => RestartRequested?.Invoke());
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) Close();
        }

        public void Show(string message, string description, Color color)
        {
            title.text = message;
            title.color = color;
            details.text = description;
            gameObject.SetActive(true);
            if (opening != null) StopCoroutine(opening);
            appearance.alpha = 0;
            dialog.localScale = dialogScale * .92f;
            opening = StartCoroutine(UiMotion.Animate(appearance, dialog, dialogScale, 1, .22f));
            closeButton.Select();
        }

        public void Close()
        {
            if (!gameObject.activeSelf) return;

            if (opening != null) StopCoroutine(opening);
            opening = null;
            var events = EventSystem.current;
            var selected = events?.currentSelectedGameObject;
            if (selected != null && selected.transform.IsChildOf(transform))
                events.SetSelectedGameObject(null);
            gameObject.SetActive(false);
        }
    }
}
