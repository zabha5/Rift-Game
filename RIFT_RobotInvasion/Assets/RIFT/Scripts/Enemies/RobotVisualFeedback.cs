using UnityEngine;

namespace RIFT.Enemies
{
    /// <summary>
    /// Visual upgrade controller for the imported robot enemy (preserves original rig & animations).
    /// Adds emissive hit-flash via zero-allocation MaterialPropertyBlock, damaged spark particles below 55% HP,
    /// and visor sensor light intensification during combat / shutoff on death.
    /// </summary>
    [RequireComponent(typeof(EnemyHealth))]
    public class RobotVisualFeedback : MonoBehaviour
    {
        [SerializeField] private Light opticLight;
        [SerializeField] private ParticleSystem damagedSparks;
        [SerializeField] private Color hitFlashColor = new Color(2.4f, 0.45f, 0.2f, 1f);
        [SerializeField] private float hitFlashDuration = 0.14f;
        [SerializeField] private float baseOpticIntensity = 2.4f;

        private EnemyHealth _health;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _mpb;
        private float _flashTimer;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            _health = GetComponent<EnemyHealth>();
            _renderers = GetComponentsInChildren<Renderer>(true);
            _mpb = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            if (_health != null)
            {
                _health.OnDamaged += HandleDamaged;
                _health.OnDied += HandleDied;
            }
            ResetVisuals();
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.OnDamaged -= HandleDamaged;
                _health.OnDied -= HandleDied;
            }
        }

        public void ResetVisuals()
        {
            _flashTimer = 0f;
            ClearFlash();

            if (opticLight != null)
            {
                opticLight.enabled = true;
                opticLight.intensity = baseOpticIntensity;
            }

            if (damagedSparks != null)
            {
                damagedSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private void Update()
        {
            if (_flashTimer > 0f)
            {
                _flashTimer -= Time.deltaTime;
                if (_flashTimer <= 0f)
                    ClearFlash();
            }
        }

        private void HandleDamaged(float current, float max, Vector3 hitPoint)
        {
            _flashTimer = hitFlashDuration;
            ApplyFlash();

            if (damagedSparks != null && max > 0f && (current / max) <= 0.55f && !damagedSparks.isPlaying)
            {
                damagedSparks.Play();
            }
        }

        private void HandleDied()
        {
            _flashTimer = 0f;
            ClearFlash();

            if (opticLight != null)
                opticLight.enabled = false;

            if (damagedSparks != null)
                damagedSparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        private void ApplyFlash()
        {
            if (_renderers == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] == null || _renderers[i] is ParticleSystemRenderer) continue;
                _renderers[i].GetPropertyBlock(_mpb);
                _mpb.SetColor(EmissionColorId, hitFlashColor);
                _renderers[i].SetPropertyBlock(_mpb);
            }
        }

        private void ClearFlash()
        {
            if (_renderers == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] == null || _renderers[i] is ParticleSystemRenderer) continue;
                _renderers[i].SetPropertyBlock(null);
            }
        }
    }
}
