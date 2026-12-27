using System;
using UnityEngine;

namespace Duello
{
    /// Animator ile ayni GameObject'te bulunarak OnAnimatorIK cagrisini ustteki CharacterVisual'a iletir.
    public class AnimatorIkRelay : MonoBehaviour
    {
        public Action<int> OnIk;
        void OnAnimatorIK(int layerIndex) => OnIk?.Invoke(layerIndex);
    }
}
