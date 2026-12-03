using System;

namespace BD2AutoVpn.Vpn
{
    public sealed class CustomVpnProvider : IVpnProvider
    {
        private readonly PluginConfig _config;

        public CustomVpnProvider(PluginConfig config)
        {
            _config = config;
        }

        public string Id => "Custom";
        public string DisplayName => "Custom VPN";

        public bool IsAvailable(out string reason)
        {
            if (!_config.CustomEnabled.Value)
            {
                reason = "disabled in config";
                return false;
            }

            if (string.IsNullOrWhiteSpace(_config.CustomConnectCommand.Value))
            {
                reason = "ConnectCommand is empty";
                return false;
            }

            reason = null;
            return true;
        }

        public bool? IsConnected(int timeoutSeconds)
        {
            string statusCmd = _config.CustomStatusCommand.Value;
            if (string.IsNullOrWhiteSpace(statusCmd))
                return null;

            var res = ProcessRunner.RunShellCommand(statusCmd, Math.Min(timeoutSeconds, 5), _config.CustomWorkingDirectory.Value);
            string output = res.CombinedOutput;
            string keyword = _config.CustomStatusConnectedKeyword.Value;
            if (string.IsNullOrWhiteSpace(keyword))
                return res.Succeeded;

            bool containsConnected = output.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0;
            bool containsDisconnected = output.IndexOf("Disconnected", StringComparison.OrdinalIgnoreCase) >= 0;
            if (containsDisconnected && !keyword.Equals("Disconnected", StringComparison.OrdinalIgnoreCase))
                return false;

            return containsConnected;
        }

        public bool Connect(int timeoutSeconds, out string detail)
        {
            string cmd = _config.CustomConnectCommand.Value;
            if (string.IsNullOrWhiteSpace(cmd))
            {
                detail = "ConnectCommand is empty.";
                return false;
            }

            var res = ProcessRunner.RunShellCommand(cmd, timeoutSeconds, _config.CustomWorkingDirectory.Value);
            detail = string.IsNullOrWhiteSpace(res.CombinedOutput)
                ? $"ExitCode={res.ExitCode}"
                : res.CombinedOutput;
            return res.Succeeded;
        }

        public bool Disconnect(int timeoutSeconds, out string detail)
        {
            string cmd = _config.CustomDisconnectCommand.Value;
            if (string.IsNullOrWhiteSpace(cmd))
            {
                detail = "DisconnectCommand is empty; skipped.";
                return true;
            }

            var res = ProcessRunner.RunShellCommand(cmd, timeoutSeconds, _config.CustomWorkingDirectory.Value);
            detail = string.IsNullOrWhiteSpace(res.CombinedOutput)
                ? $"ExitCode={res.ExitCode}"
                : res.CombinedOutput;
            return res.Succeeded;
        }
    }
}
