// SittingPose.cs
// Location: Assets/Scripts/Player/SittingPose.cs
//
// Bends the player into a seated pose on the chairlift: thighs forward, shins
// hanging down, hands resting in the lap. No animation clip needed.
//
// Simpler than SkierPose. Skis need the feet in an exact place, so that one works
// BACKWARDS from the feet (inverse kinematics). Here the feet just hang, so we
// turn each joint by a fixed angle and let the rest follow (forward kinematics).
//
// Same frame order as SkierPose: undo in Update, the Animator writes the idle
// pose, bend again in LateUpdate. So the bending can never add up.
//
// SETUP: add to the player character, next to SkierPose. If it's missing,
// ChairliftState adds one with default settings and logs a warning.

using System.Collections.Generic;
using UnityEngine;
using RelaxingDrive.World; // Chairlift

namespace RelaxingDrive.Player
{
    public class SittingPose : MonoBehaviour
    {
        [Tooltip("How far the thighs swing forward, in degrees. 90 = level.")]
        [SerializeField, Range(0f, 110f)] private float thighDegrees = 82f;
        [Tooltip("Shins, in degrees from straight down. + = feet forward.")]
        [SerializeField, Range(-30f, 60f)] private float shinDegrees = 8f;
        [Tooltip("How far the back leans, in degrees. + = back against the seat.")]
        [SerializeField, Range(-20f, 30f)] private float leanBackDegrees = 6f;
        [Tooltip("How far the upper arms swing forward, in degrees.")]
        [SerializeField, Range(0f, 90f)] private float upperArmDegrees = 20f;
        [Tooltip("How far the forearms swing forward, in degrees from straight down.")]
        [SerializeField, Range(0f, 120f)] private float forearmDegrees = 70f;

        private class SavedBone
        {
            public Transform Bone;
            public Quaternion Rotation;
        }

        private readonly List<SavedBone> saved = new List<SavedBone>();
        private readonly Transform[] thighs = new Transform[2], shins = new Transform[2];
        private readonly Transform[] upperArms = new Transform[2], forearms = new Transform[2];
        private Transform hips, spine;

        private bool searched;
        private bool bent;
        private Chairlift lift; // null = not riding, do nothing

        /// <summary>Hips above the feet when standing, in metres. 0.95 if the rig can't say.</summary>
        public float StandingHipHeight
        {
            get
            {
                FindBones();
                return hips != null ? Mathf.Clamp(hips.position.y - transform.position.y, 0.4f, 1.5f) : 0.95f;
            }
        }

        public void Begin(Chairlift newLift)
        {
            FindBones();
            lift = newLift;
        }

        public void End()
        {
            Unbend();
            lift = null;
        }

        private void FindBones()
        {
            if (searched) return;
            searched = true;

            Animator animator = GetComponent<Animator>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman)
            {
                Debug.LogWarning($"[SittingPose] '{name}' has no Animator with a Humanoid rig - riding the lift standing up.", this);
                return;
            }

            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            thighs[0] = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            thighs[1] = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            shins[0] = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            shins[1] = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            upperArms[0] = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            upperArms[1] = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            forearms[0] = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            forearms[1] = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);

            // Parents before children.
            Remember(spine);
            for (int i = 0; i < 2; i++)
            {
                Remember(thighs[i]); Remember(shins[i]);
                Remember(upperArms[i]); Remember(forearms[i]);
            }
        }

        private void Remember(Transform bone)
        {
            if (bone != null) saved.Add(new SavedBone { Bone = bone });
        }

        private void Update() => Unbend();
        private void OnDisable() => End();

        private void Unbend()
        {
            if (!bent) return;
            bent = false;
            foreach (SavedBone s in saved) s.Bone.localRotation = s.Rotation;
        }

        private void LateUpdate()
        {
            if (lift == null) return;

            foreach (SavedBone s in saved) s.Rotation = s.Bone.localRotation;
            bent = true;

            // Turning around "right" by a NEGATIVE angle swings a hanging limb forwards.
            Vector3 right = transform.right;
            float amount = lift.SitAmount;
            Swing(spine, -leanBackDegrees * amount, right);

            for (int i = 0; i < 2; i++)
            {
                // A joint carries everything below it, so the knee undoes the thigh's
                // swing and then adds its own small one. Same for the elbow, which
                // also has to allow for the spine.
                Swing(thighs[i], -thighDegrees * amount, right);
                Swing(shins[i], (thighDegrees - shinDegrees) * amount, right);
                Swing(upperArms[i], (leanBackDegrees - upperArmDegrees) * amount, right);
                Swing(forearms[i], (upperArmDegrees - forearmDegrees) * amount, right);
            }
        }

        private static void Swing(Transform bone, float degrees, Vector3 axis)
        {
            if (bone != null) bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
        }
    }
}