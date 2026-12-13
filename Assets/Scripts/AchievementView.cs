using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace TopologyStarter
{
    public sealed class AchievementView : MonoBehaviour
    {
        [SerializeField] private Button openButton, closeButton;
        [SerializeField] private GameObject gallery, toast;
        [SerializeField] private Text[] progressLabels;
        [SerializeField] private Image[] icons;
        [SerializeField] private Text toastName;
        [SerializeField] private Image toastIcon;

        private static readonly Color LockedTint = new Color(.72f, .78f, .84f);
        private readonly Queue<AchievementDefinition> notifications = new Queue<AchievementDefinition>();
        private Coroutine notificationRoutine;
        private CanvasGroup toastAppearance;
        private Vector3 toastScale;

        public AchievementProgress Progress { get; } = new AchievementProgress();

        private void Awake()
        {
            if (!toast.TryGetComponent(out toastAppearance)) toastAppearance = toast.AddComponent<CanvasGroup>();
            toastScale = toast.transform.localScale;
            openButton.onClick.AddListener(Open);
            closeButton.onClick.AddListener(Close);
            Progress.Unlocked += Notify;
        }

        private void OnDestroy() => Progress.Unlocked -= Notify;

        private void Update()
        {
            if (gallery.activeSelf && Input.GetKeyDown(KeyCode.Escape)) Close();
        }

        private void Open()
        {
            for (int i = 0; i < progressLabels.Length; i++)
            {
                AchievementDefinition achievement = AchievementProgress.All[i];
                progressLabels[i].text = Progress.DisplayProgress(achievement);
                icons[i].color = Progress.ProgressOf(achievement.Id) >= achievement.Goal ? Color.white : LockedTint;
            }
            gallery.SetActive(true);
            closeButton.Select();
        }

        private void Close()
        {
            gallery.SetActive(false);
            openButton.Select();
        }

        private void Notify(AchievementDefinition achievement)
        {
            notifications.Enqueue(achievement);
            if (notificationRoutine == null)
                notificationRoutine = StartCoroutine(ShowNotifications());
        }

        private IEnumerator ShowNotifications()
        {
            toast.SetActive(true);
            while (notifications.Count > 0)
            {
                AchievementDefinition achievement = notifications.Dequeue();
                toastName.text = achievement.Name;
                toastIcon.sprite = icons[(int)achievement.Id].sprite;
                toastAppearance.alpha = 0;
                toast.transform.localScale = toastScale * .94f;
                yield return UiMotion.Animate(toastAppearance, toast.transform, toastScale, 1, .20f);
                yield return new WaitForSecondsRealtime(2.6f);
                yield return UiMotion.Animate(toastAppearance, toast.transform, toastScale * .98f, 0, .20f);
            }
            toast.SetActive(false);
            notificationRoutine = null;
        }
    }
}
