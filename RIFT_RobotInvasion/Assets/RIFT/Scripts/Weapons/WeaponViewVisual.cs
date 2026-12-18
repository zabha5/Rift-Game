using UnityEngine;

namespace RIFT.Weapons
{
    /// <summary>
    /// Full AAA first-person weapon presentation controller:
    /// - Smooth mouse/gamepad sway & walk/sprint bob
    /// - Crisp procedural recoil (kickback, climb, micro-roll)
    /// - Articulated moving parts (Charging_Handle blowback, Trigger pull, staged Magazine drop/insert)
    /// - First-person left-hand tracking onto Magazine/Charging_Handle during tactical reload
    /// - Smooth ADS sight alignment and draw/holster weapon switch animation
    /// </summary>
    public class WeaponViewVisual : MonoBehaviour
    {
        [Header("Weapon Sockets")]
        [SerializeField] private Transform muzzlePoint;
        [SerializeField] private Transform ejectPoint;
        [SerializeField] private Light muzzleLight;

        [Header("Articulated Parts (from Arsenal 128 Hierarchy)")]
        [SerializeField] private Transform magazineTransform;
        [SerializeField] private Transform boltTransform;
        [SerializeField] private Transform chargingHandleTransform;
        [SerializeField] private Transform triggerTransform;

        [Header("First-Person Arms")]
        [SerializeField] private Transform leftArmRoot;
        [SerializeField] private Transform rightArmRoot;

        [Header("Motion Tuning")]
        [SerializeField] private float poseLerpSpeed = 13f;
        [SerializeField] private float swayAmount = 0.012f;
        [SerializeField] private float swayMaxOffset = 0.032f;
        [SerializeField] private float swaySmooth = 10f;
        [SerializeField] private float bobFrequency = 9.5f;
        [SerializeField] private float bobAmplitude = 0.009f;

        private Vector3 _hipPos = new Vector3(0.20f, -0.19f, 0.36f);
        private Vector3 _aimPos = new Vector3(0f, -0.115f, 0.28f);
        private Vector3 _sprintPos = new Vector3(0.14f, -0.25f, 0.32f);
        private Vector3 _sprintEuler = new Vector3(14f, -26f, 8f);

        private Vector3 _magRestLocalPos;
        private Quaternion _magRestLocalRot;
        private Vector3 _boltRestLocalPos;
        private Vector3 _handleRestLocalPos;
        private Quaternion _triggerRestLocalRot;
        private Vector3 _leftArmRestPos;
        private Quaternion _leftArmRestRot;
        private bool _restCached;

        private float _recoilZ;
        private float _recoilPitch;
        private float _recoilRoll;
        private float _jumpVerticalImpulse;
        private float _boltCycle;
        private float _triggerPull;
        private float _muzzleLightTimer;
        private float _drawProgress = 1f;
        private float _bobTimer;
        private Vector3 _currentSway;

        private bool _isAiming;
        private bool _isSprinting;
        private bool _isReloading;
        private float _reloadProgress;
        private float _moveNormalized;
        private Vector2 _lookDelta;
        private float _boltTravelDistance = 0.055f;

        public Transform MuzzlePoint => muzzlePoint != null ? muzzlePoint : transform;
        public Transform EjectPoint => ejectPoint != null ? ejectPoint : MuzzlePoint;

        private void Awake()
        {
            CacheRestTransforms();
        }

        private void OnEnable()
        {
            CacheRestTransforms();
            ResetMovingParts();
            if (muzzleLight != null) muzzleLight.enabled = false;
        }

        private void OnDisable()
        {
            if (muzzleLight != null) muzzleLight.enabled = false;
            ResetMovingParts();
        }

        public void ConfigureFromData(WeaponData data)
        {
            if (data == null) return;
            _hipPos = data.hipLocalPosition;
            _aimPos = data.aimLocalPosition;
            _sprintPos = data.sprintLocalPosition;
            _sprintEuler = data.sprintLocalEuler;
            _boltTravelDistance = data.boltTravelDistance;
            transform.localPosition = _hipPos;
        }

