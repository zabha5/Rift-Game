using System;
using UnityEngine;
using RIFT.Input;

namespace RIFT.Player
{
    /// <summary>
    /// First-person player movement controller using CharacterController.
    /// Decoupled from camera logic and input hardware for future VR XR locomotion compatibility.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private MonoBehaviour inputSource;
        [SerializeField] private Transform groundCheck;

        [Header("Movement")]
        [SerializeField] private float walkSpeed = 6.0f;
        [SerializeField] private float sprintSpeed = 9.5f;
        [SerializeField] private float aimWalkSpeed = 4.0f;
        [SerializeField] private float acceleration = 14.0f;
        [SerializeField] private float airControl = 0.45f;

        [Header("Jumping & Gravity")]
        [SerializeField] private float jumpHeight = 1.45f;
        [SerializeField] private float gravity = -24.0f;
        [SerializeField] private float groundCheckRadius = 0.28f;
        [SerializeField] private LayerMask groundLayers = ~0;
        [SerializeField] private float coyoteTime = 0.12f;

        private CharacterController _controller;
        private IPlayerInput _input;
        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private float _coyoteTimer;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private bool _wasGrounded;

        public bool IsGrounded { get; private set; }
        public bool IsMoving => _horizontalVelocity.sqrMagnitude > 0.15f;
        public float NormalizedSpeed => Mathf.Clamp01(_horizontalVelocity.magnitude / Mathf.Max(0.1f, sprintSpeed));

        public event Action OnJumped;
        public event Action OnLanded;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
            ResolveInputSource();
        }

        private void OnEnable()
        {
            if (_input != null)
                _input.OnJumpPressed += HandleJumpPressed;
        }

        private void OnDisable()
        {
            if (_input != null)
                _input.OnJumpPressed -= HandleJumpPressed;
        }

        private void Update()
        {
            if (_input == null) ResolveInputSource();
            if (_input == null || !_controller.enabled) return;

            UpdateGroundState();
            UpdateMovement();
            ApplyGravityAndMove();
        }

        public void SetSpawnPoint(Vector3 pos, Quaternion rot)
        {
            _spawnPosition = pos;
            _spawnRotation = rot;
        }

        public void ResetToSpawn()
        {
            _controller.enabled = false;
            transform.SetPositionAndRotation(_spawnPosition, _spawnRotation);
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _coyoteTimer = 0f;
            _controller.enabled = true;
        }

        private void ResolveInputSource()
        {
            if (inputSource != null)
                _input = inputSource as IPlayerInput;

            if (_input == null)
                _input = GetComponent<IPlayerInput>() ?? GetComponentInParent<IPlayerInput>();
        }

        private void UpdateGroundState()
        {
            bool sphereGrounded = false;
            if (groundCheck != null)
            {
                sphereGrounded = Physics.CheckSphere(
                    groundCheck.position,
                    groundCheckRadius,
                    groundLayers,
                    QueryTriggerInteraction.Ignore);
            }

            bool nowGrounded = _controller.isGrounded || sphereGrounded;
            if (nowGrounded && !_wasGrounded && _verticalVelocity < -3.5f)
            {
                OnLanded?.Invoke();
            }
            _wasGrounded = nowGrounded;
            IsGrounded = nowGrounded;

            if (IsGrounded)
            {
                _coyoteTimer = coyoteTime;
                if (_verticalVelocity < 0f)
                {
                    _verticalVelocity = -2.5f;
                }
            }
            else
            {
                _coyoteTimer -= Time.deltaTime;
            }
        }

        private void UpdateMovement()
        {
            Vector2 moveInput = _input.MoveInput;
            Vector3 desiredDirection = transform.right * moveInput.x + transform.forward * moveInput.y;
            if (desiredDirection.sqrMagnitude > 1f)
                desiredDirection.Normalize();

            float targetSpeed = walkSpeed;
            if (_input.IsAiming)
                targetSpeed = aimWalkSpeed;
            else if (_input.IsSprinting)
                targetSpeed = sprintSpeed;

            Vector3 targetVelocity = desiredDirection * targetSpeed;
            float rate = IsGrounded ? acceleration : acceleration * airControl;
            _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetVelocity, rate * Time.deltaTime * targetSpeed);
        }

        private void ApplyGravityAndMove()
        {
            _verticalVelocity += gravity * Time.deltaTime;
            Vector3 motion = _horizontalVelocity + Vector3.up * _verticalVelocity;
            _controller.Move(motion * Time.deltaTime);
        }

        private void HandleJumpPressed()
        {
            if (_coyoteTimer > 0f && _controller.enabled)
            {
                _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                _coyoteTimer = 0f;
                IsGrounded = false;
                _wasGrounded = false;
                OnJumped?.Invoke();
            }
        }
    }
}
