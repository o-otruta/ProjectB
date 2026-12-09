#if UNITY_EDITOR || DEVELOPMENT_BUILD
namespace ProjectB.UI.DevMenu
{
    /// <summary>One tab of the DEV menu: builds its content once per layout (the menu rebuilds on rotation).</summary>
    public interface IDevMenuTab
    {
        string Title { get; }

        /// <summary>Fills the tab; <paramref name="b"/> writes into the tab's scrollable content.</summary>
        void Build(DevMenuBuilder b);

        /// <summary>The tab became visible (rebuild lists that may have changed meanwhile).</summary>
        void OnShown();
    }
}
#endif
