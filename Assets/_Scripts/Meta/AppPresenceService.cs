using System;
using UnityEngine;
using VContainer;

namespace ProjectB.Meta
{
    /// <summary>
    /// Plan 22.7: whether the player is in the game right now — the tab is visible and focused. Offline income counts the
    /// time between leaving and coming back; playtime gifts count only present time. The Web bridge reports tab hide,
    /// blur, page hide and return (<c>WebBrowserLifecycle</c>); <see cref="Application.focusChanged"/> covers the editor
    /// and the rest. Starts present: the first frame is the player opening the game.
    /// </summary>
    public sealed class AppPresenceService : IDisposable
    {
        private readonly bool followsApplicationFocus;

        public bool IsPresent { get; private set; } = true;

        /// <summary>Raised with the new state when the player leaves (false) or comes back (true).</summary>
        public event Action<bool> PresenceChanged;

        [Inject]
        public AppPresenceService() : this(followApplicationFocus: true)
        {
        }

        public AppPresenceService(bool followApplicationFocus)
        {
            followsApplicationFocus = followApplicationFocus;
            if (followsApplicationFocus) Application.focusChanged += SetPresent;
        }

        public void SetPresent(bool present)
        {
            if (IsPresent == present) return;
            IsPresent = present;
            PresenceChanged?.Invoke(present);
        }

        public void Dispose()
        {
            if (followsApplicationFocus) Application.focusChanged -= SetPresent;
        }
    }
}
