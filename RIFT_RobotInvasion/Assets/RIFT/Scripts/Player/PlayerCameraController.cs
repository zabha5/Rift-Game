using UnityEngine;
using RIFT.Input;

namespace RIFT.Player
{
    /// <summary>
    /// First-person camera controller handling yaw/pitch rotation, vertical clamping, smoothing, and ADS FOV zoom.
    /// Kept separate from PlayerController and WeaponController so a future VR XR camera rig can replace it cleanly.
    /// </summary>
    public class PlayerCameraController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private MonoBehaviour inputSource;
        [SerializeField] private Transform playerBody;
        [SerializeField] private Camera playerCamera;

        [Header("Look Limits & Smoothing")]
        [SerializeField] private float minPitch = -80f;
        [SerializeField] private float maxPitch = 80f;
        [SerializeField] private float lookSmoothTime = 0.02f;
        [SerializeField] private float aimSensitivityMultiplier = 0.65f;

        [Header("ADS Zoom")]
        [SerializeField] private float defaultFov = 70f;
        [SerializeField] private float aimFov = 54f;
        [SerializeField] private float fovLerpSpeed = 12f;

        [Header("Recoil")]
        [SerializeField] private float recoilRecoverySpeed = 10f;

        private IPlayerInput _input;
        private float _pitch;
        private float _recoilPitchOffset;
        private Vector2 _smoothedLook;
        private Vector2 _lookVelocity;

        public Camera PlayerCamera => playerCamera;

        private void Awake()
        {
            if (playerCamera == null)
                playerCamera = GetComponentInChildren<Camera>();

            if (playerBody == null && transform.parent != null)
                playerBody = transform.parent;

            if (inputSource != null)
                _input = inputSource as IPlayerInput;
            if (_input == null)
                _input = GetComponentInParent<IPlayerInput>();
        }

        private void Start()
        {
            if (playerCamera != null)
                playerCamera.fieldOfView = defaultFov;
        }

        private void LateUpdate()
        {
            if (_input == null)
            {
                _input = GetComponentInParent<IPlayerInput>();
                if (_input == null) return;
            }

            Vector2 targetLook = _input.LookDelta;
            if (_input.IsAiming)
                targetLook *= aimSensitivityMultiplier;

            if (lookSmoothTime > 0.001f)
            {
                _smoothedLook = Vector2.SmoothDamp(_smoothedLook, targetLook, ref _lookVelocity, lookSmoothTime);
            }
            else
            {
                _smoothedLook = targetLook;
            }

            if (playerBody != null)
            {
                playerBody.Rotate(Vector3.up * _smoothedLook.x);
            }

            _pitch = Mathf.Clamp(_pitch - _smoothedLook.y, minPitch, maxPitch);

            // Smooth recoil recovery
            _recoilPitchOffset = Mathf.Lerp(_recoilPitchOffset, 0f, recoilRecoverySpeed * Time.deltaTime);

            float finalPitch = Mathf.Clamp(_pitch - _recoilPitchOffset, minPitch, maxPitch);
            transform.localRotation = Quaternion.Euler(finalPitch, 0f, 0f);

            // Smooth ADS FOV
            if (playerCamera != null)
            {
                float targetFov = _input.IsAiming ? aimFov : defaultFov;
                playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, targetFov, fovLerpSpeed * Time.deltaTime);
            }
        }

        public void AddRecoil(float pitchKick)
        {
            _recoilPitchOffset = Mathf.Clamp(_recoilPitchOffset + pitchKick, 0f, 12f);
        }

        public void ResetCamera()
        {
            _pitch = 0f;
            _recoilPitchOffset = 0f;
            _smoothedLook = Vector2.zero;
            _lookVelocity = Vector2.zero;
            transform.localRotation = Quaternion.identity;
            if (playerCamera != null)
                playerCamera.fieldOfView = defaultFov;
        }
    }
}
