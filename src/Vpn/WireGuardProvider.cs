using System;
using System.IO;

namespace BD2AutoVpn.Vpn
{
    public sealed class WireGuardProvider : IVpnProvider
    {
        private static readonly string[] DefaultCandidates =
        {
            @"C:\Program Files\WireGuard\wireguard.exe",
            @"C:\Program Files (x86)\WireGuard\wireguard.exe"
        };

        private readonly PluginConfig _config;
        private bool _usedWindowsService;

        public WireGuardProvider(PluginConfig config)
        {
            _config = config;
        }

        public string Id => "WireGuard";
        public string DisplayName => "WireGuard";

        private string ResolveExe()
        {
            return ProcessRunner.ResolveExecutable(_config.WireGuardExecutablePath.Value, DefaultCandidates, "wireguard.exe");
        }

        private string ResolveTunnelName()
        {
            if (!string.IsNullOrWhiteSpace(_config.WireGuardTunnelName.Value))
                return _config.WireGuardTunnelName.Value.Trim();

            string cfgPath = _config.WireGuardConfigPath.Value?.Trim().Trim('"');
            if (!string.IsNullOrWhiteSpace(cfgPath))
                return Path.GetFileNameWithoutExtension(cfgPath);

            return null;
        }

        private string ServiceName => $"WireGuardTunnel${ResolveTunnelName()}";

        public bool IsAvailable(out string reason)
        {
            if (!_config.WireGuardEnabled.Value)
            {
                reason = "disabled in config";
                return false;
            }

            string tunnelName = ResolveTunnelName();
            if (string.IsNullOrWhiteSpace(tunnelName))
            {
                reason = "both WireGuard.ConfigPath and WireGuard.TunnelName are empty";
                return false;
            }

            string mode = _config.WireGuardMode.Value;
            bool hasConfig = !string.IsNullOrWhiteSpace(_config.WireGuardConfigPath.Value)
                && File.Exists(_config.WireGuardConfigPath.Value.Trim().Trim('"'));
            bool hasExe = ResolveExe() != null;

            if (mode.Equals("TunnelService", StringComparison.OrdinalIgnoreCase))
            {
                if (!hasExe)
                {
                    reason = "wireguard.exe not found";
                    return false;
                }
                if (!hasConfig)
                {
                    reason = "WireGuard.ConfigPath does not exist";
                    return false;
                }
            }
            else if (mode.Equals("Auto", StringComparison.OrdinalIgnoreCase))
            {
                bool serviceExists = QueryServiceExists(ServiceName, 3);
                if (!serviceExists && (!hasExe || !hasConfig))
                {
                    reason = $"service '{ServiceName}' not found and wireguard.exe/ConfigPath unavailable";
                    return false;
                }
            }

            reason = null;
            return true;
        }

        public bool? IsConnected(int timeoutSeconds)
        {
            string tunnelName = ResolveTunnelName();
            if (string.IsNullOrWhiteSpace(tunnelName))
                return null;

            var res = ProcessRunner.Run("sc.exe", $"query \"{ServiceName}\"", Math.Min(timeoutSeconds, 4));
            if (!res.Succeeded)
                return false;

            return res.CombinedOutput.IndexOf("RUNNING", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public bool Connect(int timeoutSeconds, out string detail)
        {
            string tunnelName = ResolveTunnelName();
            if (string.IsNullOrWhiteSpace(tunnelName))
            {
                detail = "WireGuard tunnel name could not be resolved.";
                return false;
            }

            string mode = _config.WireGuardMode.Value;
            string serviceName = ServiceName;
            bool useService = mode.Equals("WindowsService", StringComparison.OrdinalIgnoreCase)
                || (mode.Equals("Auto", StringComparison.OrdinalIgnoreCase) && QueryServiceExists(serviceName, 3));

            if (useService)
            {
                _usedWindowsService = true;
                var res = ProcessRunner.Run("sc.exe", $"start \"{serviceName}\"", timeoutSeconds);
                if (res.Succeeded || res.CombinedOutput.IndexOf("1056", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    // 1056 = An instance of the service is already running.
                    detail = string.IsNullOrWhiteSpace(res.CombinedOutput) ? $"Started {serviceName}" : res.CombinedOutput;
                    return true;
                }

                detail = FormatElevationHint(res);
                return false;
            }

            _usedWindowsService = false;
            string exe = ResolveExe();
            string cfgPath = _config.WireGuardConfigPath.Value?.Trim().Trim('"');
            if (exe == null || string.IsNullOrWhiteSpace(cfgPath) || !File.Exists(cfgPath))
            {
                detail = "wireguard.exe or ConfigPath is missing.";
                return false;
            }

            var installRes = ProcessRunner.Run(exe, $"/installtunnelservice \"{cfgPath}\"", timeoutSeconds);
            detail = installRes.Succeeded
                ? $"Installed WireGuard tunnel service '{tunnelName}'."
                : FormatElevationHint(installRes);
            return installRes.Succeeded;
        }

        public bool Disconnect(int timeoutSeconds, out string detail)
        {
            string tunnelName = ResolveTunnelName();
            if (string.IsNullOrWhiteSpace(tunnelName))
            {
                detail = "WireGuard tunnel name could not be resolved.";
                return false;
            }

            string mode = _config.WireGuardMode.Value;
            bool useService = _usedWindowsService || mode.Equals("WindowsService", StringComparison.OrdinalIgnoreCase);

            if (useService)
            {
                var res = ProcessRunner.Run("sc.exe", $"stop \"{ServiceName}\"", timeoutSeconds);
                if (res.Succeeded || res.CombinedOutput.IndexOf("1062", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    // 1062 = The service has not been started.
                    detail = string.IsNullOrWhiteSpace(res.CombinedOutput) ? $"Stopped {ServiceName}" : res.CombinedOutput;
                    return true;
                }

                detail = FormatElevationHint(res);
                return false;
            }

            string exe = ResolveExe();
            if (exe == null)
            {
                detail = "wireguard.exe not found.";
                return false;
            }

            var uninstallRes = ProcessRunner.Run(exe, $"/uninstalltunnelservice \"{tunnelName}\"", timeoutSeconds);
            detail = uninstallRes.Succeeded
                ? $"Uninstalled WireGuard tunnel service '{tunnelName}'."
                : FormatElevationHint(uninstallRes);
            return uninstallRes.Succeeded;
        }

        private static bool QueryServiceExists(string serviceName, int timeoutSeconds)
        {
            var res = ProcessRunner.Run("sc.exe", $"query \"{serviceName}\"", timeoutSeconds);
            return res.Succeeded;
        }

        private static string FormatElevationHint(ProcessResult res)
        {
            string output = res.CombinedOutput;
            if (output.IndexOf("Access is denied", StringComparison.OrdinalIgnoreCase) >= 0
                || output.IndexOf("액세스가 거부", StringComparison.OrdinalIgnoreCase) >= 0
                || res.ExitCode == 5)
            {
                return $"{output} (WireGuard service control requires Administrator privileges.)";
            }

            return string.IsNullOrWhiteSpace(output) ? $"ExitCode={res.ExitCode}" : output;
        }
    }
}
