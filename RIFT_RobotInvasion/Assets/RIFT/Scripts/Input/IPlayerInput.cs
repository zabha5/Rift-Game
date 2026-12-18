using System;
using UnityEngine;

namespace RIFT.Input
{
    /// <summary>
    /// Hardware-agnostic input contract so gameplay scripts never depend on keyboard, PS4 controller, or future VR XR controllers.
    /// </summary>
    public interface IPlayerInput
    {
        Vector2 MoveInput { get; }
        Vector2 LookDelta { get; }
        bool IsGamepadLookActive { get; }
        bool IsSprinting { get; }
        bool IsFiring { get; }
        bool IsAiming { get; }

        float MouseSensitivity { get; set; }
        float ControllerSensitivity { get; set; }
        float StickDeadzone { get; set; }

        event Action OnJumpPressed;
        event Action OnReloadPressed;
        event Action OnSwitchWeaponPressed;
        event Action<int> OnSelectWeaponSlot;
        event Action OnPausePressed;

        void SetGameplayInputEnabled(bool enabled);
    }
}
