using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Mouse/keyboard for the whole game. Works with the old Input Manager and the new Input System.
/// </summary>
public static class GameInput
{
    public static Vector2 MousePos
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#else
            return Input.mousePosition;
#endif
        }
    }

    /// <summary>Left button is held down.</summary>
    public static bool Held
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.isPressed;
#else
            return Input.GetMouseButton(0);
#endif
        }
    }

    /// <summary>Left button went down this frame.</summary>
    public static bool Pressed
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }
    }

    /// <summary>Left button went up this frame.</summary>
    public static bool Released
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame;
#else
            return Input.GetMouseButtonUp(0);
#endif
        }
    }

    public static bool RightHeld
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.rightButton.isPressed;
#else
            return Input.GetMouseButton(1);
#endif
        }
    }

    /// <summary>Click, Space or Enter this frame.</summary>
    public static bool ConfirmPressed
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed || (Keyboard.current != null &&
                   (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame));
#else
            return Pressed || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return);
#endif
        }
    }

    public static bool SpacePressed
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Space);
#endif
        }
    }

    public static bool EscPressed
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }
    }

    /// <summary>Where the mouse points on a flat (horizontal) surface at the given height.</summary>
    public static Vector3 MouseOnHeight(Camera cam, float height)
    {
        return MouseOnPlane(cam, new Plane(Vector3.up, new Vector3(0f, height, 0f)), new Vector3(0f, height, 0f));
    }

    /// <summary>Where the mouse points on any plane (fallback if the plane is missed).</summary>
    public static Vector3 MouseOnPlane(Camera cam, Plane plane, Vector3 fallback)
    {
        if (cam == null) return fallback;
        Ray ray = cam.ScreenPointToRay(MousePos);
        return plane.Raycast(ray, out float d) ? ray.GetPoint(d) : fallback;
    }

    /// <summary>The object under the mouse (any collider), or null.</summary>
    public static bool RaycastMouse(Camera cam, out RaycastHit hit, float maxDistance = 50f)
    {
        hit = default;
        if (cam == null) return false;
        return Physics.Raycast(cam.ScreenPointToRay(MousePos), out hit, maxDistance, ~0, QueryTriggerInteraction.Collide);
    }

    /// <summary>Makes sure an object (and its mesh children) can be clicked.</summary>
    public static void EnsureClickable(Transform t)
    {
        if (t == null || t.GetComponentInChildren<Collider>() != null) return;
        foreach (var mf in t.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            var box = mf.gameObject.AddComponent<BoxCollider>();
            box.center = mf.sharedMesh.bounds.center;
            box.size = mf.sharedMesh.bounds.size;
        }
    }

    /// <summary>Is 'child' the same as or inside 'root'?</summary>
    public static bool IsPartOf(Transform child, Transform root)
    {
        for (var t = child; t != null; t = t.parent) if (t == root) return true;
        return false;
    }
}
