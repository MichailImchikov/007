using UnityEngine;

namespace FPS
{
    /// <summary>
    /// Late half of a <see cref="Brawl"/>: runs after CharacterAnimator (200), SkinnedBody (260), Ragdoll (280)
    /// and NetProxy (190) have done this frame, so the fight's poses and its camera win over the normal animation.
    /// </summary>
    [DefaultExecutionOrder(305)]
    public class BrawlLate : MonoBehaviour
    {
        public Brawl owner;

        void LateUpdate()
        {
            if (owner) owner.Late();
        }
    }
}
