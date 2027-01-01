// SkierPose.cs
// Location: Assets/Scripts/Player/SkierPose.cs
//
// Bends the player into a skiing pose: knees and hips bent, chest forward,
// hands out in front, and the whole body leaning into each turn.
// No animation clip is needed - the pose is worked out with maths every frame,
// on top of the normal standing idle (so the breathing still shows).
//
// HOW IT FITS INTO A FRAME (the order matters):
//   Update      - undo last frame's bending, back to the plain idle
//   (Unity)     - the Animator writes the idle animation to the bones
//   LateUpdate  - bend the bones into the pose, after the Animator has finished
// Undoing first means the bending can never add up frame after frame, even if
// the Animator skips a frame (e.g. while the character is off screen).
//
// Works with any Humanoid character, because it asks the Animator for
// "left knee", "right hand" etc. instead of using bone names.
//
// UPDATED (1 Jan 2027, speed control): changes marked "NEW (speed)".
//   - Crouches low with the chest down in a tuck; sits back and up when braking.
//
// SETUP: add to the player character (the object with the Animator and
// ThirdPersonController). SkiingState switches it on and off. If it's missing,
// SkiingState adds one with default settings and logs a warning.
//
// TUNING: change values in Play mode while skiing, then right-click the
// component header > Copy Component, stop, and Paste Component Values.

using System.Collections.Generic;
using UnityEngine;
using RelaxingDrive.World; // SkiRunMover

namespace RelaxingDrive.Player
{
    public class SkierPose : MonoBehaviour
    {
        [Header("Legs")]
        [Tooltip("How far the hips drop, in metres. This is what bends the knees.")]
        [SerializeField, Range(0f, 0.5f)] private float crouch = 0.2f;
        [Tooltip("How far the hips sit back, in metres. Balances the chest leaning forward.")]
        [SerializeField, Range(0f, 0.3f)] private float hipsBack = 0.1f;
        [Tooltip("Distance between the feet, in metres. Match it to the gap between the skis.")]
        [SerializeField, Range(0.1f, 0.8f)] private float stanceWidth = 0.3f;
        [Tooltip("Slides the feet along the skis, in metres. + = towards the tips.")]
        [SerializeField, Range(-0.5f, 0.5f)] private float feetForward = 0f;

        [Header("Body")]
        [Tooltip("How far the chest tips forward, in degrees.")]
        [SerializeField, Range(0f, 60f)] private float chestForwardDegrees = 25f;
        [Tooltip("How far the whole body leans into a full turn, in degrees.")]
        [SerializeField, Range(0f, 40f)] private float turnLeanDegrees = 16f;

        [Tooltip("How much the body tilts with the hill. 0 = stays upright, 1 = square to the snow.")]
        [SerializeField, Range(0f, 1f)] private float slopeFollow = 0.7f;

        [Header("Speed control (NEW)")]
        [Tooltip("Extra hip drop in a full tuck, in metres.")]
        [SerializeField, Range(0f, 0.4f)] private float tuckCrouch = 0.15f;
        [Tooltip("Extra forward tip of the chest in a full tuck, in degrees.")]
        [SerializeField, Range(0f, 60f)] private float tuckChestDegrees = 30f;
        [Tooltip("How far the chest comes back up when braking, in degrees.")]
        [SerializeField, Range(0f, 40f)] private float brakeChestDegrees = 15f;
        [Tooltip("How far the hips sit back when braking, in metres.")]
        [SerializeField, Range(0f, 0.3f)] private float brakeHipsBack = 0.1f;

        [Header("Arms")]
        [Tooltip("Turn off to leave the arms in their idle position.")]
        [SerializeField] private bool poseArms = true;
        [Tooltip("Where each hand goes, in metres from the feet: X = out to the side, Y = up, Z = forward. Match it to the pole handles.")]
        [SerializeField] private Vector3 handPosition = new Vector3(0.35f, 0.85f, 0.4f);

