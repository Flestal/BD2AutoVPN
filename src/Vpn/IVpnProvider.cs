namespace BD2AutoVpn.Vpn
{
    public interface IVpnProvider
    {
        /// <summary>
        /// Canonical identifier used in ProviderPriority (e.g. Custom, Cloudflare, WireGuard, OpenVPN).
        /// </summary>
        string Id { get; }

        string DisplayName { get; }

        /// <summary>
        /// Returns true if the provider is enabled, configured, and its executable/target is available.
        /// </summary>
        bool IsAvailable(out string reason);

        /// <summary>
        /// Best-effort check for whether this VPN provider is already connected.
        /// Returns null if status cannot be determined.
        /// </summary>
        bool? IsConnected(int timeoutSeconds);

        bool Connect(int timeoutSeconds, out string detail);

        bool Disconnect(int timeoutSeconds, out string detail);
    }
}
