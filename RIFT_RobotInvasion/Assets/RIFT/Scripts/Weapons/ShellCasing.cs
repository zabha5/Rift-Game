using UnityEngine;
using RIFT.Core;

namespace RIFT.Weapons
{
    /// <summary>
    /// Pooled spinning brass shell casing ejected from Socket_Eject when firing.
    /// Lightweight kinematic arc with zero Rigidbody/Collider overhead per shot.
    /// </summary>
    public class ShellCasing : MonoBehaviour
    {
        [SerializeField] private float lifetime = 1.1f;
        [SerializeField] private float gravity = -14f;

        private Vector3 _velocity;
        private Vector3 _angularVelocity;
        private float _timer;

        public void Launch(Vector3 ejectionVelocity, Vector3 spin)
        {
            _velocity = ejectionVelocity;
            _angularVelocity = spin;
            _timer = lifetime;
        }

        private void OnEnable()
        {
            _timer = lifetime;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _velocity.y += gravity * dt;
            transform.position += _velocity * dt;
            transform.Rotate(_angularVelocity * dt, Space.Self);

            _timer -= dt;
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
