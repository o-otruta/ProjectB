namespace ProjectB.Ads
{
    /// <summary>Which <see cref="IAdProvider"/> a build uses by default (see <see cref="AdManager.ResolveDefaultProviderKind"/>).</summary>
    public enum AdProviderKind
    {
        Null,
        Mock,
        AdMob
    }
}
