using System;
using System.Collections.Generic;
using UnityEngine;
using RIFT.Audio;
using RIFT.Core;
using RIFT.Input;
using RIFT.Player;

namespace RIFT.Weapons
{
    [Serializable]
    public class WeaponSlot
    {
        public WeaponData data;
        public WeaponViewVisual visual;

        [NonSerialized] public int currentAmmo;
        [NonSerialized] public int reserveAmmo;
    }

    /// <summary>
    /// Upgraded modular FPS weapon controller:
    /// - Isolated per-shot AudioSource firing (zero looping / zero pitch corruption)
    /// - Staged tactical reload audio (MagOut -> MagInsert -> BoltRack) cancelled cleanly on disable/switch
    /// - Muzzle flash, muzzle smoke, spinning brass shell casings from Socket_Eject, tracers, and surface impact SFX/VFX
    /// - Full sway/bob/ADS/recoil presentation forwarding
    /// </summary>
    public class WeaponController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private MonoBehaviour inputSource;
        [SerializeField] private Transform aimOrigin;
        [SerializeField] private PlayerCameraController cameraController;
        [SerializeField] private PlayerController playerController;
        [SerializeField] private LayerMask hitLayers = ~0;

        [Header("Weapons")]
        [SerializeField] private List<WeaponSlot> weaponSlots = new List<WeaponSlot>();

        private IPlayerInput _input;
        private int _activeIndex;
        private float _nextFireTime;
        private bool _isReloading;
        private float _reloadStartTime;
        private float _reloadDuration;
        private bool _playedMagInsertSound;
        private bool _playedBoltRackSound;
        private bool _triggerReleasedSinceShot = true;
        private float _nextEmptyClickTime;

        private readonly RaycastHit[] _raycastBuffer = new RaycastHit[8];

        public WeaponData ActiveWeaponData => HasValidWeapon ? weaponSlots[_activeIndex].data : null;
        public int CurrentAmmo => HasValidWeapon ? weaponSlots[_activeIndex].currentAmmo : 0;
        public int ReserveAmmo => HasValidWeapon ? weaponSlots[_activeIndex].reserveAmmo : 0;
        public int MagazineCapacity => HasValidWeapon ? weaponSlots[_activeIndex].data.magazineCapacity : 0;
        public bool IsReloading => _isReloading;
        public float ReloadProgress => _isReloading && _reloadDuration > 0.01f
            ? Mathf.Clamp01((Time.time - _reloadStartTime) / _reloadDuration)
            : 0f;
        public bool IsAiming => _input != null && _input.IsAiming && !_isReloading;
        public int ActiveWeaponIndex => _activeIndex;
        public int WeaponCount => weaponSlots.Count;

        private bool HasValidWeapon => weaponSlots != null && weaponSlots.Count > 0 && _activeIndex >= 0 && _activeIndex < weaponSlots.Count && weaponSlots[_activeIndex].data != null;
        private bool CanOperateWeapon => isActiveAndEnabled && (GameManager.Instance == null || GameManager.Instance.CurrentState == GameState.Playing);

        public event Action<string, int, int, bool> OnAmmoChanged;
        public event Action OnWeaponFired;
        public event Action<bool> OnEnemyHit;

        private void Awake()
        {
            ResolveReferences();
            InitializeWeapons();
        }

        private void OnEnable()
        {
            ResolveReferences();
            if (_input != null)
            {
                _input.OnReloadPressed += TryStartReload;
                _input.OnSwitchWeaponPressed += SwitchToNextWeapon;
                _input.OnSelectWeaponSlot += SelectWeapon;
            }
            if (playerController != null)
            {
                playerController.OnJumped += HandlePlayerJumped;
                playerController.OnLanded += HandlePlayerLanded;
            }
        }

        private void OnDisable()
        {
            if (_input != null)
            {
                _input.OnReloadPressed -= TryStartReload;
                _input.OnSwitchWeaponPressed -= SwitchToNextWeapon;
                _input.OnSelectWeaponSlot -= SelectWeapon;
            }
            if (playerController != null)
            {
                playerController.OnJumped -= HandlePlayerJumped;
                playerController.OnLanded -= HandlePlayerLanded;
            }

            // Prevent reload or weapon audio from continuing after weapon is disabled
            CancelReload();
        }

        private void Start()
        {
            PrewarmEffects();
            SelectWeapon(0, true);
        }

