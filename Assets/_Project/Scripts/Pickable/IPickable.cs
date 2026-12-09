using UnityEngine;

namespace _Project.Scripts
{
    public interface IPickable
    {
        public void OnGrab(Transform socket);
        public void OnRelease();
    }
}