namespace _Project.Scripts.Player.handStates
{
    public class GrabbingState : IHandState
    {
        private readonly HandActions _hand;

        public GrabbingState(HandActions hand)
        {
            _hand = hand;
        }

        public void OnEnter()
        {
            if (_hand.Animator != null)
            {
                _hand.Animator.SetBool(HandActions.GrabHash, true);
            }

            if (_hand.CurrentPickable != null && _hand.GrabSocket != null)
            {
                _hand.CurrentPickable.OnGrab(_hand.GrabSocket);
            }
        }

        public void OnUpdate()
        {
            if (_hand.Interact != null && _hand.Interact.action.WasPressedThisFrame())
            {
                _hand.SwitchState(_hand.Idle);
            }
        }

        public void OnExit()
        {
            if (_hand.Animator != null)
            {
                _hand.Animator.SetBool(HandActions.GrabHash, false);
                _hand.Animator.SetBool(HandActions.HoverHash, false);
            }

            _hand.CurrentPickable?.OnRelease();
            _hand.CurrentPickable = null;
        }
    }
}
