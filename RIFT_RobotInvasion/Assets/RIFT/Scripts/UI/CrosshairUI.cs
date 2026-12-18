using UnityEngine;
using UnityEngine.UI;

namespace RIFT.UI
{
    /// <summary>
    /// Dynamic sci-fi reticle with bloom on fire/movement, ADS tightening, and enemy hit-marker flash.
    /// </summary>
    public class CrosshairUI : MonoBehaviour
    {
        [SerializeField] private RectTransform topTick;
        [SerializeField] private RectTransform bottomTick;
        [SerializeField] private RectTransform leftTick;
        [SerializeField] private RectTransform rightTick;
        [SerializeField] private Image hitMarkerImage;

        [Header("Spread Settings")]
        [SerializeField] private float baseGap = 11f;
        [SerializeField] private float aimGap = 5f;
        [SerializeField] private float maxBloomGap = 24f;
        [SerializeField] private float fireKick = 7f;
        [SerializeField] private float smoothSpeed = 14f;

        private float _currentGap;
        private float _fireBloom;
        private float _hitMarkerTimer;

        private void Awake()
        {
            _currentGap = baseGap;
            if (hitMarkerImage != null)
            {
                Color c = hitMarkerImage.color;
                c.a = 0f;
                hitMarkerImage.color = c;
            }
        }

        public void SetCrosshairState(bool isAiming, float moveNormalized)
        {
            float target = isAiming ? aimGap : baseGap + moveNormalized * 7f;
            target = Mathf.Min(maxBloomGap, target + _fireBloom);
            _currentGap = Mathf.Lerp(_currentGap, target, smoothSpeed * Time.unscaledDeltaTime);
            _fireBloom = Mathf.Lerp(_fireBloom, 0f, 12f * Time.unscaledDeltaTime);

            if (topTick != null) topTick.anchoredPosition = new Vector2(0f, _currentGap);
            if (bottomTick != null) bottomTick.anchoredPosition = new Vector2(0f, -_currentGap);
            if (leftTick != null) leftTick.anchoredPosition = new Vector2(-_currentGap, 0f);
            if (rightTick != null) rightTick.anchoredPosition = new Vector2(_currentGap, 0f);

            if (hitMarkerImage != null && _hitMarkerTimer > 0f)
            {
                _hitMarkerTimer -= Time.unscaledDeltaTime;
                Color c = hitMarkerImage.color;
                c.a = Mathf.Clamp01(_hitMarkerTimer / 0.14f);
                hitMarkerImage.color = c;
            }
        }

        public void NotifyShotFired()
        {
            _fireBloom = Mathf.Min(12f, _fireBloom + fireKick);
        }

        public void NotifyEnemyHit(bool isKill)
        {
            if (hitMarkerImage == null) return;
            hitMarkerImage.color = isKill
                ? new Color(1f, 0.15f, 0.15f, 1f)
                : new Color(0f, 0.85f, 1f, 1f);
            _hitMarkerTimer = isKill ? 0.22f : 0.14f;
        }
    }
}
