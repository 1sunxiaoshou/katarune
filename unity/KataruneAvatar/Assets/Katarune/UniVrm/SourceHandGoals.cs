using UnityEngine;
namespace Katarune.Avatar
{
    internal sealed class SourceHandGoals : MonoBehaviour
    {
        internal Animator animator;
        private int count;
        private void OnAnimatorIK(int layerIndex)
        {
            if(count++%90==0) Debug.Log($"IKINFO {animator.humanScale:F3} {animator.bodyPosition:F3} {animator.GetIKPosition(AvatarIKGoal.LeftHand):F3} {animator.GetIKPosition(AvatarIKGoal.RightHand):F3}");
            animator.SetIKPositionWeight(AvatarIKGoal.LeftHand,1);
            animator.SetIKPositionWeight(AvatarIKGoal.RightHand,1);
            animator.SetIKRotationWeight(AvatarIKGoal.LeftHand,1);
            animator.SetIKRotationWeight(AvatarIKGoal.RightHand,1);
        }
    }
}
