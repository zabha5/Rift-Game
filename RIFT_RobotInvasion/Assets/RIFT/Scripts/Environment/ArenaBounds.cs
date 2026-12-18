using UnityEngine;

namespace RIFT.Environment
{
    /// <summary>
    /// Safety bounds safeguard in case any actor escapes the arena floor.
    /// </summary>
    public class ArenaBounds : MonoBehaviour
    {
        [SerializeField] private float minY = -5f;
        [SerializeField] private Vector3 safeReturnPosition = new Vector3(0f, 1.1f, -12f);

        public void CheckPosition(Transform actor)
        {
            if (actor != null && actor.position.y < minY)
            {
                actor.position = safeReturnPosition;
            }
        }
    }
}
