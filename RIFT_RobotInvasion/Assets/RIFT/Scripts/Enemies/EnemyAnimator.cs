using UnityEngine;

namespace RIFT.Enemies
{
    /// <summary>
    /// Bridges EnemyAI state transitions to the Animator Controller built from the imported ModularRobots.fbx clips:
    /// StaticIdle, CombatIdle, Walk, Run, BasicAttack, GetHit, Death.
    /// </summary>
    public class EnemyAnimator : MonoBehaviour
    {
        [SerializeField] private Animator animator;

        // Animator parameter hashes matching AC_RiftRobot.controller
        private static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");
        private static readonly int IsAlertHash = Animator.StringToHash("IsAlert");
        private static readonly int AttackTriggerHash = Animator.StringToHash("Attack");
        private static readonly int GetHitTriggerHash = Animator.StringToHash("GetHit");
        private static readonly int DieTriggerHash = Animator.StringToHash("Die");
        private static readonly int IsDeadHash = Animator.StringToHash("IsDead");

        private void Awake()
        {
            if (animator == null)
                animator = GetComponentInChildren<Animator>();
        }

        public void ResetAnimator()
        {
            if (animator == null) return;
            animator.Rebind();
            animator.Update(0f);
            animator.SetBool(IsDeadHash, false);
            animator.SetBool(IsAlertHash, false);
            animator.SetFloat(MoveSpeedHash, 0f);
        }

        public void SetLocomotion(float speed, bool isAlert)
        {
            if (animator == null) return;
            animator.SetFloat(MoveSpeedHash, speed, 0.08f, Time.deltaTime);
            animator.SetBool(IsAlertHash, isAlert);
        }

        public void TriggerAttack()
        {
            if (animator == null) return;
            animator.ResetTrigger(GetHitTriggerHash);
            animator.SetTrigger(AttackTriggerHash);
        }

        public void TriggerHit()
        {
            if (animator == null) return;
            animator.SetTrigger(GetHitTriggerHash);
        }

        public void TriggerDeath()
        {
            if (animator == null) return;
            animator.ResetTrigger(AttackTriggerHash);
            animator.ResetTrigger(GetHitTriggerHash);
            animator.SetBool(IsDeadHash, true);
            animator.SetFloat(MoveSpeedHash, 0f);
            animator.SetTrigger(DieTriggerHash);
        }
    }
}
