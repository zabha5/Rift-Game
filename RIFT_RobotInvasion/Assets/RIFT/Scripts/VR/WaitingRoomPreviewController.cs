using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

namespace RIFT.VR
{
    /// <summary>
    /// Enables opening, walking around, and inspecting the 3D VR Waiting Room (VR_Lobby.unity)
    /// on a standard PC with keyboard and mouse even when NO VR headset is connected.
    /// Automatically stays passive if an active VR headset (XRSettings.isDeviceActive) is detected.
    /// </summary>
    public class WaitingRoomPreviewController : MonoBehaviour
    {
        [SerializeField] private float moveSpeed = 4.6f;
        [SerializeField] private float sprintMultiplier = 1.75f;
        [SerializeField] private float lookSensitivity = 0.16f;
        [SerializeField] private Vector3 roomMinBounds = new Vector3(-8.2f, 0.9f, -6.2f);
        [SerializeField] private Vector3 roomMaxBounds = new Vector3(8.2f, 4.1f, 6.2f);

        private float _yaw;
        private float _pitch;
        private bool _cursorLocked;
        private GUIStyle _barStyle;
        private GUIStyle _btnStyle;

        private void Start()
        {
            if (XRSettings.isDeviceActive)
            {
                enabled = false;
                return;
            }

            Vector3 euler = transform.eulerAngles;
            _yaw = euler.y;
            _pitch = euler.x > 180f ? euler.x - 360f : euler.x;
            SetCursorLock(false);
        }

        private void Update()
        {
            if (XRSettings.isDeviceActive) return;

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null) return;

            if (kb.tabKey.wasPressedThisFrame)
                SetCursorLock(!_cursorLocked);

            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (_cursorLocked) SetCursorLock(false);
                else Application.Quit();
            }

            // Quick camera viewpoints for inspecting Waiting Room features
            if (kb.digit1Key.wasPressedThisFrame)
                SnapView(new Vector3(0f, 1.75f, -4.6f), 0f, 6f); // Facing Hologram & Mission Board
            else if (kb.digit2Key.wasPressedThisFrame)
                SnapView(new Vector3(0f, 1.70f, -2.2f), 180f, 8f); // Facing 3 Weapon Display Racks
            else if (kb.digit3Key.wasPressedThisFrame)
                SnapView(new Vector3(-1.8f, 2.15f, -5.2f), -32f, 12f); // Blue Squad Bays
            else if (kb.digit4Key.wasPressedThisFrame)
                SnapView(new Vector3(1.8f, 2.15f, -5.2f), 32f, 12f); // Red Squad Bays
            else if (kb.pKey.wasPressedThisFrame && Application.CanStreamedLevelBeLoaded("Arena_Main"))
            {
                SetCursorLock(false);
                SceneManager.LoadScene("Arena_Main", LoadSceneMode.Single);
                return;
            }

            // Mouse look (while right mouse held OR cursor locked with Tab)
            if (mouse != null && (_cursorLocked || mouse.rightButton.isPressed))
            {
                Vector2 delta = mouse.delta.ReadValue();
                _yaw += delta.x * lookSensitivity;
                _pitch = Mathf.Clamp(_pitch - delta.y * lookSensitivity, -75f, 75f);
                transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            }

            // WASD / Arrow movement
            Vector3 move = Vector3.zero;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move += transform.forward;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move -= transform.forward;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move += transform.right;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move -= transform.right;

            move.y = 0f;
            if (move.sqrMagnitude > 0.001f) move.Normalize();
            if (kb.eKey.isPressed) move.y += 0.65f;
            if (kb.qKey.isPressed) move.y -= 0.65f;

            float spd = moveSpeed * (kb.leftShiftKey.isPressed ? sprintMultiplier : 1f);
            Vector3 next = transform.position + move * (spd * Time.deltaTime);
            next.x = Mathf.Clamp(next.x, roomMinBounds.x, roomMaxBounds.x);
            next.y = Mathf.Clamp(next.y, roomMinBounds.y, roomMaxBounds.y);
            next.z = Mathf.Clamp(next.z, roomMinBounds.z, roomMaxBounds.z);
            transform.position = next;
        }

        private void SnapView(Vector3 pos, float yaw, float pitch)
        {
            transform.position = pos;
            _yaw = yaw;
            _pitch = pitch;
            transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        private void SetCursorLock(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void OnGUI()
        {
            if (XRSettings.isDeviceActive) return;

            if (_barStyle == null)
            {
                _barStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 14,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(14, 14, 6, 6)
                };
                _barStyle.normal.textColor = new Color(0.88f, 0.96f, 1f);

                _btnStyle = new GUIStyle(GUI.skin.button)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold
                };
            }

            GUI.color = new Color(0.05f, 0.08f, 0.13f, 0.88f);
            GUI.Box(new Rect(14, 14, Screen.width - 28, 42), GUIContent.none);
            GUI.color = Color.white;

            GUI.Label(
                new Rect(24, 18, Screen.width - 390, 34),
                "RIFT 3D WAITING ROOM (NO-VR DESKTOP MODE)  |  WASD Move  •  Right-Click Drag / Tab Look  •  [1-4] Camera Views",
                _barStyle);

            if (GUI.Button(new Rect(Screen.width - 350, 20, 170, 30), "SWITCH TO PC GAME [P]", _btnStyle))
            {
                SetCursorLock(false);
                if (Application.CanStreamedLevelBeLoaded("Arena_Main"))
                    SceneManager.LoadScene("Arena_Main", LoadSceneMode.Single);
            }

            if (GUI.Button(new Rect(Screen.width - 170, 20, 146, 30), "EXIT WINDOW [ESC]", _btnStyle))
            {
                Application.Quit();
            }
        }
    }
}
