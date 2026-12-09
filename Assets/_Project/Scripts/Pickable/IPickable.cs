using UnityEngine;

namespace _Project.Scripts
{
    public interface IPickable
    {
        void OnGrab(Transform socket);
        void OnRelease();
    }
}
