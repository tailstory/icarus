using UnityEngine;
using UnityEngine.InputSystem;

namespace ColonySim
{
    /// <summary>
    /// Pan with WASD / arrow keys or middle-mouse drag, zoom with the scroll wheel.
    /// An orthographic camera has no perspective; its orthographicSize is half the
    /// visible height in world units, so zooming just means changing that number.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class ColonyCamera : MonoBehaviour
    {
        [Tooltip("Pan speed, in screen-heights per second.")]
        public float panSpeed = 1.2f;
        public float minZoom = 4f;
        public float maxZoom = 40f;

        Camera cam;
        Vector2 mapSize = new Vector2(64, 40);

        void Awake()
        {
            cam = GetComponent<Camera>();
            cam.orthographic = true;
        }

        public void Focus(Vector2 size)
        {
            mapSize = size;
            maxZoom = Mathf.Max(maxZoom, size.y * 0.5f + 4f);
            transform.position = new Vector3(size.x * 0.5f, size.y * 0.5f, -10f);
            // Fit the whole map on screen (whichever of width or height is the limit).
            float fitHeight = size.y * 0.5f + 1f;
            float fitWidth = (size.x * 0.5f + 1f) / Mathf.Max(0.1f, cam.aspect);
            cam.orthographicSize = Mathf.Clamp(Mathf.Max(fitHeight, fitWidth), minZoom, maxZoom);
        }

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            Vector3 pos = transform.position;

            if (kb != null)
            {
                Vector2 dir = Vector2.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) dir.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) dir.y -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) dir.x += 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) dir.x -= 1;
                // unscaledDeltaTime: real seconds since last frame, so panning works while paused.
                pos += (Vector3)(dir * (cam.orthographicSize * 2f * panSpeed * Time.unscaledDeltaTime));
            }

            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    // Zoom toward the cursor: keep the world point under it fixed.
                    Vector3 before = cam.ScreenToWorldPoint(mouse.position.ReadValue());
                    cam.orthographicSize = Mathf.Clamp(cam.orthographicSize * (scroll > 0 ? 0.85f : 1.18f), minZoom, maxZoom);
                    Vector3 after = cam.ScreenToWorldPoint(mouse.position.ReadValue());
                    pos += before - after;
                }

                if (mouse.middleButton.isPressed)
                {
                    float unitsPerPixel = cam.orthographicSize * 2f / Screen.height;
                    pos -= (Vector3)(mouse.delta.ReadValue() * unitsPerPixel);
                }
            }

            pos.x = Mathf.Clamp(pos.x, 0f, mapSize.x);
            pos.y = Mathf.Clamp(pos.y, 0f, mapSize.y);
            pos.z = -10f;
            transform.position = pos;
        }
    }
}
