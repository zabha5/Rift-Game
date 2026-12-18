using UnityEngine;

namespace RIFT.Core
{
    /// <summary>
    /// Automatically returns a pooled VFX or tracer object back to ObjectPool after its lifetime expires.
    /// </summary>
    public class PooledVFX : MonoBehaviour
    {
        [SerializeField] private float lifetime = 0.5f;

        private float _timer;
        private ParticleSystem[] _particles;
        private LineRenderer _lineRenderer;
        private Light _light;
        private float _initialLightIntensity;

        private void Awake()
        {
            _particles = GetComponentsInChildren<ParticleSystem>(true);
            _lineRenderer = GetComponent<LineRenderer>();
            _light = GetComponentInChildren<Light>(true);
            if (_light != null)
                _initialLightIntensity = _light.intensity;
        }

        private void OnEnable()
        {
            _timer = lifetime;
            if (_particles != null)
            {
                for (int i = 0; i < _particles.Length; i++)
                {
                    _particles[i].Clear(true);
                    _particles[i].Play(true);
                }
            }
            if (_light != null)
                _light.intensity = _initialLightIntensity;
        }

        public void ConfigureTracer(Vector3 start, Vector3 end, float customLifetime = 0.06f)
        {
            lifetime = customLifetime;
            _timer = customLifetime;
            if (_lineRenderer != null)
            {
                _lineRenderer.positionCount = 2;
                _lineRenderer.SetPosition(0, start);
                _lineRenderer.SetPosition(1, end);
            }
        }

        private void Update()
        {
            _timer -= Time.deltaTime;
            if (_light != null && lifetime > 0f)
            {
                _light.intensity = _initialLightIntensity * Mathf.Clamp01(_timer / lifetime);
            }

            if (_timer <= 0f)
            {
                if (ObjectPool.Instance != null)
                    ObjectPool.Instance.Despawn(gameObject);
                else
                    gameObject.SetActive(false);
            }
        }
    }
}