        private void Update()
        {
            if (_input == null) ResolveReferences();
            if (!HasValidWeapon) return;

            if (!CanOperateWeapon)
            {
                if (_isReloading && GameManager.Instance != null && GameManager.Instance.CurrentState != GameState.Paused)
                {
                    CancelReload();
                }
                return;
            }

            WeaponSlot active = weaponSlots[_activeIndex];
            UpdateReloadLifecycle(active);

            if (active.visual != null)
            {
                float moveNorm = playerController != null ? playerController.NormalizedSpeed : 0f;
                bool sprinting = _input != null && _input.IsSprinting;
                Vector2 look = _input != null ? _input.LookDelta : Vector2.zero;
                active.visual.SetMotionState(IsAiming, sprinting, _isReloading, ReloadProgress, moveNorm, look);
            }

            if (_input == null) return;

            if (!_input.IsFiring)
            {
                _triggerReleasedSinceShot = true;
                return;
            }

            if (!_isReloading && (active.data.isAutomatic || _triggerReleasedSinceShot))
            {
                TryFire();
            }
        }

        public void ResetAllWeapons()
        {
            CancelReload();
            _nextFireTime = 0f;
            _triggerReleasedSinceShot = true;
            InitializeWeapons();
            SelectWeapon(0, true);
        }

        public void ResupplyAmmo(float reserveFraction = 0.5f)
        {
            for (int i = 0; i < weaponSlots.Count; i++)
            {
                WeaponSlot slot = weaponSlots[i];
                if (slot.data == null) continue;
                int add = Mathf.CeilToInt(slot.data.startingReserveAmmo * reserveFraction);
                slot.reserveAmmo = Mathf.Min(slot.data.maxReserveAmmo, slot.reserveAmmo + add);
            }
            NotifyAmmoChanged();
        }

        public void TryFire()
        {
            if (!CanOperateWeapon || !HasValidWeapon || _isReloading) return;
            if (Time.time < _nextFireTime) return;

            WeaponSlot slot = weaponSlots[_activeIndex];
            WeaponData data = slot.data;

            if (slot.currentAmmo <= 0)
            {
                if (slot.reserveAmmo > 0)
                {
                    TryStartReload();
                }
                else if (Time.time >= _nextEmptyClickTime)
                {
                    _nextEmptyClickTime = Time.time + 0.35f;
                    AudioManager.Instance?.PlayWeaponAction(data.emptySoundKey, 0.75f, interruptCurrent: false);
                }
                _triggerReleasedSinceShot = false;
                return;
            }

            _nextFireTime = Time.time + (1f / Mathf.Max(0.1f, data.fireRate));
            _triggerReleasedSinceShot = false;
            slot.currentAmmo--;

            PerformRaycastShot(slot);

            slot.visual?.TriggerFireVisual(data.kickbackDistance, data.recoilPitchAngle);
            cameraController?.AddRecoil(IsAiming ? data.recoilKick * 0.55f : data.recoilKick);
            AudioManager.Instance?.PlayWeaponShot(data.shootSoundKey, 0.90f);

            OnWeaponFired?.Invoke();
            NotifyAmmoChanged();

            if (slot.currentAmmo == 0 && slot.reserveAmmo > 0)
            {
                TryStartReload();
            }
        }

        public void TryStartReload()
        {
            if (!CanOperateWeapon || !HasValidWeapon || _isReloading) return;

            WeaponSlot slot = weaponSlots[_activeIndex];
            if (slot.currentAmmo >= slot.data.magazineCapacity || slot.reserveAmmo <= 0) return;

            _isReloading = true;
            _reloadStartTime = Time.time;
            _reloadDuration = Mathf.Max(0.5f, slot.data.reloadDuration);
            _playedMagInsertSound = false;
            _playedBoltRackSound = false;

            AudioManager.Instance?.PlayWeaponAction(slot.data.magOutSoundKey, 0.85f, interruptCurrent: true);
            NotifyAmmoChanged();
        }

        public void SwitchToNextWeapon()
        {
            if (!CanOperateWeapon || weaponSlots.Count <= 1) return;
            int nextIndex = (_activeIndex + 1) % weaponSlots.Count;
            SelectWeapon(nextIndex);
        }

        public void SelectWeapon(int index)
        {
            SelectWeapon(index, false);
        }

