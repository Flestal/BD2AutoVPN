using System;
using System.Diagnostics;
using System.Threading;

namespace BD2AutoVpn.Vpn
{
    public sealed class CloudflareWarpProvider : IVpnProvider
    {
        private static readonly string[] DefaultCandidates =
        {
            @"C:\Program Files\Cloudflare\Cloudflare WARP\warp-cli.exe",
            @"C:\Program Files (x86)\Cloudflare\Cloudflare WARP\warp-cli.exe"
        };

        private readonly PluginConfig _config;

        public CloudflareWarpProvider(PluginConfig config)
        {
            _config = config;
        }

        public string Id => "Cloudflare";
        public string DisplayName => "Cloudflare WARP";

        private string ResolveExe()
        {
            return ProcessRunner.ResolveExecutable(_config.CloudflareExecutablePath.Value, DefaultCandidates, "warp-cli.exe");
        }

        public bool IsAvailable(out string reason)
        {
            if (!_config.CloudflareEnabled.Value)
            {
                reason = "disabled in config";
                return false;
            }

            if (ResolveExe() == null)
            {
                reason = "warp-cli.exe not found";
                return false;
            }

            reason = null;
            return true;
        }

        public bool? IsConnected(int timeoutSeconds)
        {
            string exe = ResolveExe();
            if (exe == null) return null;

            var res = ProcessRunner.Run(exe, "status", Math.Min(timeoutSeconds, 5));
            return ParseConnectedStatus(res.CombinedOutput);
        }

        public bool Connect(int timeoutSeconds, out string detail)
        {
            string exe = ResolveExe();
            if (exe == null)
            {
                detail = "warp-cli.exe not found.";
                return false;
            }

            var connectRes = ProcessRunner.Run(exe, "connect", timeoutSeconds);
            if (!connectRes.Succeeded)
            {
                detail = string.IsNullOrWhiteSpace(connectRes.CombinedOutput)
                    ? $"warp-cli connect failed (ExitCode={connectRes.ExitCode})"
                    : connectRes.CombinedOutput;
                return false;
            }

            if (!_config.CloudflareWaitForConnectedStatus.Value)
            {
                detail = connectRes.CombinedOutput;
                return true;
            }

            var sw = Stopwatch.StartNew();
            string lastStatus = connectRes.CombinedOutput;
            while (sw.Elapsed.TotalSeconds < timeoutSeconds)
            {
                var statusRes = ProcessRunner.Run(exe, "status", 3);
                lastStatus = statusRes.CombinedOutput;
                if (ParseConnectedStatus(lastStatus) == true)
                {
                    detail = lastStatus;
                    return true;
                }

                Thread.Sleep(500);
            }

            detail = $"Timed out waiting for WARP Connected status. Last status: {lastStatus}";
            return false;
        }

        public bool Disconnect(int timeoutSeconds, out string detail)
        {
            string exe = ResolveExe();
            if (exe == null)
            {
                detail = "warp-cli.exe not found.";
                return false;
            }

            var res = ProcessRunner.Run(exe, "disconnect", timeoutSeconds);
            detail = string.IsNullOrWhiteSpace(res.CombinedOutput)
                ? $"ExitCode={res.ExitCode}"
                : res.CombinedOutput;
            return res.Succeeded;
        }

        private static bool? ParseConnectedStatus(string output)
        {
            if (string.IsNullOrWhiteSpace(output))
                return null;

            if (output.IndexOf("Disconnected", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;
            if (output.IndexOf("Connecting", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;
            if (output.IndexOf("Connected", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            return false;
        }
    }
}
