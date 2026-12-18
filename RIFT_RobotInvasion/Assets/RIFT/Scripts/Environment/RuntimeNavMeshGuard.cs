using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace RIFT.Environment
{
    /// <summary>
    /// Guarantees a valid walkable NavMesh is active at runtime in both Unity Editor and standalone PC builds.
    /// If serialized NavMeshData is absent for any reason, builds the NavMesh immediately on Awake.
    /// </summary>
    [RequireComponent(typeof(NavMeshSurface))]
    public class RuntimeNavMeshGuard : MonoBehaviour
    {
        private NavMeshSurface _surface;

        private void Awake()
        {
            _surface = GetComponent<NavMeshSurface>();
            if (_surface == null) return;

            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            if (_surface.navMeshData == null || tri.vertices == null || tri.vertices.Length == 0)
            {
                _surface.BuildNavMesh();
            }
        }
    }
}