        private void SelectWeapon(int index, bool force)
        {
            if (weaponSlots.Count == 0) return;
            if (index < 0 || index >= weaponSlots.Count) return;
            if (!force && index == _activeIndex) return;

            CancelReload();
            _activeIndex = index;

            for (int i = 0; i < weaponSlots.Count; i++)
            {
                if (weaponSlots[i].visual != null)
                {
                    bool isSelected = i == _activeIndex;
                    weaponSlots[i].visual.gameObject.SetActive(isSelected);
                    if (isSelected && weaponSlots[i].data != null)
                    {
                        weaponSlots[i].visual.ConfigureFromData(weaponSlots[i].data);
                        weaponSlots[i].visual.PlayEquipAnimation();
                    }
                }
            }

            if (!force && CanOperateWeapon && ActiveWeaponData != null)
            {
                AudioManager.Instance?.PlayWeaponAction(ActiveWeaponData.switchSoundKey, 0.72f, interruptCurrent: true);
            }

            NotifyAmmoChanged();
        }

        private void UpdateReloadLifecycle(WeaponSlot active)
        {
            if (!_isReloading) return;

            float progress = ReloadProgress;

            if (!_playedMagInsertSound && progress >= 0.56f)
            {
                _playedMagInsertSound = true;
                AudioManager.Instance?.PlayWeaponAction(active.data.magInsertSoundKey, 0.90f, interruptCurrent: true);
            }

            if (!_playedBoltRackSound && progress >= 0.74f)
            {
                _playedBoltRackSound = true;
                AudioManager.Instance?.PlayWeaponAction(active.data.boltRackSoundKey, 0.85f, interruptCurrent: false);
            }

            if (progress >= 1f)
            {
                CompleteReload();
            }
        }

        private void CompleteReload()
        {
            _isReloading = false;
            if (!HasValidWeapon) return;

            WeaponSlot slot = weaponSlots[_activeIndex];
            int needed = slot.data.magazineCapacity - slot.currentAmmo;
            int toLoad = Mathf.Min(needed, slot.reserveAmmo);
            slot.currentAmmo += toLoad;
            slot.reserveAmmo -= toLoad;

            NotifyAmmoChanged();
        }

        private void CancelReload()
        {
            if (_isReloading)
            {
                _isReloading = false;
                _playedMagInsertSound = false;
                _playedBoltRackSound = false;
            }
            AudioManager.Instance?.StopWeaponActions();
        }

        private void PerformRaycastShot(WeaponSlot slot)
        {
            WeaponData data = slot.data;
            Transform originTransform = aimOrigin != null ? aimOrigin : transform;
            Vector3 rayOrigin = originTransform.position;
            Vector3 rayDir = ApplySpread(originTransform.forward, IsAiming ? data.aimSpreadDegrees : data.hipSpreadDegrees);

            Transform muzzleTf = slot.visual != null ? slot.visual.MuzzlePoint : originTransform;
            Vector3 muzzlePos = muzzleTf.position;
            Quaternion muzzleRot = muzzleTf.rotation;

            SpawnPooled(data.muzzleFlashPrefab, muzzlePos, muzzleRot);
            SpawnPooled(data.muzzleSmokePrefab, muzzlePos, muzzleRot);
            EjectShellCasing(slot);

            int hitCount = Physics.RaycastNonAlloc(rayOrigin, rayDir, _raycastBuffer, data.range, hitLayers, QueryTriggerInteraction.Ignore);

            bool foundHit = false;
            RaycastHit bestHit = default;
            float bestDist = float.MaxValue;
            Transform playerRoot = transform.root;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = _raycastBuffer[i];
                if (candidate.collider == null) continue;
                if (candidate.collider.transform.root == playerRoot) continue;

                if (candidate.distance < bestDist)
                {
                    bestDist = candidate.distance;
                    bestHit = candidate;
                    foundHit = true;
                }
            }

            Vector3 tracerEnd = foundHit ? bestHit.point : rayOrigin + rayDir * data.range;

            if (foundHit)
            {
                IDamageable damageable = bestHit.collider.GetComponentInParent<IDamageable>();
                if (damageable != null && damageable.IsAlive)
                {
                    bool wasAlive = damageable.IsAlive;
                    damageable.TakeDamage(data.damage, bestHit.point, bestHit.normal);
                    bool killed = wasAlive && !damageable.IsAlive;

                    SpawnPooled(
                        data.enemyHitEffectPrefab != null ? data.enemyHitEffectPrefab : data.impactEffectPrefab,
                        bestHit.point,
                        Quaternion.LookRotation(bestHit.normal));

                    AudioManager.Instance?.PlaySFX("HitMarker", killed ? 0.90f : 0.65f);
                    OnEnemyHit?.Invoke(killed);
                }
                else
                {
                    SpawnPooled(data.impactEffectPrefab, bestHit.point, Quaternion.LookRotation(bestHit.normal));
                    AudioManager.Instance?.PlaySFXAtPoint(data.impactSoundKey, bestHit.point, 0.65f);
                }
            }

