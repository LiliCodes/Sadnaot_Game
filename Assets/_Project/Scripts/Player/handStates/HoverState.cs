using UnityEngine;

namespace _Project.Scripts.Player.handStates
{
    public class HoverState : IHandState
    {
        private readonly HandActions _hand;
        private float _unhoverTimer;
        private bool _transitioningToGrab;

        public HoverState(HandActions hand)
        {
            _hand = hand;
        }

        public void OnEnter()
        {
            _unhoverTimer = _hand.UnhoverDelay;
            _transitioningToGrab = false;

            if (_hand.Animator == null) return;

            AnimatorStateInfo state = _hand.Animator.GetCurrentAnimatorStateInfo(0);
            bool inHoverState = state.shortNameHash == HandActions.HoverStateHash;

            _hand.IsReversingHover = false;
            _hand.Animator.SetFloat(HandActions.HoverSpeedHash, 1f);
            _hand.Animator.SetBool(HandActions.HoverHash, true);

            if (inHoverState)
            {
                _hand.Animator.Play(HandActions.HoverStateHash, 0, Mathf.Clamp01(state.normalizedTime));
            }
        }

        public void OnUpdate()
        {
            if (_hand.TryDetectPickable(out RaycastHit hit))
            {
                _unhoverTimer = _hand.UnhoverDelay;
                _hand.CurrentPickable = hit.collider.GetComponentInParent<IPickable>();
            }
            else
            {
                _unhoverTimer -= Time.deltaTime;
                if (_unhoverTimer <= 0f)
                {
                    _hand.CurrentPickable = null;
                    _hand.SwitchState(_hand.Idle);
                    return;
                }
            }

            if (_hand.CurrentPickable != null && _hand.Interact != null && _hand.Interact.action.WasPressedThisFrame())
            {
                _transitioningToGrab = true;
                _hand.SwitchState(_hand.Grabbing);
            }
        }

        public void OnExit()
        {
            if (_transitioningToGrab || _hand.Animator == null) return;

            AnimatorStateInfo state = _hand.Animator.GetCurrentAnimatorStateInfo(0);
            bool inHoverState = state.shortNameHash == HandActions.HoverStateHash;

            if (inHoverState)
            {
                _hand.IsReversingHover = true;
                _hand.Animator.SetFloat(HandActions.HoverSpeedHash, -1f);
                _hand.Animator.Play(HandActions.HoverStateHash, 0, Mathf.Clamp01(state.normalizedTime));
            }
            else
            {
                _hand.Animator.SetFloat(HandActions.HoverSpeedHash, 1f);
                _hand.Animator.SetBool(HandActions.HoverHash, false);
            }
        }
    }
}
