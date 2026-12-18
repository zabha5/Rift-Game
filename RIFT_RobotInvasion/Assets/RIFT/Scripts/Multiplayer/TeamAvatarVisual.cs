using UnityEngine;
using UnityEngine.UI;
using RIFT.Multiplayer;

namespace RIFT.Multiplayer
{
    /// <summary>
    /// Controls visual team distinction (Team A Blue vs Team B Red materials, glowing team chevron/nameplate)
    /// and drives upper-body/head/hand pose visualization on the imported infantry-soldier.glb rigged avatar.
    /// </summary>
    public class TeamAvatarVisual : MonoBehaviour
    {
        [Header("Rig & Renderers")]
        [SerializeField] private SkinnedMeshRenderer bodyRenderer;
        [SerializeField] private Material[] teamBlueMaterials;
        [SerializeField] private Material[] teamRedMaterials;

        [Header("Bones (from infantry-soldier.glb)")]
        [SerializeField] private Transform headBone;
        [SerializeField] private Transform leftHandBone;
        [SerializeField] private Transform rightHandBone;

        [Header("Team Identification Marker")]
        [SerializeField] private Renderer teamBeaconRenderer;
        [SerializeField] private Text overheadNameText;
        [SerializeField] private GameObject overheadCanvasRoot;

        private static readonly Color BlueColor = new Color(0.18f, 0.56f, 1f, 1f);
        private static readonly Color RedColor = new Color(0.95f, 0.22f, 0.18f, 1f);
        private MaterialPropertyBlock _beaconMpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            _beaconMpb = new MaterialPropertyBlock();
            if (bodyRenderer == null) bodyRenderer = GetComponentInChildren<SkinnedMeshRenderer>(true);
        }

        public void ApplyTeamVisuals(TeamId team, string displayName, bool isLocalOwner)
        {
            if (bodyRenderer != null)
            {
                if (team == TeamId.Red && teamRedMaterials != null && teamRedMaterials.Length > 0)
                    bodyRenderer.sharedMaterials = teamRedMaterials;
                else if (teamBlueMaterials != null && teamBlueMaterials.Length > 0)
                    bodyRenderer.sharedMaterials = teamBlueMaterials;

                // Hide full body mesh for owning VR camera so player never clips inside own head
                bodyRenderer.enabled = !isLocalOwner;
            }

            if (overheadCanvasRoot != null)
                overheadCanvasRoot.SetActive(!isLocalOwner);

            Color teamCol = team == TeamId.Red ? RedColor : BlueColor;
            if (overheadNameText != null)
            {
                string tag = team == TeamId.Red ? "[RED]" : (team == TeamId.Blue ? "[BLUE]" : "");
                overheadNameText.text = $"{tag} {displayName}";
                overheadNameText.color = teamCol;
            }

            if (teamBeaconRenderer != null)
            {
                teamBeaconRenderer.enabled = !isLocalOwner;
                teamBeaconRenderer.GetPropertyBlock(_beaconMpb);
                _beaconMpb.SetColor(BaseColorId, teamCol);
                _beaconMpb.SetColor(EmissionColorId, teamCol * 2.4f);
                teamBeaconRenderer.SetPropertyBlock(_beaconMpb);
            }
        }

        public void SetAliveVisual(bool alive)
        {
            if (bodyRenderer != null) bodyRenderer.gameObject.SetActive(alive);
            if (teamBeaconRenderer != null) teamBeaconRenderer.gameObject.SetActive(alive);
        }

        public void ApplySyncedUpperBodyPose(Quaternion headWorldRot, Vector3 leftHandWorldPos, Quaternion leftHandWorldRot, Vector3 rightHandWorldPos, Quaternion rightHandWorldRot)
        {
            if (headBone != null)
                headBone.rotation = Quaternion.Slerp(headBone.rotation, headWorldRot, 14f * Time.deltaTime);

            if (leftHandBone != null)
            {
                leftHandBone.position = Vector3.Lerp(leftHandBone.position, leftHandWorldPos, 16f * Time.deltaTime);
                leftHandBone.rotation = Quaternion.Slerp(leftHandBone.rotation, leftHandWorldRot, 16f * Time.deltaTime);
            }

            if (rightHandBone != null)
            {
                rightHandBone.position = Vector3.Lerp(rightHandBone.position, rightHandWorldPos, 16f * Time.deltaTime);
                rightHandBone.rotation = Quaternion.Slerp(rightHandBone.rotation, rightHandWorldRot, 16f * Time.deltaTime);
            }
        }
    }
}
