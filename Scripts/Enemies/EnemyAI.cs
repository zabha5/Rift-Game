// RIFT EnemyAI.cs — Server only, NavMeshAgent for Scout/Soldier, steering for Flying
using UnityEngine; using UnityEngine.AI;
public class EnemyAI : MonoBehaviour {
 public float health=100; public float speed=3.5f; NavMeshAgent agent;
 void Start(){ agent=GetComponent<NavMeshAgent>(); }
 public void TakeDamage(float dmg, Vector3 hitPos){ health-=dmg; if(health<=0) Die(); }
 void Die(){ /* Trigger Death anim, spawn debris, NetworkObject.Despawn */ }
}
