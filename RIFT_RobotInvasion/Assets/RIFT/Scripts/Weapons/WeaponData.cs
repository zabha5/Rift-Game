using UnityEngine;

namespace RIFT.Weapons
{
    [CreateAssetMenu(fileName = "NewWeaponData", menuName = "RIFT/Weapons/Weapon Data")]
    public class WeaponData : ScriptableObject
    {
        [Header("Identity")]
        public string weaponName = "SCAR-L MK16";
        public bool isAutomatic = true;

        [Header("Combat Stats")]
        [Min(1f)] public float damage = 25f;
        [Min(0.5f)] public float fireRate = 8f; // Shots per second
        [Min(1f)] public float range = 140f;
        [Range(0f, 5f)] public float hipSpreadDegrees = 0.85f;
        [Range(0f, 3f)] public float aimSpreadDegrees = 0.14f;
        [Range(0f, 5f)] public float recoilKick = 0.9f;

        [Header("Ammunition")]
        [Min(1)] public int magazineCapacity = 30;
        [Min(0)] public int startingReserveAmmo = 120;
        [Min(0)] public int maxReserveAmmo = 240;
        [Min(0.4f)] public float reloadDuration = 1.95f;

        [Header("Audio Keys (Separate Dedicated Clips)")]
        public string shootSoundKey = "RifleShoot";
        public string magOutSoundKey = "MagOut";
        public string magInsertSoundKey = "MagInsert";
        public string boltRackSoundKey = "BoltRack";
        public string emptySoundKey = "EmptyClick";
        public string switchSoundKey = "WeaponSwitch";
        public string impactSoundKey = "ImpactMetal";

        [Header("VFX Prefabs")]
        public GameObject muzzleFlashPrefab;
        public GameObject muzzleSmokePrefab;
        public GameObject shellCasingPrefab;
        public GameObject impactEffectPrefab;
        public GameObject enemyHitEffectPrefab;
        public GameObject tracerPrefab;

        [Header("First-Person Presentation")]
        public Vector3 hipLocalPosition = new Vector3(0.20f, -0.19f, 0.36f);
        public Vector3 aimLocalPosition = new Vector3(0.0f, -0.115f, 0.28f);
        public Vector3 sprintLocalPosition = new Vector3(0.14f, -0.25f, 0.32f);
        public Vector3 sprintLocalEuler = new Vector3(14f, -26f, 8f);
        public float kickbackDistance = 0.042f;
        public float recoilPitchAngle = 3.2f;
        public float boltTravelDistance = 0.055f;
    }
}
