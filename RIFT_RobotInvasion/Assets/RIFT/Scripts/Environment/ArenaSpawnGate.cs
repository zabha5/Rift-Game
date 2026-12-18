using UnityEngine;

namespace RIFT.Environment
{
    /// <summary>
    /// Marks a robot spawn gate in the arena with optional visual pulse on spawn.
    /// </summary>
    public class ArenaSpawnGate : MonoBehaviour
    {
        [SerializeField] private Light gateLight;
        [SerializeField] private float baseIntensity = 2.5f;
        [SerializeField] private float pulseIntensity = 6.5f;
        [SerializeField] private float pulseDecaySpeed = 4f;

        private float _currentIntensity;

        private void Awake()
        {
            _currentIntensity = baseIntensity;
            if (gateLight != null)
                gateLight.intensity = baseIntensity;
        }

        public void TriggerSpawnPulse()
        {
            _currentIntensity = pulseIntensity;
            if (gateLight != null)
                gateLight.intensity = _currentIntensity;
        }

        private void Update()
        {
            if (gateLight == null) return;
            if (_currentIntensity > baseIntensity + 0.01f)
            {
                _currentIntensity = Mathf.Lerp(_currentIntensity, baseIntensity, pulseDecaySpeed * Time.deltaTime);
                gateLight.intensity = _currentIntensity;
            }
        }
    }
}
