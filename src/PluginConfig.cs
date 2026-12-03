using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace BD2AutoVpn
{
    public sealed class PluginConfig
    {
        // 01. General
        public ConfigEntry<bool> Enabled { get; }
        public ConfigEntry<bool> ConnectOnStartup { get; }
        public ConfigEntry<bool> BlockStartupUntilConnected { get; }
        public ConfigEntry<bool> DisconnectOnQuit { get; }
        public ConfigEntry<bool> OnlyDisconnectIfConnectedByMod { get; }
        public ConfigEntry<bool> FallbackToNextProvider { get; }
        public ConfigEntry<int> ConnectTimeoutSeconds { get; }
        public ConfigEntry<int> DisconnectTimeoutSeconds { get; }
        public ConfigEntry<float> DisconnectDelaySeconds { get; }

        // 02. Scenes
        public ConfigEntry<bool> LogSceneTransitions { get; }
        public ConfigEntry<string> ConnectOnScenes { get; }
        public ConfigEntry<string> DisconnectOnScenes { get; }

        // 03. Priority
        public ConfigEntry<string> ProviderPriority { get; }

        // 04. Process Proxy (App-Only, Zero OS Network Changes)
        public ConfigEntry<bool> ProcessProxyEnabled { get; }
        public ConfigEntry<string> ProcessProxyMode { get; }
        public ConfigEntry<string> ProcessProxyUrl { get; }
        public ConfigEntry<string> ProcessProxyBypassList { get; }
        public ConfigEntry<bool> ProcessProxyVerifyPort { get; }
        public ConfigEntry<string> ProcessProxyWireProxyExePath { get; }
        public ConfigEntry<string> ProcessProxyWireGuardConfigPath { get; }
        public ConfigEntry<string> ProcessProxyWireProxyConfigPath { get; }
        public ConfigEntry<int> ProcessProxyLocalPort { get; }

        // 05. Custom VPN
        public ConfigEntry<bool> CustomEnabled { get; }
        public ConfigEntry<string> CustomConnectCommand { get; }
        public ConfigEntry<string> CustomDisconnectCommand { get; }
        public ConfigEntry<string> CustomStatusCommand { get; }
        public ConfigEntry<string> CustomStatusConnectedKeyword { get; }
        public ConfigEntry<string> CustomWorkingDirectory { get; }

        // 05. Cloudflare WARP
        public ConfigEntry<bool> CloudflareEnabled { get; }
        public ConfigEntry<string> CloudflareExecutablePath { get; }
        public ConfigEntry<bool> CloudflareWaitForConnectedStatus { get; }

        // 06. WireGuard
        public ConfigEntry<bool> WireGuardEnabled { get; }
        public ConfigEntry<string> WireGuardExecutablePath { get; }
        public ConfigEntry<string> WireGuardConfigPath { get; }
        public ConfigEntry<string> WireGuardTunnelName { get; }
        public ConfigEntry<string> WireGuardMode { get; }

        // 07. OpenVPN
        public ConfigEntry<bool> OpenVpnEnabled { get; }
        public ConfigEntry<string> OpenVpnMode { get; }
        public ConfigEntry<string> OpenVpnExecutablePath { get; }
        public ConfigEntry<string> OpenVpnConfigNameOrPath { get; }
        public ConfigEntry<string> OpenVpnExtraArgs { get; }
        public ConfigEntry<float> OpenVpnPostConnectDelaySeconds { get; }

        // 08. Hotkeys
        public ConfigEntry<KeyboardShortcut> ToggleVpnHotkey { get; }
        public ConfigEntry<KeyboardShortcut> ForceDisconnectHotkey { get; }

        public PluginConfig(ConfigFile config)
        {
            // 01. General
            Enabled = config.Bind(
                "01. General",
                "Enabled",
                true,
                "Enable or disable automatic VPN control.");

            ConnectOnStartup = config.Bind(
                "01. General",
                "ConnectOnStartup",
                true,
                "Automatically connect VPN as soon as the game starts (before login).");

            BlockStartupUntilConnected = config.Bind(
                "01. General",
                "BlockStartupUntilConnected",
                true,
                "Wait until VPN connection finishes (up to ConnectTimeoutSeconds) during startup so login requests go through VPN.");

            DisconnectOnQuit = config.Bind(
                "01. General",
                "DisconnectOnQuit",
                true,
                "Automatically disconnect VPN when the game exits.");

            OnlyDisconnectIfConnectedByMod = config.Bind(
                "01. General",
                "OnlyDisconnectIfConnectedByMod",
                true,
                "If true, only disconnect VPN when this mod initiated the connection (preserves manually enabled VPN).");

            FallbackToNextProvider = config.Bind(
                "01. General",
                "FallbackToNextProvider",
                true,
                "If a provider fails to connect, automatically try the next provider in ProviderPriority.");

            ConnectTimeoutSeconds = config.Bind(
                "01. General",
                "ConnectTimeoutSeconds",
                20,
                new ConfigDescription("Maximum seconds to wait for a VPN provider to connect.", new AcceptableValueRange<int>(3, 120)));

            DisconnectTimeoutSeconds = config.Bind(
                "01. General",
                "DisconnectTimeoutSeconds",
                10,
                new ConfigDescription("Maximum seconds to wait for a VPN provider to disconnect.", new AcceptableValueRange<int>(2, 60)));

            DisconnectDelaySeconds = config.Bind(
                "01. General",
                "DisconnectDelaySeconds",
                2.0f,
                new ConfigDescription("Seconds to wait after entering a DisconnectOnScenes scene before turning off VPN.", new AcceptableValueRange<float>(0f, 30f)));

            // 02. Scenes
            LogSceneTransitions = config.Bind(
                "02. Scenes",
                "LogSceneTransitions",
                true,
                "Log every loaded/active Unity scene name to BepInEx/LogOutput.log (useful for tuning scene names).");

            ConnectOnScenes = config.Bind(
                "02. Scenes",
                "ConnectOnScenes",
                "Splash,ReGame,Title,Login",
                "Comma-separated scene names that trigger VPN connect (e.g. when returning to title/re-login). Case-insensitive.");

            DisconnectOnScenes = config.Bind(
                "02. Scenes",
                "DisconnectOnScenes",
                "Pack,MyRoom,Lobby,Home,Main",
                "Comma-separated scene names that trigger VPN disconnect (after login succeeds). Case-insensitive.");

            // 03. Priority
            ProviderPriority = config.Bind(
                "03. Priority",
                "ProviderPriority",
                "ProcessProxy,WireGuard,Custom,Cloudflare,OpenVPN",
                "Comma-separated VPN/Proxy provider priority order. Valid values: ProcessProxy, WireGuard, Custom, Cloudflare, OpenVPN. Reorder freely.");

            // 04. Process Proxy (App-Only)
            ProcessProxyEnabled = config.Bind(
                "04. Process Proxy",
                "Enabled",
                true,
                "Enable app-only process proxy (applies only inside BrownDust II.exe; does NOT touch Windows network adapters or other games).");

            ProcessProxyMode = config.Bind(
                "04. Process Proxy",
                "Mode",
                "Auto",
                new ConfigDescription(
                    "Auto: use ProxyUrl if set, else launch wireproxy.exe with WireGuard .conf. Direct: use ProxyUrl only. WireProxy: launch wireproxy.exe.",
                    new AcceptableValueList<string>("Auto", "Direct", "WireProxy")));

            ProcessProxyUrl = config.Bind(
                "04. Process Proxy",
                "ProxyUrl",
                "",
                "Direct HTTP/HTTPS/SOCKS5 proxy URL (e.g. http://127.0.0.1:8080 or socks5h://user:pass@jp.host:1080). Leave empty to use WireProxy mode.");

            ProcessProxyBypassList = config.Bind(
                "04. Process Proxy",
                "BypassList",
                "localhost,127.0.0.1",
                "Comma-separated hosts that bypass the process proxy (NO_PROXY).");

            ProcessProxyVerifyPort = config.Bind(
                "04. Process Proxy",
                "VerifyPort",
                true,
                "In Direct mode, verify the proxy host:port is reachable before marking connected (allows fallback if proxy is down).");

            ProcessProxyWireProxyExePath = config.Bind(
                "04. Process Proxy",
                "WireProxyExePath",
                "",
                "Path to wireproxy.exe. Leave empty to auto-detect from BepInEx/plugins, game folder, or PATH.");

            ProcessProxyWireGuardConfigPath = config.Bind(
                "04. Process Proxy",
                "WireGuardConfigPath",
                "",
                "Path to WireGuard .conf (e.g. japan.conf) for WireProxy mode. If empty, automatically falls back to [06. WireGuard] ConfigPath.");

            ProcessProxyWireProxyConfigPath = config.Bind(
                "04. Process Proxy",
                "WireProxyConfigPath",
                "",
                "Optional path to an existing wireproxy.conf file. If set, used directly instead of auto-generating from WireGuard .conf.");

            ProcessProxyLocalPort = config.Bind(
                "04. Process Proxy",
                "LocalPort",
                18080,
                new ConfigDescription("Local loopback HTTP proxy port bound by wireproxy (127.0.0.1:<port>).", new AcceptableValueRange<int>(1024, 65535)));

            // 05. Custom VPN
            CustomEnabled = config.Bind(
                "04. Custom VPN",
                "Enabled",
                true,
                "Enable the Custom command VPN provider.");

            CustomConnectCommand = config.Bind(
                "04. Custom VPN",
                "ConnectCommand",
                "",
                "Shell command to connect your custom VPN (e.g. rasdial \"MyVPN\" user pass, or mullvad connect). Leave empty to skip to next priority.");

            CustomDisconnectCommand = config.Bind(
                "04. Custom VPN",
                "DisconnectCommand",
                "",
                "Shell command to disconnect your custom VPN (e.g. rasdial \"MyVPN\" /disconnect, or mullvad disconnect).");

            CustomStatusCommand = config.Bind(
                "04. Custom VPN",
                "StatusCommand",
                "",
                "Optional shell command to check if custom VPN is already connected.");

            CustomStatusConnectedKeyword = config.Bind(
                "04. Custom VPN",
                "StatusConnectedKeyword",
                "Connected",
                "Keyword in StatusCommand output indicating VPN is already connected (case-insensitive).");

            CustomWorkingDirectory = config.Bind(
                "04. Custom VPN",
                "WorkingDirectory",
                "",
                "Optional working directory for Custom VPN commands.");

            // 05. Cloudflare WARP
            CloudflareEnabled = config.Bind(
                "05. Cloudflare WARP",
                "Enabled",
                true,
                "Enable Cloudflare WARP (warp-cli) provider.");

            CloudflareExecutablePath = config.Bind(
                "05. Cloudflare WARP",
                "ExecutablePath",
                "",
                "Path to warp-cli.exe. Leave empty to auto-detect from PATH or Program Files.");

            CloudflareWaitForConnectedStatus = config.Bind(
                "05. Cloudflare WARP",
                "WaitForConnectedStatus",
                true,
                "Poll 'warp-cli status' after connecting until status reports Connected.");

            // 06. WireGuard
            WireGuardEnabled = config.Bind(
                "06. WireGuard",
                "Enabled",
                true,
                "Enable WireGuard provider.");

            WireGuardExecutablePath = config.Bind(
                "06. WireGuard",
                "ExecutablePath",
                "",
                "Path to wireguard.exe. Leave empty to auto-detect from PATH or Program Files.");

            WireGuardConfigPath = config.Bind(
                "06. WireGuard",
                "ConfigPath",
                "",
                "Full path to the WireGuard .conf file (required for TunnelService mode, optional if WindowsService already exists).");

            WireGuardTunnelName = config.Bind(
                "06. WireGuard",
                "TunnelName",
                "",
                "WireGuard tunnel name (e.g. jp). If empty, derived from ConfigPath filename without extension.");

            WireGuardMode = config.Bind(
                "06. WireGuard",
                "Mode",
                "Auto",
                new ConfigDescription(
                    "Auto: use existing WireGuardTunnel$<name> Windows service if present, else install/uninstall via wireguard.exe. TunnelService: always use wireguard.exe. WindowsService: always use sc start/stop.",
                    new AcceptableValueList<string>("Auto", "TunnelService", "WindowsService")));

            // 07. OpenVPN
            OpenVpnEnabled = config.Bind(
                "07. OpenVPN",
                "Enabled",
                true,
                "Enable OpenVPN provider.");

            OpenVpnMode = config.Bind(
                "07. OpenVPN",
                "Mode",
                "Gui",
                new ConfigDescription(
                    "Gui: control openvpn-gui.exe (--connect / --disconnect). Cli: launch openvpn.exe --config and stop it on disconnect.",
                    new AcceptableValueList<string>("Gui", "Cli")));

            OpenVpnExecutablePath = config.Bind(
                "07. OpenVPN",
                "ExecutablePath",
                "",
                "Path to openvpn-gui.exe (Gui mode) or openvpn.exe (Cli mode). Leave empty to auto-detect.");

            OpenVpnConfigNameOrPath = config.Bind(
                "07. OpenVPN",
                "ConfigNameOrPath",
                "",
                "Profile filename for Gui mode (e.g. jp.ovpn) or full .ovpn file path for Cli mode.");

            OpenVpnExtraArgs = config.Bind(
                "07. OpenVPN",
                "ExtraArgs",
                "",
                "Optional extra CLI arguments for OpenVPN (e.g. --auth-user-pass \"C:\\vpn\\auth.txt\").");

            OpenVpnPostConnectDelaySeconds = config.Bind(
                "07. OpenVPN",
                "PostConnectDelaySeconds",
                3.0f,
                new ConfigDescription("Seconds to wait after triggering OpenVPN connect so the tunnel handshake can finish.", new AcceptableValueRange<float>(0f, 30f)));

            // 08. Hotkeys
            ToggleVpnHotkey = config.Bind(
                "08. Hotkeys",
                "ToggleVpnHotkey",
                new KeyboardShortcut(KeyCode.V, KeyCode.LeftControl, KeyCode.LeftShift),
                "Manual hotkey to toggle VPN connect/disconnect.");

            ForceDisconnectHotkey = config.Bind(
                "08. Hotkeys",
                "ForceDisconnectHotkey",
                KeyboardShortcut.Empty,
                "Optional hotkey to force disconnect VPN immediately.");
        }

        public List<string> GetProviderPriorityList()
        {
            return ParseCsv(ProviderPriority.Value);
        }

        public HashSet<string> GetConnectSceneSet()
        {
            return new HashSet<string>(ParseCsv(ConnectOnScenes.Value), StringComparer.OrdinalIgnoreCase);
        }

        public HashSet<string> GetDisconnectSceneSet()
        {
            return new HashSet<string>(ParseCsv(DisconnectOnScenes.Value), StringComparer.OrdinalIgnoreCase);
        }

        private static List<string> ParseCsv(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return new List<string>();

            return raw
                .Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => s.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
