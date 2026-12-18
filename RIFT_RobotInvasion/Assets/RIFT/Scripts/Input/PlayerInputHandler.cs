using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RIFT.Input
{
    /// <summary>
    /// Centralized Unity Input System handler supporting Keyboard + Mouse and PS4 DualShock 4 (USB & Bluetooth).
    /// Gameplay systems subscribe to IPlayerInput instead of querying hardware directly.
    /// </summary>
    public class PlayerInputHandler : MonoBehaviour, IPlayerInput
    {
        [Header("Input Asset (Optional - Auto-configured if empty)")]
        [SerializeField] private InputActionAsset inputActions;

        [Header("Sensitivity Settings")]
        [Range(0.05f, 2f)]
        [SerializeField] private float mouseSensitivity = 0.22f;

        [Range(30f, 360f)]
        [SerializeField] private float controllerSensitivity = 160f;

        [Range(0.05f, 0.35f)]
        [SerializeField] private float stickDeadzone = 0.15f;

        [Header("Controller Ergonomics")]
        [Tooltip("When enabled, pressing L3 toggles sprint on controller while Left Shift holds sprint on keyboard.")]
        [SerializeField] private bool toggleSprintOnGamepad = true;

        private InputActionMap _gameplayMap;
        private InputActionMap _globalMap;

        private InputAction _moveAction;
        private InputAction _lookMouseAction;
        private InputAction _lookGamepadAction;
        private InputAction _fireAction;
        private InputAction _aimAction;
        private InputAction _jumpAction;
        private InputAction _reloadAction;
        private InputAction _switchWeaponAction;
        private InputAction _weaponSlot1Action;
        private InputAction _weaponSlot2Action;
        private InputAction _sprintHoldAction;
        private InputAction _sprintToggleAction;
        private InputAction _pauseAction;

        private bool _gameplayEnabled = true;
        private bool _gamepadSprintToggled;
        private bool _ownsCreatedAsset;

        public Vector2 MoveInput { get; private set; }
        public Vector2 LookDelta { get; private set; }
        public bool IsGamepadLookActive { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool IsFiring { get; private set; }
        public bool IsAiming { get; private set; }

        public float MouseSensitivity
        {
            get => mouseSensitivity;
            set
            {
                mouseSensitivity = Mathf.Clamp(value, 0.05f, 2f);
                PlayerPrefs.SetFloat("RIFT_MouseSens", mouseSensitivity);
            }
        }

        public float ControllerSensitivity
        {
            get => controllerSensitivity;
            set
            {
                controllerSensitivity = Mathf.Clamp(value, 30f, 360f);
                PlayerPrefs.SetFloat("RIFT_ControllerSens", controllerSensitivity);
            }
        }

        public float StickDeadzone
        {
            get => stickDeadzone;
            set
            {
                stickDeadzone = Mathf.Clamp(value, 0.05f, 0.35f);
                PlayerPrefs.SetFloat("RIFT_StickDeadzone", stickDeadzone);
            }
        }

        public event Action OnJumpPressed;
        public event Action OnReloadPressed;
        public event Action OnSwitchWeaponPressed;
        public event Action<int> OnSelectWeaponSlot;
        public event Action OnPausePressed;

        private void Awake()
        {
            mouseSensitivity = PlayerPrefs.GetFloat("RIFT_MouseSens", mouseSensitivity);
            controllerSensitivity = PlayerPrefs.GetFloat("RIFT_ControllerSens", controllerSensitivity);
            stickDeadzone = PlayerPrefs.GetFloat("RIFT_StickDeadzone", stickDeadzone);

            InitializeActions();
        }

        private void OnEnable()
        {
            BindCallbacks();
            _globalMap?.Enable();
            if (_gameplayEnabled)
                _gameplayMap?.Enable();
        }

        private void OnDisable()
        {
            UnbindCallbacks();
            _gameplayMap?.Disable();
            _globalMap?.Disable();
        }

        private void OnDestroy()
        {
            if (_ownsCreatedAsset && inputActions != null)
            {
                Destroy(inputActions);
            }
        }

        private void Update()
        {
            if (!_gameplayEnabled)
            {
                MoveInput = Vector2.zero;
                LookDelta = Vector2.zero;
                IsFiring = false;
                IsAiming = false;
                IsSprinting = false;
                IsGamepadLookActive = false;
                return;
            }

            Vector2 rawMove = _moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero;
            MoveInput = rawMove.magnitude < stickDeadzone ? Vector2.zero : Vector2.ClampMagnitude(rawMove, 1f);

            // Auto-cancel controller toggle sprint when the player stops moving forward
            if (MoveInput.y <= 0.1f)
            {
                _gamepadSprintToggled = false;
            }

            Vector2 mouseRaw = _lookMouseAction != null ? _lookMouseAction.ReadValue<Vector2>() : Vector2.zero;
            Vector2 stickRaw = _lookGamepadAction != null ? _lookGamepadAction.ReadValue<Vector2>() : Vector2.zero;

            if (stickRaw.magnitude < stickDeadzone)
            {
                stickRaw = Vector2.zero;
            }
            else
            {
                // Smooth radial deadzone rescaling for crisp DualShock 4 aiming
                float mag = stickRaw.magnitude;
                float scaled = Mathf.Clamp01((mag - stickDeadzone) / (1f - stickDeadzone));
                // Slight response curve for fine micro-aim + fast turn speed
                stickRaw = stickRaw.normalized * (scaled * scaled * 0.65f + scaled * 0.35f);
            }

            if (stickRaw.sqrMagnitude > 0.0001f)
            {
                IsGamepadLookActive = true;
                LookDelta = stickRaw * (controllerSensitivity * Time.deltaTime);
            }
            else
            {
                IsGamepadLookActive = false;
                LookDelta = mouseRaw * mouseSensitivity;
            }

            IsFiring = _fireAction != null && _fireAction.IsPressed();
            IsAiming = _aimAction != null && _aimAction.IsPressed();

            bool holdSprint = _sprintHoldAction != null && _sprintHoldAction.IsPressed();
            IsSprinting = (holdSprint || _gamepadSprintToggled) && MoveInput.y > 0.15f && !IsAiming;
        }

        public void SetGameplayInputEnabled(bool enabled)
        {
            _gameplayEnabled = enabled;
            if (enabled)
            {
                _gameplayMap?.Enable();
            }
            else
            {
                _gameplayMap?.Disable();
                _gamepadSprintToggled = false;
                MoveInput = Vector2.zero;
                LookDelta = Vector2.zero;
                IsFiring = false;
                IsAiming = false;
                IsSprinting = false;
            }
        }

        private void InitializeActions()
        {
            if (inputActions == null)
            {
                inputActions = CreateDefaultInputActions();
                _ownsCreatedAsset = true;
            }
            else
            {
                // Clone asset instance per handler so enabling/disabling maps never mutates the shared asset
                inputActions = Instantiate(inputActions);
                _ownsCreatedAsset = true;
            }

            _gameplayMap = inputActions.FindActionMap("Gameplay", false);
            _globalMap = inputActions.FindActionMap("Global", false);

            if (_gameplayMap == null || _globalMap == null)
            {
                if (_ownsCreatedAsset && inputActions != null) Destroy(inputActions);
                inputActions = CreateDefaultInputActions();
                _ownsCreatedAsset = true;
                _gameplayMap = inputActions.FindActionMap("Gameplay", true);
                _globalMap = inputActions.FindActionMap("Global", true);
            }

            _moveAction = _gameplayMap.FindAction("Move", true);
            _lookMouseAction = _gameplayMap.FindAction("LookMouse", true);
            _lookGamepadAction = _gameplayMap.FindAction("LookGamepad", true);
            _fireAction = _gameplayMap.FindAction("Fire", true);
            _aimAction = _gameplayMap.FindAction("Aim", true);
            _jumpAction = _gameplayMap.FindAction("Jump", true);
            _reloadAction = _gameplayMap.FindAction("Reload", true);
            _switchWeaponAction = _gameplayMap.FindAction("SwitchWeapon", true);
            _weaponSlot1Action = _gameplayMap.FindAction("WeaponSlot1", false);
            _weaponSlot2Action = _gameplayMap.FindAction("WeaponSlot2", false);
            _sprintHoldAction = _gameplayMap.FindAction("Sprint", true);
            _sprintToggleAction = _gameplayMap.FindAction("SprintToggle", false);
            _pauseAction = _globalMap.FindAction("Pause", true);
        }

        private void BindCallbacks()
        {
            if (_jumpAction != null) _jumpAction.performed += HandleJump;
            if (_reloadAction != null) _reloadAction.performed += HandleReload;
            if (_switchWeaponAction != null) _switchWeaponAction.performed += HandleSwitchWeapon;
            if (_weaponSlot1Action != null) _weaponSlot1Action.performed += HandleSlot1;
            if (_weaponSlot2Action != null) _weaponSlot2Action.performed += HandleSlot2;
            if (_sprintToggleAction != null) _sprintToggleAction.performed += HandleSprintToggle;
            if (_pauseAction != null) _pauseAction.performed += HandlePause;
        }

        private void UnbindCallbacks()
        {
            if (_jumpAction != null) _jumpAction.performed -= HandleJump;
            if (_reloadAction != null) _reloadAction.performed -= HandleReload;
            if (_switchWeaponAction != null) _switchWeaponAction.performed -= HandleSwitchWeapon;
            if (_weaponSlot1Action != null) _weaponSlot1Action.performed -= HandleSlot1;
            if (_weaponSlot2Action != null) _weaponSlot2Action.performed -= HandleSlot2;
            if (_sprintToggleAction != null) _sprintToggleAction.performed -= HandleSprintToggle;
            if (_pauseAction != null) _pauseAction.performed -= HandlePause;
        }

        private void HandleJump(InputAction.CallbackContext ctx)
        {
            if (_gameplayEnabled) OnJumpPressed?.Invoke();
        }

        private void HandleReload(InputAction.CallbackContext ctx)
        {
            if (_gameplayEnabled) OnReloadPressed?.Invoke();
        }

        private void HandleSwitchWeapon(InputAction.CallbackContext ctx)
        {
            if (_gameplayEnabled) OnSwitchWeaponPressed?.Invoke();
        }

        private void HandleSlot1(InputAction.CallbackContext ctx)
        {
            if (_gameplayEnabled) OnSelectWeaponSlot?.Invoke(0);
        }

        private void HandleSlot2(InputAction.CallbackContext ctx)
        {
            if (_gameplayEnabled) OnSelectWeaponSlot?.Invoke(1);
        }

        private void HandleSprintToggle(InputAction.CallbackContext ctx)
        {
            if (!_gameplayEnabled) return;
            if (toggleSprintOnGamepad)
            {
                _gamepadSprintToggled = !_gamepadSprintToggled;
            }
        }

        private void HandlePause(InputAction.CallbackContext ctx)
        {
            OnPausePressed?.Invoke();
        }

        public static InputActionAsset CreateDefaultInputActions()
        {
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            asset.name = "RIFT_InputActions_Runtime";

            var gameplay = new InputActionMap("Gameplay");

            // Move: WASD + Arrow keys + PS4 Left Stick
            var move = gameplay.AddAction("Move", InputActionType.Value);
            move.expectedControlType = "Vector2";
            move.AddBinding("<Gamepad>/leftStick");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");

            // LookMouse: Mouse delta
            var lookMouse = gameplay.AddAction("LookMouse", InputActionType.Value);
            lookMouse.expectedControlType = "Vector2";
            lookMouse.AddBinding("<Mouse>/delta");

            // LookGamepad: PS4 Right Stick
            var lookGamepad = gameplay.AddAction("LookGamepad", InputActionType.Value);
            lookGamepad.expectedControlType = "Vector2";
            lookGamepad.AddBinding("<Gamepad>/rightStick");

            // Fire: Left Mouse + PS4 R2
            var fire = gameplay.AddAction("Fire", InputActionType.Button);
            fire.AddBinding("<Mouse>/leftButton");
            fire.AddBinding("<Gamepad>/rightTrigger", interactions: "Press(pressPoint=0.2)");

            // Aim: Right Mouse + PS4 L2
            var aim = gameplay.AddAction("Aim", InputActionType.Button);
            aim.AddBinding("<Mouse>/rightButton");
            aim.AddBinding("<Gamepad>/leftTrigger", interactions: "Press(pressPoint=0.2)");

            // Jump: Space + PS4 Cross (X)
            var jump = gameplay.AddAction("Jump", InputActionType.Button);
            jump.AddBinding("<Keyboard>/space");
            jump.AddBinding("<Gamepad>/buttonSouth");

            // Reload: R + PS4 Square
            var reload = gameplay.AddAction("Reload", InputActionType.Button);
            reload.AddBinding("<Keyboard>/r");
            reload.AddBinding("<Gamepad>/buttonWest");

            // Switch Weapon: Q + PS4 Triangle + Mouse Scroll
            var switchWeapon = gameplay.AddAction("SwitchWeapon", InputActionType.Button);
            switchWeapon.AddBinding("<Keyboard>/q");
            switchWeapon.AddBinding("<Gamepad>/buttonNorth");

            var slot1 = gameplay.AddAction("WeaponSlot1", InputActionType.Button);
            slot1.AddBinding("<Keyboard>/1");

            var slot2 = gameplay.AddAction("WeaponSlot2", InputActionType.Button);
            slot2.AddBinding("<Keyboard>/2");

            // Sprint: Left Shift (hold) + L3 (toggle/hold)
            var sprint = gameplay.AddAction("Sprint", InputActionType.Button);
            sprint.AddBinding("<Keyboard>/leftShift");

            var sprintToggle = gameplay.AddAction("SprintToggle", InputActionType.Button);
            sprintToggle.AddBinding("<Gamepad>/leftStickPress");

            // Global Map (always active so Pause works even when Gameplay map is disabled)
            var global = new InputActionMap("Global");
            var pause = global.AddAction("Pause", InputActionType.Button);
            pause.AddBinding("<Keyboard>/escape");
            pause.AddBinding("<Keyboard>/p");
            pause.AddBinding("<Gamepad>/start"); // PS4 Options button

            asset.AddActionMap(gameplay);
            asset.AddActionMap(global);
            return asset;
        }
    }
}
