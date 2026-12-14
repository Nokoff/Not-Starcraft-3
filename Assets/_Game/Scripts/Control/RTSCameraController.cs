using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSC3
{
    /// <summary>
    /// Top-down RTS camera. This transform is a pivot on the ground; the camera sits behind and above it.
    /// Pan with arrow keys, screen edges or middle-mouse drag; zoom with the scroll wheel.
    /// </summary>
    public class RTSCameraController : MonoBehaviour
    {
        [SerializeField] Camera cam;

        [Header("Pan")]
        [SerializeField] float panSpeed = 30f;
        [SerializeField] bool edgeScroll = true;
        [SerializeField] float edgeSize = 12f;
        [SerializeField] float dragSpeed = 0.0022f;

        [Header("Zoom")]
        [SerializeField] float minDistance = 14f;
        [SerializeField] float maxDistance = 60f;
        [SerializeField] float startDistance = 26f;
        [Tooltip("Fraction of the distance each mouse-wheel notch zooms.")]
        [SerializeField] float zoomStep = 0.22f;
        [SerializeField] float zoomSmoothing = 12f;

        [Header("Angle")]
        [Tooltip("Pitch when fully zoomed in; the camera tilts up to farPitch as it zooms out.")]
        [SerializeField, Range(30f, 89f)] float pitch = 48f;
        [SerializeField, Range(30f, 89f)] float farPitch = 62f;
        [SerializeField] float panSmoothing = 14f;
        [SerializeField] float yaw;

        [Header("Bounds (world XZ)")]
        [SerializeField] Vector2 boundsMin = new(-62f, -62f);
        [SerializeField] Vector2 boundsMax = new(62f, 62f);

        float distance, targetDistance;
        Vector3 panVelocity;

        const float RightDragThreshold = 8f;
        bool rightHeld;
        Vector2 rightPressPos;
        /// <summary>True once the current (or last) right-button press moved far enough to pan the view.
        /// SelectionController skips the right-click command when it is set.</summary>
        public bool RightDragged { get; private set; }
        Vector2 lastMousePos;

        public Camera Camera => cam;

        void Awake()
        {
            if (!cam) cam = GetComponentInChildren<Camera>();
            distance = targetDistance = Mathf.Clamp(startDistance, minDistance, maxDistance);
            Apply();
        }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var flatRot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 forward = flatRot * Vector3.forward, right = flatRot * Vector3.right;

            Vector2 input = Vector2.zero;
            if (kb != null)
            {
                if (kb.leftArrowKey.isPressed) input.x -= 1f;
                if (kb.rightArrowKey.isPressed) input.x += 1f;
                if (kb.downArrowKey.isPressed) input.y -= 1f;
                if (kb.upArrowKey.isPressed) input.y += 1f;
            }

            if (mouse != null)
            {
                var mp = mouse.position.ReadValue();
                bool inside = mp.x >= 0 && mp.y >= 0 && mp.x <= Screen.width && mp.y <= Screen.height;
                if (edgeScroll && Application.isFocused && inside)
                {
                    if (mp.x <= edgeSize) input.x -= 1f;
                    else if (mp.x >= Screen.width - edgeSize) input.x += 1f;
                    if (mp.y <= edgeSize) input.y -= 1f;
                    else if (mp.y >= Screen.height - edgeSize) input.y += 1f;
                }

                bool overUI = UnityEngine.EventSystems.EventSystem.current && UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();

                // Right-drag pans the view (grab the ground and pull); a right-click without moving is still a command.
                if (mouse.rightButton.wasPressedThisFrame && inside && !overUI)
                {
                    rightHeld = true;
                    rightPressPos = mp;
                    RightDragged = false;
                }
                if (!mouse.rightButton.isPressed) rightHeld = false;
                if (rightHeld && !RightDragged && (mp - rightPressPos).magnitude > RightDragThreshold) RightDragged = true;

                if (mouse.middleButton.isPressed || (rightHeld && RightDragged))
                {
                    var delta = mp - lastMousePos;
                    transform.position -= (right * delta.x + forward * delta.y) * (distance * dragSpeed);
                    panVelocity = Vector3.zero;
                }
                lastMousePos = mp;

                // Each wheel notch zooms by a fixed fraction. Some platforms report 120 per notch, others 1.
                float scroll = mouse.scroll.ReadValue().y;
                if (inside && !overUI && Mathf.Abs(scroll) > 0.01f)
                {
                    float notches = Mathf.Abs(scroll) >= 10f ? scroll / 120f : scroll;
                    notches = Mathf.Clamp(notches, -4f, 4f);
                    targetDistance = Mathf.Clamp(targetDistance * Mathf.Pow(1f - zoomStep, notches), minDistance, maxDistance);
                }
            }

            input = Vector2.ClampMagnitude(input, 1f);
            float speed = panSpeed * Mathf.Lerp(0.6f, 1.6f, Mathf.InverseLerp(minDistance, maxDistance, distance));
            var wanted = (right * input.x + forward * input.y) * speed;
            panVelocity = Vector3.Lerp(panVelocity, wanted, 1f - Mathf.Exp(-panSmoothing * dt));
            transform.position += panVelocity * dt;

            distance = Mathf.Lerp(distance, targetDistance, 1f - Mathf.Exp(-zoomSmoothing * dt));
            pivotHeight = Mathf.Lerp(pivotHeight, GroundUnderPivot(), 1f - Mathf.Exp(-4f * dt));
            ClampPivot();
            Apply();
        }

        public void FocusOn(Vector3 worldPoint)
        {
            panVelocity = Vector3.zero;
            transform.position = new Vector3(worldPoint.x, 0f, worldPoint.z);
            pivotHeight = GroundUnderPivot();
            ClampPivot();
            Apply();
        }

        void ClampPivot()
        {
            var p = transform.position;
            p.x = Mathf.Clamp(p.x, boundsMin.x, boundsMax.x);
            p.z = Mathf.Clamp(p.z, boundsMin.y, boundsMax.y);
            p.y = pivotHeight;
            transform.position = p;
        }

        float pivotHeight;

        /// <summary>Average ground height around the pivot, so the view rises gently onto high ground
        /// instead of jumping at every cliff. The map-edge cliffs are ignored.</summary>
        float GroundUnderPivot()
        {
            var c = transform.position;
            float sum = GameUtil.GroundHeight(c) * 2f;
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                sum += GameUtil.GroundHeight(c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 5f);
            }
            return Mathf.Min(sum / 8f, 4.5f);
        }

        void Apply()
        {
            if (!cam) return;
            float p = Mathf.Lerp(pitch, farPitch, Mathf.InverseLerp(minDistance, maxDistance, distance));
            var rot = Quaternion.Euler(p, yaw, 0f);
            cam.transform.SetPositionAndRotation(transform.position - rot * Vector3.forward * distance, rot);
        }
    }
}
