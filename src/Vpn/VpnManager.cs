using System;
using System.Collections.Generic;
using System.Threading;
using BepInEx.Logging;

namespace BD2AutoVpn.Vpn
{
    public sealed class VpnManager
    {
        private readonly PluginConfig _config;
        private readonly ManualLogSource _log;
        private readonly Dictionary<string, IVpnProvider> _providers;
        private readonly object _sync = new object();

        private IVpnProvider _activeProvider;
        private bool _connectedByMod;

        public bool IsManagedConnectionActive
        {
            get
            {
                lock (_sync)
                {
                    return _activeProvider != null && _connectedByMod;
                }
            }
        }

        public string ActiveProviderName
        {
            get
            {
                lock (_sync)
                {
                    return _activeProvider?.DisplayName;
                }
            }
        }

        public VpnManager(PluginConfig config, ManualLogSource log)
        {
            _config = config;
            _log = log;
            _providers = new Dictionary<string, IVpnProvider>(StringComparer.OrdinalIgnoreCase);

            Register(new ProcessProxyProvider(config));
            Register(new CustomVpnProvider(config));
            Register(new CloudflareWarpProvider(config));
            Register(new WireGuardProvider(config));
            Register(new OpenVpnProvider(config));
        }

        private void Register(IVpnProvider provider)
        {
            _providers[provider.Id] = provider;
        }

        public void ConnectAsync(string reason)
        {
            ThreadPool.QueueUserWorkItem(_ => Connect(reason));
        }

        public void DisconnectAsync(string reason, bool force = false)
        {
            ThreadPool.QueueUserWorkItem(_ => Disconnect(reason, force));
        }

        public void ToggleAsync(string reason)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool shouldDisconnect;
                lock (_sync)
                {
                    shouldDisconnect = _activeProvider != null && _connectedByMod;
                }

                if (shouldDisconnect)
                    Disconnect(reason, force: true);
                else
                    Connect(reason);
            });
        }

        public bool Connect(string reason)
        {
            if (!_config.Enabled.Value)
                return false;

            lock (_sync)
            {
                if (_activeProvider != null && _connectedByMod)
                {
                    _log.LogInfo($"[Connect:{reason}] Already connected via {_activeProvider.DisplayName}.");
                    return true;
                }

                List<string> priorityList = _config.GetProviderPriorityList();
                if (priorityList.Count == 0)
                {
                    _log.LogWarning($"[Connect:{reason}] ProviderPriority is empty. Configure at least one provider.");
                    return false;
                }

                int timeout = _config.ConnectTimeoutSeconds.Value;
                bool fallback = _config.FallbackToNextProvider.Value;

                _log.LogInfo($"[Connect:{reason}] Trying VPN providers in priority order: {string.Join(" -> ", priorityList)}");

                foreach (string providerId in priorityList)
                {
                    if (!_providers.TryGetValue(providerId, out IVpnProvider provider))
                    {
                        _log.LogWarning($"[Connect:{reason}] Unknown provider '{providerId}' in ProviderPriority. Valid: ProcessProxy, Custom, Cloudflare, WireGuard, OpenVPN.");
                        continue;
                    }

                    if (!provider.IsAvailable(out string unavailableReason))
                    {
                        _log.LogInfo($"[Connect:{reason}] Skipping {provider.DisplayName}: {unavailableReason}");
                        continue;
                    }

                    bool? alreadyConnected = provider.IsConnected(timeout);
                    if (alreadyConnected == true)
                    {
                        _log.LogInfo($"[Connect:{reason}] {provider.DisplayName} is already connected externally. Reusing existing connection.");
                        _activeProvider = provider;
                        _connectedByMod = false;
                        return true;
                    }

                    _log.LogInfo($"[Connect:{reason}] Connecting via {provider.DisplayName} (timeout={timeout}s)...");
                    bool ok = provider.Connect(timeout, out string detail);
                    if (ok)
                    {
                        _activeProvider = provider;
                        _connectedByMod = true;
                        _log.LogInfo($"[Connect:{reason}] Connected via {provider.DisplayName}. {SanitizeOneLine(detail)}");
                        return true;
                    }

                    _log.LogWarning($"[Connect:{reason}] Failed via {provider.DisplayName}: {SanitizeOneLine(detail)}");
                    if (!fallback)
                    {
                        _log.LogWarning($"[Connect:{reason}] FallbackToNextProvider is false; stopping.");
                        return false;
                    }
                }

                _log.LogError($"[Connect:{reason}] All configured VPN providers failed or were unavailable.");
                return false;
            }
        }

        public bool Disconnect(string reason, bool force = false)
        {
            lock (_sync)
            {
                if (!force && _config.OnlyDisconnectIfConnectedByMod.Value && !_connectedByMod)
                {
                    if (_activeProvider != null)
                    {
                        _log.LogInfo($"[Disconnect:{reason}] Skipping disconnect for {_activeProvider.DisplayName} (was already connected before mod started).");
                    }
                    return false;
                }

                int timeout = _config.DisconnectTimeoutSeconds.Value;
                IVpnProvider target = _activeProvider;

                if (target == null)
                {
                    if (!force && _config.OnlyDisconnectIfConnectedByMod.Value)
                        return false;

                    target = FindFirstAvailableProvider();
                    if (target == null)
                    {
                        _log.LogInfo($"[Disconnect:{reason}] No active or available VPN provider to disconnect.");
                        return false;
                    }
                }

                _log.LogInfo($"[Disconnect:{reason}] Disconnecting {target.DisplayName} (timeout={timeout}s)...");
                bool ok = target.Disconnect(timeout, out string detail);
                if (ok)
                {
                    _log.LogInfo($"[Disconnect:{reason}] Disconnected {target.DisplayName}. {SanitizeOneLine(detail)}");
                    _activeProvider = null;
                    _connectedByMod = false;
                    return true;
                }

                _log.LogWarning($"[Disconnect:{reason}] Failed to disconnect {target.DisplayName}: {SanitizeOneLine(detail)}");
                return false;
            }
        }

        private IVpnProvider FindFirstAvailableProvider()
        {
            foreach (string providerId in _config.GetProviderPriorityList())
            {
                if (_providers.TryGetValue(providerId, out IVpnProvider provider) && provider.IsAvailable(out _))
                    return provider;
            }
            return null;
        }

        private static string SanitizeOneLine(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            return text.Replace("\r", " ").Replace("\n", " ").Trim();
        }
    }
}