        [Header("Jumping")]
        [Tooltip("Hip drop while in the air. Lower than Crouch = legs stretch out.")]
        [SerializeField, Range(0f, 0.5f)] private float airCrouch = 0.1f;
        [Tooltip("Extra hip drop on landing, to soak up the bump.")]
        [SerializeField, Range(0f, 0.3f)] private float landingDip = 0.12f;

        [Header("Feel")]
        [Tooltip("Seconds to sink into the pose at the start of a run.")]
        [SerializeField, Min(0f)] private float blendInSeconds = 0.5f;
        [Tooltip("How quickly the knees react. Higher = snappier.")]
        [SerializeField, Min(0.1f)] private float crouchResponse = 9f;

        /// <summary>The three joints of an arm or leg, top to bottom.</summary>
        private class Limb
        {
            public Transform Upper, Lower, End;
            public bool IsValid => Upper != null && Lower != null && End != null;
        }

        /// <summary>A bone and how the Animator left it, so we can undo our bending.</summary>
        private class SavedBone
        {
            public Transform Bone;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        private Animator animator;
        private bool searched;
        private bool rigReady;

        private Transform hips, spine, chest, head;
        private Transform leftToes, rightToes;
        private readonly Limb leftLeg = new Limb(), rightLeg = new Limb();
        private readonly Limb leftArm = new Limb(), rightArm = new Limb();
        private readonly List<SavedBone> saved = new List<SavedBone>();

        private SkiRunMover skis; // null = not skiing, do nothing
        private bool bent;        // are the bones bent right now?
        private bool wasGrounded;
        private float weight;     // 0 = standing idle, 1 = full ski pose
        private float currentCrouch;
        private float dip;        // landing dip, fades away

        #region Called by SkiingState

        public void Begin(SkiRunMover newSkis)
        {
            FindBones();
            if (!rigReady) return;

            skis = newSkis;
            weight = 0f;
            currentCrouch = crouch;
            dip = 0f;
            wasGrounded = true;
        }

        /// <summary>Stand back up straight away (used while the screen is black).</summary>
        public void End()
        {
            Unbend();
            skis = null;
        }

        #endregion

        #region Finding the bones

