// RIFT LobbyManager.cs — Relay Code, Ready, Countdown -> Arena
using UnityEngine;
public class LobbyManager : MonoBehaviour {
 public int readyCount; public int maxPlayers=8;
 public void OnPlayerReady(){ readyCount++; if(readyCount>=maxPlayers) StartCountdown(); }
 void StartCountdown(){ /* 5s -> NetworkSceneManager.LoadScene("Arena_Main") */ }
}
