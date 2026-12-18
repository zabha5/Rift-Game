// RIFT WaveManager.cs — Server only, spawns waves at gates, cap 12 active
using UnityEngine;
public class WaveManager : MonoBehaviour {
 public int wave=1; public int maxActive=12;
 public void StartWave(int n){ /* Scout 4+2N, Soldier 2+N, Flying N/2 */ }
}