            if (data.tracerPrefab != null)
            {
                GameObject tracerObj = SpawnPooled(data.tracerPrefab, muzzlePos, Quaternion.identity);
                if (tracerObj != null && tracerObj.TryGetComponent(out PooledVFX pooledVfx))
                {
                    pooledVfx.ConfigureTracer(muzzlePos, tracerEnd, 0.048f);
                }
            }
        }

        private void EjectShellCasing(WeaponSlot slot)
        {
            if (slot.data.shellCasingPrefab == null || slot.visual == null) return;
            Transform ejectTf = slot.visual.EjectPoint;
            if (ejectTf == null) return;

            GameObject shellObj = SpawnPooled(slot.data.shellCasingPrefab, ejectTf.position, ejectTf.rotation);
            if (shellObj != null && shellObj.TryGetComponent(out ShellCasing casing))
            {
                Vector3 rightDir = slot.visual.transform.right;
                Vector3 upDir = slot.visual.transform.up;
                Vector3 backDir = -slot.visual.transform.forward;

                Vector3 vel = rightDir * UnityEngine.Random.Range(1.7f, 2.5f)
                            + upDir * UnityEngine.Random.Range(1.1f, 1.8f)
                            + backDir * UnityEngine.Random.Range(0.2f, 0.6f);
                Vector3 spin = new Vector3(
                    UnityEngine.Random.Range(420f, 780f),
                    UnityEngine.Random.Range(-360f, 360f),
                    UnityEngine.Random.Range(320f, 680f));
                casing.Launch(vel, spin);
            }
        }

        private static Vector3 ApplySpread(Vector3 forward, float spreadDegrees)
        {
            if (spreadDegrees <= 0.001f) return forward;
            float spreadRad = spreadDegrees * Mathf.Deg2Rad;
            Vector2 rnd = UnityEngine.Random.insideUnitCircle * Mathf.Tan(spreadRad);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            if (right.sqrMagnitude < 0.001f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(forward, right).normalized;
            return (forward + right * rnd.x + up * rnd.y).normalized;
        }

        private static GameObject SpawnPooled(GameObject prefab, Vector3 pos, Quaternion rot)
        {
            if (prefab == null) return null;
            if (ObjectPool.Instance != null)
                return ObjectPool.Instance.Spawn(prefab, pos, rot);
            return Instantiate(prefab, pos, rot);
        }

        private void InitializeWeapons()
        {
            for (int i = 0; i < weaponSlots.Count; i++)
            {
                if (weaponSlots[i].data == null) continue;
                weaponSlots[i].currentAmmo = weaponSlots[i].data.magazineCapacity;
                weaponSlots[i].reserveAmmo = weaponSlots[i].data.startingReserveAmmo;
            }
        }

        private void PrewarmEffects()
        {
            if (ObjectPool.Instance == null) return;
            for (int i = 0; i < weaponSlots.Count; i++)
            {
                WeaponData data = weaponSlots[i].data;
                if (data == null) continue;
                ObjectPool.Instance.Prewarm(data.muzzleFlashPrefab, 8);
                ObjectPool.Instance.Prewarm(data.muzzleSmokePrefab, 8);
                ObjectPool.Instance.Prewarm(data.shellCasingPrefab, 16);
                ObjectPool.Instance.Prewarm(data.impactEffectPrefab, 12);
                ObjectPool.Instance.Prewarm(data.enemyHitEffectPrefab, 12);
                ObjectPool.Instance.Prewarm(data.tracerPrefab, 12);
            }
        }

        private void HandlePlayerJumped()
        {
            if (HasValidWeapon) weaponSlots[_activeIndex].visual?.TriggerJumpImpulse(landed: false);
        }

        private void HandlePlayerLanded()
        {
            if (HasValidWeapon) weaponSlots[_activeIndex].visual?.TriggerJumpImpulse(landed: true);
        }

        private void NotifyAmmoChanged()
        {
            if (!HasValidWeapon) return;
            WeaponSlot slot = weaponSlots[_activeIndex];
            OnAmmoChanged?.Invoke(slot.data.weaponName, slot.currentAmmo, slot.reserveAmmo, _isReloading);
        }

        private void ResolveReferences()
        {
            if (inputSource != null)
                _input = inputSource as IPlayerInput;
            if (_input == null)
                _input = GetComponent<IPlayerInput>() ?? GetComponentInParent<IPlayerInput>();
            if (playerController == null)
                playerController = GetComponent<PlayerController>() ?? GetComponentInParent<PlayerController>();
        }
    }
}
