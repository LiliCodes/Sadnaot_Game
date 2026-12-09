using UnityEngine;
namespace _Project.Scripts.Player
{
    [RequireComponent(typeof(Rigidbody))]
    public class Pickable : MonoBehaviour, IPickable
    {
        private Rigidbody _rigidbody;
        private Transform _homeParent; // where it lives in the scene (e.g. Station_Carrot), restored on release
        private Vector3 _homePos;
        private Quaternion _homeRot;

        private void Awake()
        {
            _rigidbody = GetComponent<Rigidbody>();
            _homeParent = transform.parent;
            _homePos = transform.position;
            _homeRot = transform.rotation;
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
            _rigidbody.angularVelocity = Vector3.zero;
        }

        /// <summary>Returns this pickable cleanly to its starting resting pose on the table.</summary>
        public void ReturnHome()
        {
            transform.SetParent(_homeParent, true);
            _rigidbody.isKinematic = false;
            _rigidbody.linearVelocity = Vector3.zero;
            _rigidbody.angularVelocity = Vector3.zero;
            transform.SetPositionAndRotation(_homePos, _homeRot);
        }
    }
}
