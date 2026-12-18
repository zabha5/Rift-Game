// RIFT Weapon.cs — paste into Unity, attach to Weapon prefab root
// See Documentation §5. Requires: XR Grab Interactable, Muzzle, Grip_R/Grip_L
using UnityEngine;
public class Weapon : MonoBehaviour {
 public Transform muzzle; public Transform gripR; public Transform gripL;
 public float fireRate=8f; public int damage=25; float lastShot;
 public void Fire(){ if(Time.time-lastShot<1f/fireRate) return; lastShot=Time.time; /* Raycast from muzzle, spawn tracer, haptic, muzzle FX */ }
 public void Reload(){ /* Play reload anim, swap Energy_Cell */ }
}
