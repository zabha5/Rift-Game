using UnityEngine;

namespace RIFT.Core
{
    public interface IDamageable
    {
        bool IsAlive { get; }
        void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal);
    }
}
