using UnityEngine;

namespace _Project.Scripts.Player.handStates
{
    public class IdleState : IHandState
    {
        private readonly HandActions _hand;

        public IdleState(HandActions hand)
        {
            _hand = hand;
        }

        public void OnEnter() { }

        public void OnUpdate()
        {
            UpdateReverseHover();

            if (_hand.TryDetectPickable(out _))
            {
                _hand.SwitchState(_hand.Hover);
            }
        }

        public void OnExit() { }

        private void UpdateReverseHover()
        {
            if (!_hand.IsReversingHover || _hand.Animator == null) return;

            AnimatorStateInfo state = _hand.Animator.GetCurrentAnimatorStateInfo(0);
            bool inHoverState = state.shortNameHash == HandActions.HoverStateHash;

            if (!inHoverState || state.normalizedTime <= 0f)
            {
                _hand.IsReversingHover = false;
                _hand.Animator.SetFloat(HandActions.HoverSpeedHash, 1f);
                _hand.Animator.SetBool(HandActions.HoverHash, false);
            }
        }
    }
}
