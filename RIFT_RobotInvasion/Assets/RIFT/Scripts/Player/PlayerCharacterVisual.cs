using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using RIFT.Core;

namespace RIFT.Player
{
    /// <summary>
    /// Integrates the user's uploaded infantry-soldier.glb full-body military character directly into the PC FPS Player:
    /// - During Main Menu: displays the soldier character cleanly in a live showcase view so the player sees their soldier immediately.
    /// - During First-Person Combat: renders real full-body soldier shadows (ShadowsOnly) with zero camera clipping.
    /// - Press [V] anytime in-game to toggle between First-Person tactical ADS view and Third-Person over-the-shoulder view!
    /// </summary>
    public class PlayerCharacterVisual : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private GameObject soldierBodyRoot;
        [SerializeField] private Transform mainCameraTransform;
        [SerializeField] private Camera weaponOverlayCamera;
        [SerializeField] private GameObject thirdPersonWeaponVisual;
        [SerializeField] private CharacterController characterController;

        [Header("Camera Offsets")]
        [SerializeField] private Vector3 firstPersonCamLocalPos = Vector3.zero;
        [SerializeField] private Vector3 thirdPersonCamLocalPos = new Vector3(0.55f, 0.22f, -2.75f);
        [SerializeField] private Vector3 menuShowcaseCamLocalPos = new Vector3(0.75f, -0.05f, 2.55f);
        [SerializeField] private float cameraLerpSpeed = 10f;

        private Renderer[] _bodyRenderers;
        private bool _thirdPersonActive;
        private bool _inMainMenuShowcase;
        private float _idleBobPhase;
        private Vector3 _bodyBaseLocalPos;

        public bool IsThirdPerson => _thirdPersonActive;

        private void Awake()
        {
            if (characterController == null)
                characterController = GetComponent<CharacterController>();

            if (soldierBodyRoot != null)
            {
                _bodyRenderers = soldierBodyRoot.GetComponentsInChildren<Renderer>(true);
                _bodyBaseLocalPos = soldierBodyRoot.transform.localPosition;
            }
        }

        private void Start()
        {
            ApplyVisualMode(forceImmediate: true);
        }

        private void Update()
        {
            bool menuNow = GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.MainMenu;
            if (menuNow != _inMainMenuShowcase)
            {
                _inMainMenuShowcase = menuNow;
                ApplyVisualMode(forceImmediate: true);
            }

            if (!menuNow && GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Playing)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.vKey.wasPressedThisFrame)
                {
                    _thirdPersonActive = !_thirdPersonActive;
                    ApplyVisualMode(forceImmediate: false);
                }
            }

            // Smoothly position camera for First-Person, Third-Person, or Main Menu Soldier Showcase
            if (mainCameraTransform != null)
            {
                if (_inMainMenuShowcase)
                {
                    mainCameraTransform.localPosition = Vector3.Lerp(mainCameraTransform.localPosition, menuShowcaseCamLocalPos, Time.unscaledDeltaTime * 6f);
                    Vector3 lookTarget = transform.position + new Vector3(0f, 0.35f, 0f);
                    mainCameraTransform.rotation = Quaternion.Slerp(
                        mainCameraTransform.rotation,
                        Quaternion.LookRotation(lookTarget - mainCameraTransform.position, Vector3.up),
                        Time.unscaledDeltaTime * 6f);
                }
                else
                {
                    Vector3 desiredLocal = _thirdPersonActive ? thirdPersonCamLocalPos : firstPersonCamLocalPos;
                    mainCameraTransform.localPosition = Vector3.Lerp(mainCameraTransform.localPosition, desiredLocal, Time.deltaTime * cameraLerpSpeed);
                    mainCameraTransform.localRotation = Quaternion.Slerp(mainCameraTransform.localRotation, Quaternion.identity, Time.deltaTime * cameraLerpSpeed);
                }
            }

            // Subtle breathing / tactical stride motion on soldier mesh
            if (soldierBodyRoot != null)
            {
                float speed = characterController != null ? new Vector3(characterController.velocity.x, 0f, characterController.velocity.z).magnitude : 0f;
                float freq = speed > 0.3f ? 8.5f : 1.6f;
                float amp = speed > 0.3f ? 0.035f : 0.008f;
                _idleBobPhase += Time.unscaledDeltaTime * freq;
                soldierBodyRoot.transform.localPosition = _bodyBaseLocalPos + new Vector3(0f, Mathf.Sin(_idleBobPhase) * amp, 0f);
            }
        }

        private void ApplyVisualMode(bool forceImmediate)
        {
            bool showFullBody = _inMainMenuShowcase || _thirdPersonActive;

            if (_bodyRenderers != null)
            {
                ShadowCastingMode mode = showFullBody ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
                foreach (var r in _bodyRenderers)
                {
                    if (r != null) r.shadowCastingMode = mode;
                }
            }

            if (thirdPersonWeaponVisual != null)
                thirdPersonWeaponVisual.SetActive(showFullBody);

            if (weaponOverlayCamera != null)
                weaponOverlayCamera.enabled = !showFullBody;

            if (forceImmediate && mainCameraTransform != null)
            {
                if (_inMainMenuShowcase)
                {
                    mainCameraTransform.localPosition = menuShowcaseCamLocalPos;
                    Vector3 lookTarget = transform.position + new Vector3(0f, 0.35f, 0f);
                    mainCameraTransform.LookAt(lookTarget);
                }
                else
                {
                    mainCameraTransform.localPosition = _thirdPersonActive ? thirdPersonCamLocalPos : firstPersonCamLocalPos;
                    mainCameraTransform.localRotation = Quaternion.identity;
                }
            }
        }
    }
}