        public void PlayEquipAnimation()
        {
            _drawProgress = 0f;
            _recoilZ = 0f;
            _recoilPitch = 0f;
            _recoilRoll = 0f;
            ResetMovingParts();
        }

        public void SetMotionState(bool aiming, bool sprinting, bool reloading, float reloadNormalized, float moveNormalized, Vector2 lookDelta)
        {
            _isAiming = aiming && !reloading;
            _isSprinting = sprinting && !aiming && !reloading;
            _isReloading = reloading;
            _reloadProgress = Mathf.Clamp01(reloadNormalized);
            _moveNormalized = Mathf.Clamp01(moveNormalized);
            _lookDelta = lookDelta;
        }

        public void TriggerJumpImpulse(bool landed)
        {
            _jumpVerticalImpulse = landed ? -0.042f : 0.026f;
        }

        public void TriggerFireVisual(float kickbackDistance, float pitchAngle)
        {
            float aimScale = _isAiming ? 0.55f : 1f;
            _recoilZ = Mathf.Min(_recoilZ + kickbackDistance * aimScale, kickbackDistance * 2.2f);
            _recoilPitch = Mathf.Min(_recoilPitch + pitchAngle * aimScale, pitchAngle * 2.4f);
            _recoilRoll = Random.Range(-1.4f, 1.4f) * aimScale;
            _boltCycle = 1f;
            _triggerPull = 1f;

            if (muzzleLight != null)
            {
                muzzleLight.enabled = true;
                _muzzleLightTimer = 0.042f;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // Equip draw sweep
            if (_drawProgress < 1f)
                _drawProgress = Mathf.MoveTowards(_drawProgress, 1f, dt * 3.8f);

            // Spring recoil & jump inertia recovery
            _recoilZ = Mathf.Lerp(_recoilZ, 0f, 16f * dt);
            _recoilPitch = Mathf.Lerp(_recoilPitch, 0f, 14f * dt);
            _recoilRoll = Mathf.Lerp(_recoilRoll, 0f, 15f * dt);
            _jumpVerticalImpulse = Mathf.Lerp(_jumpVerticalImpulse, 0f, 10f * dt);
            _boltCycle = Mathf.MoveTowards(_boltCycle, 0f, dt * 13f);
            _triggerPull = Mathf.MoveTowards(_triggerPull, 0f, dt * 11f);

            // Smooth look sway
            float swayScale = _isAiming ? 0.25f : 1f;
            Vector3 targetSway = new Vector3(
                Mathf.Clamp(-_lookDelta.x * swayAmount * swayScale, -swayMaxOffset, swayMaxOffset),
                Mathf.Clamp(-_lookDelta.y * swayAmount * swayScale, -swayMaxOffset, swayMaxOffset),
                0f);
            _currentSway = Vector3.Lerp(_currentSway, targetSway, swaySmooth * dt);

            // Walk/sprint weapon bob
            Vector3 bobOffset = Vector3.zero;
            if (_moveNormalized > 0.05f && !_isReloading)
            {
                float speedMult = _isSprinting ? 1.42f : 1f;
                float ampMult = _isAiming ? 0.22f : (_isSprinting ? 1.35f : 1f);
                _bobTimer += dt * bobFrequency * speedMult * (0.4f + _moveNormalized * 0.6f);
                bobOffset.x = Mathf.Cos(_bobTimer * 0.5f) * bobAmplitude * ampMult;
                bobOffset.y = Mathf.Abs(Mathf.Sin(_bobTimer)) * -bobAmplitude * ampMult;
            }
            else
            {
                // Subtle breathing idle motion
                _bobTimer += dt * 1.8f;
                bobOffset.y = Mathf.Sin(_bobTimer) * 0.0018f * (_isAiming ? 0.3f : 1f);
            }

            // Base pose selection
            Vector3 targetPos = _hipPos;
            Vector3 targetEuler = Vector3.zero;

            if (_isAiming)
            {
                targetPos = _aimPos;
            }
            else if (_isSprinting)
            {
                targetPos = _sprintPos;
                targetEuler = _sprintEuler;
            }

            if (_isReloading)
            {
                // Tilt rifle for clear visibility of magwell and bolt manipulation
                float reloadEnvelope = Mathf.Sin(_reloadProgress * Mathf.PI);
                targetPos = _hipPos + new Vector3(-0.025f, -0.045f, -0.02f) * reloadEnvelope;
                targetEuler = new Vector3(12f, -10f, 24f) * reloadEnvelope;
            }

            // Apply draw drop-in curve
            float drawDrop = (1f - SmoothStep(_drawProgress));
            targetPos += new Vector3(0f, -0.22f * drawDrop, -0.08f * drawDrop);
            targetEuler += new Vector3(32f * drawDrop, 0f, -12f * drawDrop);

            // Combine sway, bob, jump inertia, and recoil kick
            targetPos += _currentSway + bobOffset;
            targetPos.y += _jumpVerticalImpulse;
            targetPos.z -= _recoilZ;
            targetEuler += new Vector3(-_recoilPitch + _jumpVerticalImpulse * 90f, 0f, _recoilRoll);

            transform.localPosition = Vector3.Lerp(transform.localPosition, targetPos, poseLerpSpeed * dt);
            transform.localRotation = Quaternion.Slerp(transform.localRotation, Quaternion.Euler(targetEuler), poseLerpSpeed * dt);

            UpdateArticulatedParts();

            if (muzzleLight != null && muzzleLight.enabled)
            {
                _muzzleLightTimer -= dt;
                if (_muzzleLightTimer <= 0f)
                    muzzleLight.enabled = false;
            }
        }

        private void UpdateArticulatedParts()
        {
            if (!_restCached) return;

            // Trigger pull during fire
            if (triggerTransform != null)
            {
                triggerTransform.localRotation = _triggerRestLocalRot * Quaternion.Euler(_triggerPull * 24f, 0f, 0f);
            }

            // Bolt carrier reciprocates on every shot; charging handle pulls cleanly during reload Stage 3 (0.64 -> 0.88)
            float reloadHandlePull = 0f;
            if (_isReloading && _reloadProgress >= 0.64f && _reloadProgress <= 0.88f)
            {
                float u = (_reloadProgress - 0.64f) / 0.24f;
                reloadHandlePull = Mathf.Sin(u * Mathf.PI);
            }
            if (boltTransform != null)
            {
                float boltOffset = Mathf.Max(_boltCycle, reloadHandlePull) * _boltTravelDistance;
                boltTransform.localPosition = _boltRestLocalPos + new Vector3(0f, 0f, -boltOffset);
            }
            if (chargingHandleTransform != null)
            {
                float handleOffset = (boltTransform != null ? reloadHandlePull : Mathf.Max(_boltCycle, reloadHandlePull)) * _boltTravelDistance;
                chargingHandleTransform.localPosition = _handleRestLocalPos + new Vector3(0f, 0f, -handleOffset);
            }

            // Staged magazine eject & re-insert animation during reload
            if (magazineTransform != null)
            {
                if (_isReloading && _reloadProgress < 0.64f)
                {
                    if (_reloadProgress < 0.28f)
                    {
                        // Stage 1: Pull empty magazine straight down and away
                        float u = SmoothStep(_reloadProgress / 0.28f);
                        magazineTransform.localPosition = _magRestLocalPos + new Vector3(-0.02f * u, -0.24f * u, -0.02f * u);
                        magazineTransform.localRotation = _magRestLocalRot * Quaternion.Euler(14f * u, 0f, -10f * u);
                    }
                    else if (_reloadProgress < 0.36f)
                    {
                        // Brief swap off-screen below
                        magazineTransform.localPosition = _magRestLocalPos + new Vector3(-0.03f, -0.28f, -0.03f);
                        magazineTransform.localRotation = _magRestLocalRot * Quaternion.Euler(16f, 0f, -10f);
                    }
                    else
                    {
                        // Stage 2: Seat fresh magazine firmly upward into magwell
                        float u = SmoothStep((_reloadProgress - 0.36f) / 0.28f);
                        float inv = 1f - u;
                        magazineTransform.localPosition = _magRestLocalPos + new Vector3(-0.02f * inv, -0.24f * inv, -0.015f * inv);
                        magazineTransform.localRotation = _magRestLocalRot * Quaternion.Euler(12f * inv, 0f, -8f * inv);
                    }
                }
                else
                {
                    magazineTransform.localPosition = _magRestLocalPos;
                    magazineTransform.localRotation = _magRestLocalRot;
                }
            }

            // Animate left tactical arm to follow magazine during reload and charging handle on bolt rack
            if (leftArmRoot != null)
            {
                if (_isReloading)
                {
                    if (_reloadProgress < 0.64f && magazineTransform != null)
                    {
                        Vector3 magDelta = magazineTransform.localPosition - _magRestLocalPos;
                        leftArmRoot.localPosition = _leftArmRestPos + magDelta * 0.72f + new Vector3(0.01f, -0.03f, -0.06f);
                        leftArmRoot.localRotation = _leftArmRestRot * Quaternion.Euler(10f, 12f, -8f);
                    }
                    else if (_reloadProgress < 0.90f)
                    {
                        leftArmRoot.localPosition = _leftArmRestPos + new Vector3(0.02f, 0.045f, -0.08f - reloadHandlePull * 0.05f);
                        leftArmRoot.localRotation = _leftArmRestRot * Quaternion.Euler(-8f, 10f, 12f);
                    }
                    else
                    {
                        float u = (_reloadProgress - 0.90f) / 0.10f;
                        leftArmRoot.localPosition = Vector3.Lerp(leftArmRoot.localPosition, _leftArmRestPos, u);
                        leftArmRoot.localRotation = Quaternion.Slerp(leftArmRoot.localRotation, _leftArmRestRot, u);
                    }
                }
                else
                {
                    leftArmRoot.localPosition = Vector3.Lerp(leftArmRoot.localPosition, _leftArmRestPos, 16f * Time.deltaTime);
                    leftArmRoot.localRotation = Quaternion.Slerp(leftArmRoot.localRotation, _leftArmRestRot, 16f * Time.deltaTime);
                }
            }
        }

        private void CacheRestTransforms()
        {
            if (_restCached) return;
            if (magazineTransform != null)
            {
                _magRestLocalPos = magazineTransform.localPosition;
                _magRestLocalRot = magazineTransform.localRotation;
            }
            if (boltTransform != null)
                _boltRestLocalPos = boltTransform.localPosition;
            if (chargingHandleTransform != null)
                _handleRestLocalPos = chargingHandleTransform.localPosition;
            if (triggerTransform != null)
                _triggerRestLocalRot = triggerTransform.localRotation;
            if (leftArmRoot != null)
            {
                _leftArmRestPos = leftArmRoot.localPosition;
                _leftArmRestRot = leftArmRoot.localRotation;
            }
            _restCached = true;
        }

        private void ResetMovingParts()
        {
            if (!_restCached) return;
            if (magazineTransform != null)
            {
                magazineTransform.localPosition = _magRestLocalPos;
                magazineTransform.localRotation = _magRestLocalRot;
            }
            if (boltTransform != null)
                boltTransform.localPosition = _boltRestLocalPos;
            if (chargingHandleTransform != null)
                chargingHandleTransform.localPosition = _handleRestLocalPos;
            if (triggerTransform != null)
                triggerTransform.localRotation = _triggerRestLocalRot;
            if (leftArmRoot != null)
            {
                leftArmRoot.localPosition = _leftArmRestPos;
                leftArmRoot.localRotation = _leftArmRestRot;
            }
        }

        private static float SmoothStep(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }
    }
}
