using System.Collections;
using UnityEngine;

namespace TopologyStarter
{
    internal static class UiMotion
    {
        public static IEnumerator Animate(CanvasGroup group, Transform content, Vector3 scale, float alpha, float duration)
        {
            float startingAlpha = group.alpha;
            Vector3 startingScale = content.localScale;
            for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                float t = Mathf.SmoothStep(0, 1, elapsed / duration);
                group.alpha = Mathf.Lerp(startingAlpha, alpha, t);
                content.localScale = Vector3.Lerp(startingScale, scale, t);
                yield return null;
            }
            group.alpha = alpha;
            content.localScale = scale;
        }
    }
}
