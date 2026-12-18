using UnityEngine;
using RIFT.Audio;
using RIFT.Multiplayer;

namespace RIFT.VR
{
    /// <summary>
    /// Tracked VR weapon attached to the player's right hand controller.
    /// Manages local ammo, reloading, tactile haptics, and submits firing requests to the authoritative NGO server.
    /// </summary>
    public class VRWeaponHandler : MonoBehaviour
    {
        [SerializeField] private NetworkPlayerController networkPlayer;
        [SerializeField] private Transform muzzlePoint;
        [SerializeField] private int magazineSize = 30;
        [SerializeField] private float fireRate = 8f;
        [SerializeField] private float reloadDuration = 1.8f;

        private int _currentAmmo;
        private float _nextFireTime;
        private bool _isReloading;
        private float _reloadEndTime;

        public int CurrentAmmo => _currentAmmo;
        public int MagazineSize => magazineSize;
        public bool IsReloading => _isReloading;

        private void Awake()
        {
            _currentAmmo = magazineSize;
            if (networkPlayer == null) networkPlayer = GetComponentInParent<NetworkPlayerController>();
        }

        private void Update()
        {
            if (_isReloading && Time.time >= _reloadEndTime)
            {
                _isReloading = false;
                _currentAmmo = magazineSize;
                AudioManager.Instance?.PlayWeaponAction("BoltRack", 0.85f);
            }
        }

        public void TryFire(VRPlayerRig rig)
        {
            if (_isReloading || Time.time < _nextFireTime) return;

            if (_currentAmmo <= 0)
            {
                AudioManager.Instance?.PlayWeaponAction("EmptyClick", 0.75f);
                TryStartReload(rig);
                return;
            }

            _nextFireTime = Time.time + (1f / Mathf.Max(0.5f, fireRate));
            _currentAmmo--;

            Transform origin = muzzlePoint != null ? muzzlePoint : transform;
            networkPlayer?.RequestFireServerRpc(origin.position, origin.forward);
            rig?.TriggerRightHandHaptics(0.55f, 0.055f);

            if (_currentAmmo == 0)
                TryStartReload(rig);
        }

        public void TryStartReload(VRPlayerRig rig)
        {
            if (_isReloading || _currentAmmo >= magazineSize) return;
            _isReloading = true;
            _reloadEndTime = Time.time + reloadDuration;
            AudioManager.Instance?.PlayWeaponAction("MagOut", 0.85f, interruptCurrent: true);
            rig?.TriggerRightHandHaptics(0.28f, 0.12f);
        }
    }
}
