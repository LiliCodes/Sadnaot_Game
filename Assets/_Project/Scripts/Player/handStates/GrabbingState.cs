namespace _Project.Scripts.Player.handStates
{
    public class GrabbingState : HandState
    {
        private readonly HandActions _hand;

        public GrabbingState(HandActions hand)
        {
            _hand = hand;
        }

        public void OnEnter() { }

        public void OnUpdate() { }

        public void OnExit() { }
    }
}