        private void FindBones()
        {
            if (searched) return;
            searched = true;

            animator = GetComponent<Animator>();
            if (animator == null) animator = GetComponentInChildren<Animator>();

            if (animator == null || !animator.isHuman)
            {
                Debug.LogWarning($"[SkierPose] '{name}' has no Animator with a Humanoid rig - skiing without the pose.", this);
                return;
            }

            hips = Bone(HumanBodyBones.Hips);
            spine = Bone(HumanBodyBones.Spine);
            chest = Bone(HumanBodyBones.Chest); // optional on some rigs
            head = Bone(HumanBodyBones.Head);

            SetLimb(leftLeg, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
            SetLimb(rightLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
            SetLimb(leftArm, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            SetLimb(rightArm, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            leftToes = Bone(HumanBodyBones.LeftToes);   // optional
            rightToes = Bone(HumanBodyBones.RightToes); // optional

            rigReady = hips != null && leftLeg.IsValid && rightLeg.IsValid;
            if (!rigReady)
            {
                Debug.LogWarning($"[SkierPose] '{name}' is missing hip or leg bones - skiing without the pose.", this);
                return;
            }

            // Every bone we bend, parents before children.
            Remember(hips); Remember(spine); Remember(chest); Remember(head);
            Remember(leftLeg); Remember(rightLeg); Remember(leftArm); Remember(rightArm);
        }

        private Transform Bone(HumanBodyBones bone) => animator.GetBoneTransform(bone);

        private void SetLimb(Limb limb, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end)
        {
            limb.Upper = Bone(upper);
            limb.Lower = Bone(lower);
            limb.End = Bone(end);
        }

        private void Remember(Limb limb)
        {
            Remember(limb.Upper); Remember(limb.Lower); Remember(limb.End);
        }

        private void Remember(Transform bone)
        {
            if (bone != null) saved.Add(new SavedBone { Bone = bone });
        }

        #endregion

        #region Every frame

        private void Update() => Unbend();

        private void OnDisable() => End();

        private void Unbend()
        {
            if (!bent) return;
            bent = false;
            foreach (SavedBone s in saved)
            {
                s.Bone.localPosition = s.Position;
                s.Bone.localRotation = s.Rotation;
            }
        }

        private void LateUpdate()
        {
            if (skis == null) return;

            UpdateTimers(Time.deltaTime);

            foreach (SavedBone s in saved)
            {
                s.Position = s.Bone.localPosition;
                s.Rotation = s.Bone.localRotation;
            }

            ApplyPose();

            // Blend from the idle into the finished pose.
            foreach (SavedBone s in saved)
            {
                s.Bone.localPosition = Vector3.Lerp(s.Position, s.Bone.localPosition, weight);
                s.Bone.localRotation = Quaternion.Slerp(s.Rotation, s.Bone.localRotation, weight);
            }
            bent = true;
        }

        private void UpdateTimers(float dt)
        {
            weight = blendInSeconds > 0f ? Mathf.MoveTowards(weight, 1f, dt / blendInSeconds) : 1f;

            bool grounded = skis.IsGrounded;
            if (grounded && !wasGrounded) dip = landingDip; // just touched down
            wasGrounded = grounded;
            dip = Mathf.Lerp(dip, 0f, 1f - Mathf.Exp(-4f * dt));

            float target = (grounded ? crouch : airCrouch) + dip + tuckCrouch * skis.Tuck; // NEW (speed): tuck
            currentCrouch = Mathf.Lerp(currentCrouch, target, 1f - Mathf.Exp(-crouchResponse * dt));
        }

        private void ApplyPose()
        {
            Vector3 origin = transform.position;   // between the feet
            Vector3 forward = transform.forward;
            Vector3 right = transform.right;
            Quaternion ski = skis.SkiRotation;     // the skis' slope tilt + carve
            Quaternion toSki = ski * Quaternion.Inverse(transform.rotation);

            // Read the feet BEFORE moving the hips, because they move with them.
            float leftAnkle = AnkleHeight(leftLeg, origin);
            float rightAnkle = AnkleHeight(rightLeg, origin);
            Quaternion leftFoot = toSki * Straighten(leftLeg.End, leftToes, forward) * leftLeg.End.rotation;
            Quaternion rightFoot = toSki * Straighten(rightLeg.End, rightToes, forward) * rightLeg.End.rotation;

            // NEW (speed): tuck folds the body forward, braking sits it back.
            float chestDegrees = chestForwardDegrees + tuckChestDegrees * skis.Tuck - brakeChestDegrees * skis.Brake;
            float sitBack = hipsBack + brakeHipsBack * skis.Brake;

            // 1. Hips: down, back, then swing the body around the feet, into the turn and with the hill.
            Quaternion lean = Quaternion.Slerp(Quaternion.identity, skis.SnowTilt, slopeFollow) *
                              Quaternion.AngleAxis(-skis.Lean * turnLeanDegrees, forward);
            Vector3 hipsOffset = hips.position - origin + Vector3.down * currentCrouch - forward * sitBack;
            Quaternion hipsTilt = Quaternion.AngleAxis(chestDegrees * 0.4f, right);
            hips.rotation = lean * hipsTilt * hips.rotation;
            hips.position = origin + lean * hipsOffset;

            // 2. Chest: the rest of the forward tip, shared between the spine bones
            //    so the back curves instead of folding at one joint.
            float spineDegrees = chestDegrees * 0.6f / (chest != null ? 2f : 1f);
            Tip(spine, spineDegrees, right);
            Tip(chest, spineDegrees, right);

            // 3. Head: cancel most of that, so the skier looks down the run, not at their feet.
            if (head != null)
            {
                Quaternion level = Quaternion.AngleAxis(skis.Lean * turnLeanDegrees * 0.6f, forward) *
                                   Quaternion.AngleAxis(-chestDegrees * 0.8f, right);
                head.rotation = level * head.rotation;
            }

            // 4. Legs: feet stay on the skis, so the knees have to bend.
            float half = stanceWidth * 0.5f;
            Vector3 kneesPoint = ski * Vector3.forward;
            Bend(leftLeg, origin + ski * new Vector3(-half, leftAnkle, feetForward), kneesPoint);
            Bend(rightLeg, origin + ski * new Vector3(half, rightAnkle, feetForward), kneesPoint);
            leftLeg.End.rotation = leftFoot;
            rightLeg.End.rotation = rightFoot;

            // 5. Arms: hands to the poles, elbows pointing down, out and back a little.
            if (!poseArms) return;
            Vector3 elbows = Vector3.down - forward * 0.5f;
            if (leftArm.IsValid)
                Bend(leftArm, origin + ski * new Vector3(-handPosition.x, handPosition.y, handPosition.z), elbows - right * 0.6f);
            if (rightArm.IsValid)
                Bend(rightArm, origin + ski * handPosition, elbows + right * 0.6f);
        }

        #endregion

        #region Bone maths

        private static float AnkleHeight(Limb leg, Vector3 origin) =>
            Mathf.Clamp(leg.End.position.y - origin.y, 0.03f, 0.25f);

        /// <summary>Idle feet splay outwards. This is the turn (around Y only) that points the toes forward.</summary>
        private static Quaternion Straighten(Transform foot, Transform toes, Vector3 forward)
        {
            if (toes == null) return Quaternion.identity;

            Vector3 pointing = toes.position - foot.position;
            pointing.y = 0f;
            return pointing.sqrMagnitude > 0.0001f
                ? Quaternion.AngleAxis(Vector3.SignedAngle(pointing, forward, Vector3.up), Vector3.up)
                : Quaternion.identity;
        }

        private static void Tip(Transform bone, float degrees, Vector3 axis)
        {
            if (bone != null) bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
        }

        /// <summary>
        /// Two-bone IK (inverse kinematics): we know where the foot should be, and work
        /// BACKWARDS to the joint angles. Hip, knee and ankle make a triangle with three
        /// known sides, so the cosine rule gives the angle at the hip:
        ///     cos A = (thigh² + reach² - shin²) / (2 × thigh × reach)
        /// The same function bends an arm (shoulder, elbow, hand).
        /// </summary>
        private static void Bend(Limb limb, Vector3 target, Vector3 bendTowards)
        {
            Vector3 top = limb.Upper.position;
            float upperLength = Vector3.Distance(top, limb.Lower.position);
            float lowerLength = Vector3.Distance(limb.Lower.position, limb.End.position);

            Vector3 toTarget = target - top;
            if (upperLength < 0.001f || lowerLength < 0.001f || toTarget.sqrMagnitude < 0.0001f) return;

            // Never quite straight: a locked knee looks stiff, and can pop.
            float reach = Mathf.Clamp(toTarget.magnitude,
                                      Mathf.Abs(upperLength - lowerLength) + 0.01f,
                                      (upperLength + lowerLength) * 0.995f);
            Vector3 along = toTarget.normalized;

            // The part of 'bendTowards' at right angles to the limb = where the knee sticks out.
            Vector3 outwards = Vector3.ProjectOnPlane(bendTowards, along);
            if (outwards.sqrMagnitude < 0.0001f) return;
            outwards.Normalize();

            float cosA = Mathf.Clamp((upperLength * upperLength + reach * reach - lowerLength * lowerLength) /
                                     (2f * upperLength * reach), -1f, 1f);
            float sinA = Mathf.Sqrt(1f - cosA * cosA);
            Vector3 joint = top + along * (upperLength * cosA) + outwards * (upperLength * sinA);

            // Swing the upper bone so the knee lands on 'joint', then the lower bone so the foot lands on the target.
            limb.Upper.rotation = Quaternion.FromToRotation(limb.Lower.position - top, joint - top) * limb.Upper.rotation;
            limb.Lower.rotation = Quaternion.FromToRotation(limb.End.position - limb.Lower.position,
                                                            top + along * reach - limb.Lower.position) * limb.Lower.rotation;
        }

        #endregion
    }
}