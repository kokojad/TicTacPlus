using UnityEngine;

namespace TopologyStarter
{
    [RequireComponent(typeof(Camera))]
    public sealed class BoardCamera : MonoBehaviour
    {
        private Camera view;
        private Vector3 target;
        private Vector3 previousMouse;
        private float yaw, pitch, distance;
        private bool orbiting, panning, infinite;

        public Camera View => view;

        private void Awake() => view = GetComponent<Camera>();

        public void Frame(BoardShape shape, int width, int height)
        {
            if (view == null) view = GetComponent<Camera>();
            target = Vector3.zero;
            infinite = shape == BoardShape.Infinite;
            orbiting = panning = false;
            bool flat = shape == BoardShape.Plane || shape == BoardShape.Infinite;
            yaw = flat ? 0 : shape == BoardShape.Cube ? -26 : 18;
            pitch = flat ? 0 : shape == BoardShape.Torus ? 38 : 23;
            float halfVertical = 3, halfHorizontal = 3;
            if (shape == BoardShape.Cube)
                halfVertical = halfHorizontal = 2.42f;
            if (shape == BoardShape.Plane)
            {
                halfVertical = height * .5f;
                halfHorizontal = width * .5f;
            }
            if (shape == BoardShape.Cylinder)
            {
                halfVertical = height * .5f + 1f;
                halfHorizontal = .5f / Mathf.Tan(Mathf.PI / width) + .5f;
            }
            float aspect = Mathf.Max(.25f, view.pixelRect.width / Mathf.Max(1f, view.pixelRect.height));
            distance = Mathf.Max(halfVertical, halfHorizontal / aspect)
                / Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad) * 1.25f;
            ApplyTransform();
        }

        public void FocusCubeFace(int face)
        {
            target = Vector3.zero;
            orbiting = panning = false;
            if (face < 4)
            {
                yaw = -26 - 90 * face;
                pitch = 23;
            }
            else
                pitch = face == 4 ? 70 : -70;
            ApplyTransform();
        }

        private void LateUpdate()
        {
            Vector3 mouse = Input.mousePosition;
            bool overBoard = view.pixelRect.Contains((Vector2)mouse);
            if (Input.GetMouseButtonDown(1)) orbiting = overBoard && !infinite;
            if (Input.GetMouseButtonDown(2)) panning = overBoard;
            if (!Input.GetMouseButton(1)) orbiting = false;
            if (!Input.GetMouseButton(2)) panning = false;

            Vector3 delta = mouse - previousMouse;
            previousMouse = mouse;

            if (orbiting)
            {
                yaw -= delta.x * .28f;
                pitch = Mathf.Clamp(pitch - delta.y * .28f, -80f, 80f);
            }
            if (panning)
            {
                float unitsPerPixel = 2 * distance * Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad)
                    / Mathf.Max(1f, view.pixelHeight);
                target -= (transform.right * delta.x + transform.up * delta.y) * unitsPerPixel;
            }

            if (overBoard)
                distance = Mathf.Clamp(distance * Mathf.Exp(-Input.mouseScrollDelta.y * .13f), 2f, infinite ? 28f : 80f);

            ApplyTransform();
        }

        private void ApplyTransform()
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0);
            transform.SetPositionAndRotation(target + rotation * (Vector3.back * distance), rotation);
        }
    }
}
