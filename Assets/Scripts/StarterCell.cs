using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopologyStarter
{
    public sealed class StarterCell : MonoBehaviour
    {
        private static readonly int ColorProperty = Shader.PropertyToID("_Color");
        private static readonly Vector3[] Circle = CreateCircle();
        private static Material effectMaterial;

        [SerializeField] private Transform markAnchor;
        [SerializeField] private MeshRenderer tile;
        [SerializeField] private Material highlightMaterial;

        private Material normalMaterial;
        private GameObject currentPrefab;
        private GameObject mark;
        private GameObject fadingMark;
        private Vector3 markScale;
        private LineRenderer ripple;
        private Coroutine markMotion, winPulse;
        private MaterialPropertyBlock tint;
        public Vector2Int Coordinate { get; private set; }
        public Transform MarkAnchor => markAnchor;

        internal void Relocate(Vector2Int coordinate) => Coordinate = coordinate;

        internal void SetBaseMaterial(Material material)
        {
            normalMaterial = material;
            tile.sharedMaterial = material;
        }

        public void ConfigureVisuals(Transform anchor, MeshRenderer renderer, Material highlight)
        {
            markAnchor = anchor;
            tile = renderer;
            highlightMaterial = highlight;
        }

        public void Initialize(Vector2Int coordinate, Vector2 size)
        {
            Coordinate = coordinate;
            if (normalMaterial == null) normalMaterial = tile.sharedMaterial;
            float depth = Mathf.Min(size.x, size.y);
            transform.localScale = new Vector3(size.x, size.y, depth);
            markAnchor.localScale = new Vector3(depth / size.x, depth / size.y, 1);
        }

        public void SetMark(GameObject prefab, Mark placed = Mark.Empty)
        {
            if (currentPrefab == prefab) return;
            StopMarkMotion();
            RemoveVisual(mark);
            currentPrefab = prefab;
            mark = prefab == null ? null : Instantiate(prefab, MarkAnchor, false);
            if (mark == null) return;
            markScale = mark.transform.localScale;
            if (placed != Mark.Empty)
                markMotion = StartCoroutine(AnimateArrival(EffectColor(placed)));
        }

        public void FadeMark()
        {
            if (mark == null) return;
            StopMarkMotion();
            fadingMark = mark;
            currentPrefab = mark = null;
            var renderers = fadingMark.GetComponentsInChildren<Renderer>();
            Color color = renderers.Length > 0 ? renderers[0].sharedMaterial.color : Color.white;
            foreach (Renderer renderer in renderers) renderer.sharedMaterial = EffectMaterial;
            markMotion = StartCoroutine(AnimateDeparture(renderers, color));
        }

        private static Material EffectMaterial => effectMaterial ??= Resources.Load<Material>("BoardEffect");

        private static Color EffectColor(Mark mark)
        {
            return mark switch
            {
                Mark.Cross => new Color(1f, .74f, .35f),
                Mark.Ring => new Color(.40f, 1f, .81f),
                _ => new Color(.81f, .66f, 1f)
            };
        }

        private IEnumerator AnimateArrival(Color color)
        {
            const float duration = .34f;
            color = Color.Lerp(color, Color.white, .18f);
            ripple = new GameObject("Move ripple").AddComponent<LineRenderer>();
            ripple.transform.SetParent(MarkAnchor, false);
            ripple.transform.localPosition = Vector3.forward * .065f;
            ripple.useWorldSpace = false;
            ripple.alignment = LineAlignment.TransformZ;
            ripple.loop = true;
            ripple.sharedMaterial = EffectMaterial;
            ripple.shadowCastingMode = ShadowCastingMode.Off;
            ripple.receiveShadows = false;
            ripple.positionCount = Circle.Length;
            ripple.SetPositions(Circle);
            float unit = Mathf.Min(MarkAnchor.lossyScale.x, MarkAnchor.lossyScale.y);

            for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                float t = elapsed / duration;
                float scale = t < .45f ? Mathf.SmoothStep(.55f, 1.09f, t / .45f)
                    : Mathf.SmoothStep(1.09f, 1, (t - .45f) / .55f);
                mark.transform.localScale = markScale * scale;
                ripple.transform.localScale = Vector3.one * Mathf.Lerp(.21f, .58f, 1 - (1 - t) * (1 - t));
                ripple.widthMultiplier = unit * Mathf.Lerp(.052f, .017f, t);
                color.a = .9f * (1 - t);
                ApplyTint(ripple, color);
                yield return null;
            }
            mark.transform.localScale = markScale;
            RemoveVisual(ripple.gameObject);
            ripple = null;
            markMotion = null;
        }

        private IEnumerator AnimateDeparture(Renderer[] renderers, Color color)
        {
            const float duration = .22f;
            for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                float t = elapsed / duration;
                fadingMark.transform.localScale = markScale * Mathf.SmoothStep(1, .52f, t);
                color.a = 1 - t;
                foreach (Renderer renderer in renderers) ApplyTint(renderer, color);
                yield return null;
            }
            RemoveVisual(fadingMark);
            fadingMark = null;
            markMotion = null;
        }

        private void ApplyTint(Renderer renderer, Color color)
        {
            tint ??= new MaterialPropertyBlock();
            tint.SetColor(ColorProperty, color);
            renderer.SetPropertyBlock(tint);
        }

        private static Vector3[] CreateCircle()
        {
            var points = new Vector3[32];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = 2 * Mathf.PI * i / points.Length;
                points[i] = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
            }
            return points;
        }

        private static void RemoveVisual(GameObject visual)
        {
            if (visual == null) return;
            visual.SetActive(false);
            Destroy(visual);
        }

        private void StopMarkMotion()
        {
            if (markMotion != null) StopCoroutine(markMotion);
            markMotion = null;
            if (mark != null) mark.transform.localScale = markScale;
            if (ripple != null) RemoveVisual(ripple.gameObject);
            ripple = null;
            RemoveVisual(fadingMark);
            fadingMark = null;
        }

        public void UseShapedTile(Mesh mesh, float markSize, float markOffset)
        {
            tile.transform.localScale = Vector3.one;
            tile.GetComponent<MeshFilter>().sharedMesh = mesh;
            tile.GetComponent<BoxCollider>().enabled = false;
            tile.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh;
            markAnchor.localPosition = Vector3.forward * markOffset;
            markAnchor.localScale = Vector3.one * markSize;
        }

        public void SetHighlighted(bool highlighted)
        {
            Material material = highlighted ? highlightMaterial : normalMaterial;
            if (tile.sharedMaterial == material) return;
            StopWinPulse();
            tile.sharedMaterial = material;
        }

        public void PulseWin(float delay)
        {
            StopWinPulse();
            winPulse = StartCoroutine(AnimateWin(delay));
        }

        private IEnumerator AnimateWin(float delay)
        {
            if (delay > 0) yield return new WaitForSecondsRealtime(delay);
            const float duration = 1.45f;
            Color start = highlightMaterial.color;
            var bright = new Color(1f, .95f, .76f);
            for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                float t = elapsed / duration;
                float wave = (.5f - .5f * Mathf.Cos(t * Mathf.PI * 4)) * (1 - t * .6f);
                ApplyTint(tile, Color.Lerp(start, bright, wave));
                yield return null;
            }
            tile.SetPropertyBlock(null);
            winPulse = null;
        }

        private void StopWinPulse()
        {
            if (winPulse == null) return;
            StopCoroutine(winPulse);
            winPulse = null;
            tile.SetPropertyBlock(null);
        }

        private void OnDisable()
        {
            StopMarkMotion();
            StopWinPulse();
        }
    }
}
