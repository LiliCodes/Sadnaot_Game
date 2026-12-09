namespace _Project.Scripts
{
    /// <summary>
    /// A pickable that does something when you click while holding it (the knife chops, a spoon stirs...).
    /// Put it on the same object as the Pickable.
    /// </summary>
    public interface IUsable
    {
        /// <summary>
        /// Called on click while the hand holds this item.
        /// Return true if it was used (the hand keeps holding it), false to drop it as usual.
        /// </summary>
        bool TryUse();
    }
}
