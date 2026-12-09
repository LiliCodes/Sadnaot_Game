using UnityEngine;
namespace _Project.Scripts.Player
{
    [RequireComponent(typeof(Rigidbody))]
    public class Pickable : MonoBehaviour, IPickable
    {
        private Rigidbody _rigidbody;

        private void Awake()
        {
            _rigidbody = GetComponent<Rigidbody>();
        }

        public void OnGrab(Transform socket)
        {
            _rigidbody.isKinematic = true;
            transform.position = socket.position;
            transform.SetParent(socket);
            
        }

        public void OnRelease()
        {
            transform.SetParent(null);
            _rigidbody.isKinematic = false;
            _rigidbody.linearVelocity = Vector3.zero;
        }
        
    }
}