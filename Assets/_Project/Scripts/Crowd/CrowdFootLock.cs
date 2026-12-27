using UnityEngine;

namespace RealDrive.Crowd
{
    /// <summary>
    /// PROMPT_39 / 40: places both feet of a walking person in the humanoid IK pass. The path comes from CrowdGait (heel strike, flat, heel up, swing), the rest of the body from the clip.
    /// While the sole is flat the ankle is pinned to its spot in the world (so turning does not twist it); the pin is let go as soon as the heel lifts.
    /// Runs only when the animator evaluates, so it costs nothing for people that are not drawn. No allocation.
    /// </summary>
    [RequireComponent(typeof(Animator)), ExecuteAlways]     // ExecuteAlways: the edit-mode test and walk stills step the animator by hand
    public sealed class CrowdFootLock : MonoBehaviour
    {
        const float ReleaseTime = 0.08f, MaxPin = 0.14f;
        static readonly int WalkState = Animator.StringToHash("Walk");

        [SerializeField] CrowdGait.Body body = new CrowdGait.Body();
        Animator _animator;
        readonly Vector3[] _lock = new Vector3[2];
        readonly float[] _weight = new float[2];
        readonly bool[] _pinned = new bool[2];
        float _lastTime = -1f;

        /// <summary>CrowdBuilder.BakeGait only: record the animated IK goals (calibrating), then ask for exactly those (driving) to see where the foot bone really lands.</summary>
        [System.NonSerialized] public bool calibrating, driving;
        [System.NonSerialized] public readonly Vector3[] goalPos = new Vector3[2];
        [System.NonSerialized] public readonly Quaternion[] goalRot = new Quaternion[2];

        public CrowdGait.Body Gait => body;
        public void Configure(CrowdGait.Body b) => body = b;
        /// <summary>How strongly the foot is pinned to its spot, 0..1.</summary>
        public float Weight(int foot) => _weight[foot];
        public void ResetLock() { _weight[0] = _weight[1] = 0f; _pinned[0] = _pinned[1] = false; _lastTime = -1f; }

        void OnAnimatorIK(int layer)
        {
            if (_animator == null) _animator = GetComponent<Animator>();
            if (calibrating)
            {
                for (int f = 0; f < 2; f++)
                {
                    var g = f == 0 ? AvatarIKGoal.LeftFoot : AvatarIKGoal.RightFoot;
                    if (!driving) { goalPos[f] = _animator.GetIKPosition(g); goalRot[f] = _animator.GetIKRotation(g); }
                    _animator.SetIKPositionWeight(g, driving ? 1f : 0f); _animator.SetIKRotationWeight(g, driving ? 1f : 0f);
                    if (driving) { _animator.SetIKPosition(g, goalPos[f]); _animator.SetIKRotation(g, goalRot[f]); }
                }
                return;
            }
            if (body == null || body.hips == null || body.hips.Length != CrowdGait.Samples * 2) return;     // not baked

            var state = _animator.GetCurrentAnimatorStateInfo(0);
            float walk = state.shortNameHash == WalkState ? 1f : 0f;
            if (_animator.IsInTransition(0))
            {
                var next = _animator.GetNextAnimatorStateInfo(0);
                float blend = Mathf.Clamp01(_animator.GetAnimatorTransitionInfo(0).normalizedTime);
                if (next.shortNameHash == WalkState) { state = next; walk = blend; } else walk = 1f - blend;
            }
            float time = state.normalizedTime * state.length;     // real seconds: length already contains animator.speed
            float dt = _lastTime < 0f ? 0f : Mathf.Clamp(Mathf.Abs(time - _lastTime), 0f, 0.1f);
            _lastTime = time;

            float phase = Mathf.Repeat(state.normalizedTime, 1f);
            float drop = CrowdGait.SampleDrop(body, phase) * walk;
            if (walk > 0f) _animator.bodyPosition -= transform.up * drop;
            for (int f = 0; f < 2; f++)
            {
                var goal = f == 0 ? AvatarIKGoal.LeftFoot : AvatarIKGoal.RightFoot;
                _animator.SetIKPositionWeight(goal, walk);
                _animator.SetIKRotationWeight(goal, walk);
                if (walk <= 0f) { _weight[f] = 0f; _pinned[f] = false; continue; }

                float t = Mathf.Repeat(phase - body.clipPhase - 0.5f * f, 1f);
                CrowdGait.Foot(body, t, out Vector3 ankle, out float pitch);
                ankle.x = f == 0 ? -CrowdGait.HalfWidth : CrowdGait.HalfWidth;

                bool flat = t >= CrowdGait.FlatFrom && t <= CrowdGait.FlatTo;
                Vector3 planned = transform.TransformPoint(ankle);
                if (flat && !_pinned[f]) { _lock[f] = planned; _weight[f] = 1f; }
                _pinned[f] = flat;
                if (!flat) _weight[f] = Mathf.MoveTowards(_weight[f], 0f, dt / ReleaseTime);
                Vector3 pin = _lock[f] - planned; pin.y = 0f;
                if (pin.sqrMagnitude > MaxPin * MaxPin) { _lock[f] = planned; pin = Vector3.zero; }     // turned round: take a new spot
                if (_weight[f] > 0f) ankle += transform.InverseTransformVector(pin * _weight[f]);

                Vector3 hip = CrowdGait.SampleHip(body, phase, f); hip.y -= drop;
                ankle = CrowdGait.ClampReach(ankle, hip, body.legLength);

                Quaternion foot = transform.rotation * Quaternion.Euler(-pitch, 0f, 0f) * (f == 0 ? body.leftRestRot : body.rightRestRot);
                _animator.SetIKPosition(goal, transform.TransformPoint(ankle) + foot * (f == 0 ? body.leftRestPos : body.rightRestPos));
                _animator.SetIKRotation(goal, foot * (f == 0 ? body.leftGoalRot : body.rightGoalRot));

                if (walk < 1f) continue;
                Quaternion bent = Quaternion.Euler(-CrowdGait.ToeBend(t, pitch), 0f, 0f) * (f == 0 ? body.leftRestRot : body.rightRestRot);
                _animator.SetBoneLocalRotation(f == 0 ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes, Quaternion.Inverse(bent) * (f == 0 ? body.leftToeRest : body.rightToeRest));
            }
        }
    }
}
