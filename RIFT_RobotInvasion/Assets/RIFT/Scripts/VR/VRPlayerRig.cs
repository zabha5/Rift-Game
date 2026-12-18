using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using RIFT.Multiplayer;

namespace RIFT.VR
{
    /// <summary>
    /// VR-comfortable OpenXR player rig for Meta Quest 3S (with clean Desktop fallback when no headset is present).
    /// Supports natural HMD look, smooth head-relative left-stick movement, right-stick snap turning (45 deg),
    /// tracked Left/Right hand anchors, trigger shooting, reload button, and haptic feedback.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class VRPlayerRig : MonoBehaviour
    {
        [Header("Rig Transforms")]
        [SerializeField] private Transform headCameraTransform;
        [SerializeField] private Transform leftHandTransform;
        [SerializeField] private Transform rightHandTransform;
        [SerializeField] private VRWeaponHandler weaponHandler;
        [SerializeField] private NetworkPlayerController networkPlayer;

        [Header("VR Comfort Movement")]
        [SerializeField] private float moveSpeed = 3.8f;
        [SerializeField] private float gravity = -18f;
        [SerializeField] private float snapTurnAngle = 45f;
        [SerializeField] private float snapTurnThreshold = 0.65f;

        private CharacterController _controller;
        private float _verticalVelocity;
        private bool _snapTurnReady = true;
        private bool _reloadButtonWasDown;
        private float _desktopPitch;

        private readonly List<UnityEngine.XR.InputDevice> _deviceScratch = new List<UnityEngine.XR.InputDevice>(4);
        private UnityEngine.XR.InputDevice _leftHandDevice;
        private UnityEngine.XR.InputDevice _rightHandDevice;
        private UnityEngine.XR.InputDevice _hmdDevice;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (networkPlayer == null) networkPlayer = GetComponent<NetworkPlayerController>();
        }

        private void Update()
        {
            if (networkPlayer != null && !networkPlayer.IsOwner) return;
            if (networkPlayer != null && !networkPlayer.IsAlive.Value) return;
            if (NetworkMatchManager.Instance != null && NetworkMatchManager.Instance.Phase.Value == MatchPhase.Paused) return;

            RefreshXrDevices();

            if (_hmdDevice.isValid)
                UpdateOpenXrInput();
            else
                UpdateDesktopFallbackInput();
        }

        public void TriggerRightHandHaptics(float amplitude = 0.45f, float duration = 0.06f)
        {
            if (_rightHandDevice.isValid)
                _rightHandDevice.SendHapticImpulse(0u, Mathf.Clamp01(amplitude), duration);
        }

        private void UpdateOpenXrInput()
        {
            // 1. Tracked HMD & Controller poses
            if (headCameraTransform != null)
            {
                if (_hmdDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out Vector3 hPos))
                    headCameraTransform.localPosition = hPos;
                if (_hmdDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out Quaternion hRot))
                    headCameraTransform.localRotation = hRot;
            }

            if (leftHandTransform != null && _leftHandDevice.isValid)
            {
                if (_leftHandDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out Vector3 lPos))
                    leftHandTransform.localPosition = lPos;
                if (_leftHandDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out Quaternion lRot))
                    leftHandTransform.localRotation = lRot;
            }

            if (rightHandTransform != null && _rightHandDevice.isValid)
            {
                if (_rightHandDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out Vector3 rPos))
                    rightHandTransform.localPosition = rPos;
                if (_rightHandDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out Quaternion rRot))
                    rightHandTransform.localRotation = rRot;
            }

            // 2. Smooth head-relative movement (Left Thumbstick)
            Vector2 moveAxis = Vector2.zero;
            if (_leftHandDevice.isValid)
                _leftHandDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out moveAxis);

            ApplyMovement(moveAxis);

            // 3. Comfortable Snap Turn (Right Thumbstick)
            if (_rightHandDevice.isValid && _rightHandDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 turnAxis))
            {
                if (Mathf.Abs(turnAxis.x) > snapTurnThreshold && _snapTurnReady)
                {
                    transform.Rotate(Vector3.up, Mathf.Sign(turnAxis.x) * snapTurnAngle);
                    _snapTurnReady = false;
                }
                else if (Mathf.Abs(turnAxis.x) < 0.25f)
                {
                    _snapTurnReady = true;
                }
            }

            // 4. Right Trigger Fire + Primary Button Reload
            if (_rightHandDevice.isValid && weaponHandler != null)
            {
                if (_rightHandDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out float trig) && trig > 0.35f)
                {
                    weaponHandler.TryFire(this);
                }

                bool reloadDown = false;
                _rightHandDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out reloadDown);
                if (reloadDown && !_reloadButtonWasDown)
                    weaponHandler.TryStartReload(this);
                _reloadButtonWasDown = reloadDown;
            }
        }

        private void UpdateDesktopFallbackInput()
        {
            // Clean non-VR fallback for developer testing on PC without headset attached
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            Vector2 move = Vector2.zero;
            if (kb != null)
            {
                if (kb.wKey.isPressed) move.y += 1f;
                if (kb.sKey.isPressed) move.y -= 1f;
                if (kb.dKey.isPressed) move.x += 1f;
                if (kb.aKey.isPressed) move.x -= 1f;
                if (kb.rKey.wasPressedThisFrame) weaponHandler?.TryStartReload(this);
            }

            if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 delta = mouse.delta.ReadValue() * 0.16f;
                transform.Rotate(Vector3.up, delta.x);
                _desktopPitch = Mathf.Clamp(_desktopPitch - delta.y, -75f, 75f);
                if (headCameraTransform != null)
                    headCameraTransform.localRotation = Quaternion.Euler(_desktopPitch, 0f, 0f);
                if (rightHandTransform != null && headCameraTransform != null)
                {
                    rightHandTransform.position = headCameraTransform.position + headCameraTransform.right * 0.22f - headCameraTransform.up * 0.18f + headCameraTransform.forward * 0.38f;
                    rightHandTransform.rotation = headCameraTransform.rotation;
                }
                if (mouse.leftButton.isPressed)
                    weaponHandler?.TryFire(this);
            }

            ApplyMovement(Vector2.ClampMagnitude(move, 1f));
        }

        private void ApplyMovement(Vector2 input)
        {
            if (!_controller.enabled) return;

            Transform basis = headCameraTransform != null ? headCameraTransform : transform;
            Vector3 fwd = basis.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 right = basis.right; right.y = 0f; right.Normalize();

            Vector3 horiz = (fwd * input.y + right * input.x) * moveSpeed;
            if (_controller.isGrounded && _verticalVelocity < 0f) _verticalVelocity = -2f;
            _verticalVelocity += gravity * Time.deltaTime;

            _controller.Move((horiz + Vector3.up * _verticalVelocity) * Time.deltaTime);
        }

        private void RefreshXrDevices()
        {
            if (!_hmdDevice.isValid)
            {
                InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.HeadMounted, _deviceScratch);
                if (_deviceScratch.Count > 0) _hmdDevice = _deviceScratch[0];
            }
            if (!_leftHandDevice.isValid)
            {
                InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.Left | InputDeviceCharacteristics.Controller, _deviceScratch);
                if (_deviceScratch.Count > 0) _leftHandDevice = _deviceScratch[0];
            }
            if (!_rightHandDevice.isValid)
            {
                InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.Right | InputDeviceCharacteristics.Controller, _deviceScratch);
                if (_deviceScratch.Count > 0) _rightHandDevice = _deviceScratch[0];
            }
        }
    }
}
