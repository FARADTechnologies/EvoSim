using System;
using EvoSim.Core.Brains;
using UnityEngine;

namespace EvoSim.Unity
{
    /// <summary>
    /// Plays the animation clip that matches what an animal is doing, through Unity's
    /// Animator with one state per clip and a short cross-fade. Clips are named when the
    /// model is prepared (tools/animals/); a missing clip falls back to the idle clip.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class AnimalAnimator : MonoBehaviour
    {
        /// <summary>Animator state names shared by every animal.</summary>
        public const string Idle = "Idle", Walk = "Walk", Run = "Run", Graze = "Graze", Drink = "Drink", Rest = "Rest", Eat = "Eat", Attack = "Attack";

        [Tooltip("Speed (m/s) at which the walk clip's feet match the ground.")]
        [SerializeField] float walkClipSpeed = 1.3f;
        [Tooltip("Speed (m/s) at which the run clip's feet match the ground.")]
        [SerializeField] float runClipSpeed = 10f;

        Animator _animator;
        string _current;
        float _offsetTimer;

        public void Configure(float walkSpeed, float runSpeed)
        {
            walkClipSpeed = walkSpeed;
            runClipSpeed = runSpeed;
        }

        void Awake()
        {
            _animator = GetComponent<Animator>();
            _animator.cullingMode = AnimatorCullingMode.CullCompletely;
            // Start each animal somewhere else in its cycle so a herd does not move in step.
            _offsetTimer = UnityEngine.Random.value;
        }

        /// <param name="activity">What the brain is doing.</param>
        /// <param name="speed">Ground speed in simulated metres per second.</param>
        /// <param name="walkSpeed">The species' walking speed.</param>
        /// <param name="timeScale">Simulated seconds per real second.</param>
        public void Show(Activity activity, float speed, float walkSpeed, float timeScale)
        {
            string state;
            float clipRate = 1f;
            if (speed > walkSpeed * 1.6f)
            {
                state = Run;
                clipRate = speed / Mathf.Max(runClipSpeed, 0.1f);
            }
            else if (speed > walkSpeed * 0.3f)
            {
                state = Walk;
                clipRate = speed / Mathf.Max(walkClipSpeed, 0.1f);
            }
            else
            {
                state = StandingState(activity);
            }

            if (state != _current && _animator.runtimeAnimatorController != null)
            {
                int hash = Animator.StringToHash(state);
                if (!_animator.HasState(0, hash)) hash = Animator.StringToHash(Idle);
                if (_animator.HasState(0, hash)) _animator.CrossFadeInFixedTime(hash, 0.25f, 0, _current == null ? _offsetTimer : 0f);
                _current = state;
            }
            // At high time scales legs would blur; the clip rate is capped, not multiplied through.
            _animator.speed = Mathf.Clamp(clipRate * Mathf.Clamp(timeScale, 1f, 4f), 0.25f, 4f);
        }

        static string StandingState(Activity activity)
        {
            switch (activity)
            {
                case Activity.Graze: return Graze;
                case Activity.Drink: return Drink;
                case Activity.Rest: return Rest;
                case Activity.Eat: return Eat;
                case Activity.Hunt: return Attack;
                default: return Idle;
            }
        }
    }
}
