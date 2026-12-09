using UnityEngine;
namespace _Project.Scripts.Player
{
    [RequireComponent(typeof(Rigidbody))]
    public class Pickable : MonoBehaviour, IPickable
    {
        private Rigidbody _rigidbody;
        private Transform _homeParent; // where it lives in the scene (e.g. Station_Carrot), restored on release

        private void Awake()
        {
            _rigidbody = GetComponent<Rigidbody>();
            _homeParent = transform.parent;
        }

        public void OnGrab(Transform socket)
        {
            _rigidbody.isKinematic = true;
            transform.position = socket.position;
            transform.SetParent(socket);
            
        }

        public void OnRelease()
        {
            transform.SetParent(_homeParent, true);
            _rigidbody.isKinematic = false;
            _rigidbody.linearVelocity = Vector3.zero;
        }
        
    }
}