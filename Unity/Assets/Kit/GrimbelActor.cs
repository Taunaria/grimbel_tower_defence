using UnityEngine;

namespace Grimbel.Map
{
    // The caller supplies progress. No animation event writes to the simulation.
    public sealed class GrimbelActor : MonoBehaviour
    {
        public enum Action { Idle, Walk, Run, Hammer, Dig, Hurt, Fall, Climb }

        public GameObject rig;
        public GameObject hammer, shovel;
        public AnimationClip[] clips;

        private void Awake()
        {
            // The player needs an Animator on the target of generic clip sampling.
            // No controller advances the animation independently of the simulation.
            if (!rig.TryGetComponent<Animator>(out var animator))
                animator = rig.AddComponent<Animator>();
            animator.enabled = true;
        }

        public void Sample(Action action, float progress)
        {
            var clip = clips[(int)action];
            if (!clip) throw new System.ArgumentException($"No {action} on {name}");
            if (hammer) hammer.SetActive(action == Action.Hammer);
            if (shovel) shovel.SetActive(action == Action.Dig);
            clip.SampleAnimation(rig, Mathf.Clamp01(progress)*clip.length);
        }
    }
}
