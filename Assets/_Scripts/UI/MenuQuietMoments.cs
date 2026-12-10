using System;
using ProjectB.Core;
using VContainer;
using VContainer.Unity;

namespace ProjectB.UI
{
    /// <summary>
    /// The main menu's quiet moment for <see cref="QuietMomentService"/>: the player is reading or choosing, the fight
    /// behind the menu is only a backdrop. Quiet once <see cref="MenuAttractHost"/> has finished loading and timing the
    /// live background (a stall during the timing would turn it calm or static for the session) and while no run is
    /// starting.
    /// </summary>
    public sealed class MenuQuietMoments : IQuietMomentSource, IStartable, IDisposable
    {
        private readonly QuietMomentService service;
        private readonly MenuAttractHost attractHost;

        [Inject]
        public MenuQuietMoments(QuietMomentService service, MenuAttractHost attractHost = null)
        {
            this.service = service;
            this.attractHost = attractHost;
        }

        public bool IsQuiet => attractHost == null || !attractHost.IsBusyForQuietWork;

        public void Start() => service?.Add(this);

        public void Dispose() => service?.Remove(this);
    }
}
