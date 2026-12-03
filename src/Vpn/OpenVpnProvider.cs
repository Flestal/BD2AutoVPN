using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace BD2AutoVpn.Vpn
{
    public sealed class OpenVpnProvider : IVpnProvider
    {
        private static readonly string[] GuiCandidates =
        {
            @"C:\Program Files\OpenVPN\bin\openvpn-gui.exe",
            @"C:\Program Files (x86)\OpenVPN\bin\openvpn-gui.exe"
        };

        private static readonly string[] CliCandidates =
        {
            @"C:\Program Files\OpenVPN\bin\openvpn.exe",
            @"C:\Program Files (x86)\OpenVPN\bin\openvpn.exe"
        };

        private readonly PluginConfig _config;
        private Process _managedCliProcess;

        public OpenVpnProvider(PluginConfig config)
        {
            _config = config;
        }

        public string Id => "OpenVPN";
        public string DisplayName => "OpenVPN";

        private bool IsGuiMode => !_config.OpenVpnMode.Value.Equals("Cli", StringComparison.OrdinalIgnoreCase);

        private string ResolveExe()
        {
            return IsGuiMode
                ? ProcessRunner.ResolveExecutable(_config.OpenVpnExecutablePath.Value, GuiCandidates, "openvpn-gui.exe")
                : ProcessRunner.ResolveExecutable(_config.OpenVpnExecutablePath.Value, CliCandidates, "openvpn.exe");
        }

        public bool IsAvailable(out string reason)
        {
            if (!_config.OpenVpnEnabled.Value)
            {
                reason = "disabled in config";
                return false;
            }

            if (string.IsNullOrWhiteSpace(_config.OpenVpnConfigNameOrPath.Value))
            {
                reason = "OpenVPN.ConfigNameOrPath is empty";
                return false;
            }

            string exe = ResolveExe();
            if (exe == null)
            {
                reason = IsGuiMode ? "openvpn-gui.exe not found" : "openvpn.exe not found";
                return false;
            }

            if (!IsGuiMode)
            {
                string cfgPath = _config.OpenVpnConfigNameOrPath.Value.Trim().Trim('"');
                if (!File.Exists(cfgPath))
                {
                    reason = $"OpenVPN config file not found: {cfgPath}";
                    return false;
                }
            }

            reason = null;
            return true;
        }

        public bool? IsConnected(int timeoutSeconds)
        {
            if (!IsGuiMode)
            {
                try
                {
                    return _managedCliProcess != null && !_managedCliProcess.HasExited;
                }
                catch
                {
                    return false;
                }
            }

            return null;
        }

        public bool Connect(int timeoutSeconds, out string detail)
        {
            string exe = ResolveExe();
            string target = _config.OpenVpnConfigNameOrPath.Value?.Trim().Trim('"');
            if (exe == null || string.IsNullOrWhiteSpace(target))
            {
                detail = "OpenVPN executable or ConfigNameOrPath is missing.";
                return false;
            }

            string extra = _config.OpenVpnExtraArgs.Value?.Trim();
            string extraSuffix = string.IsNullOrEmpty(extra) ? string.Empty : " " + extra;

            if (IsGuiMode)
            {
                string args = $"--command connect \"{target}\"{extraSuffix}";
                var res = ProcessRunner.Run(exe, args, timeoutSeconds);
                if (!res.Succeeded)
                {
                    // Fallback for older OpenVPN GUI versions using --connect
                    res = ProcessRunner.Run(exe, $"--connect \"{target}\"{extraSuffix}", timeoutSeconds);
                }

                if (!res.Succeeded)
                {
                    detail = string.IsNullOrWhiteSpace(res.CombinedOutput)
                        ? $"openvpn-gui connect failed (ExitCode={res.ExitCode})"
                        : res.CombinedOutput;
                    return false;
                }

                WaitPostConnectDelay(timeoutSeconds);
                detail = $"Triggered OpenVPN GUI connect for '{target}'.";
                return true;
            }

            try
            {
                StopManagedCliProcess();
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = $"--config \"{target}\"{extraSuffix}",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = Path.GetDirectoryName(target) ?? string.Empty
                };

                var proc = Process.Start(psi);
                if (proc == null)
                {
                    detail = "Failed to launch openvpn.exe.";
                    return false;
                }

                _managedCliProcess = proc;
                WaitPostConnectDelay(timeoutSeconds);

                if (proc.HasExited)
                {
                    detail = $"openvpn.exe exited prematurely with code {proc.ExitCode}.";
                    return false;
                }

                detail = $"Started openvpn.exe (PID={proc.Id}) with '{target}'.";
                return true;
            }
            catch (Exception ex)
            {
                detail = ex.Message;
                return false;
            }
        }

        public bool Disconnect(int timeoutSeconds, out string detail)
        {
            string target = _config.OpenVpnConfigNameOrPath.Value?.Trim().Trim('"');

            if (IsGuiMode)
            {
                string exe = ResolveExe();
                if (exe == null)
                {
                    detail = "openvpn-gui.exe not found.";
                    return false;
                }

                var res = ProcessRunner.Run(exe, $"--command disconnect \"{target}\"", timeoutSeconds);
                if (!res.Succeeded)
                {
                    res = ProcessRunner.Run(exe, $"--disconnect \"{target}\"", timeoutSeconds);
                }

                detail = string.IsNullOrWhiteSpace(res.CombinedOutput)
                    ? $"Triggered OpenVPN GUI disconnect for '{target}' (ExitCode={res.ExitCode})."
                    : res.CombinedOutput;
                return res.Succeeded;
            }

            StopManagedCliProcess();
            detail = "Stopped managed openvpn.exe process.";
            return true;
        }

        private void WaitPostConnectDelay(int timeoutSeconds)
        {
            float delay = _config.OpenVpnPostConnectDelaySeconds.Value;
            if (delay <= 0f) return;

            int ms = (int)(Math.Min(delay, timeoutSeconds) * 1000f);
            if (ms > 0)
                Thread.Sleep(ms);
        }

        private void StopManagedCliProcess()
        {
            if (_managedCliProcess == null) return;
            try
            {
                if (!_managedCliProcess.HasExited)
                {
                    _managedCliProcess.Kill();
                    _managedCliProcess.WaitForExit(3000);
                }
            }
            catch
            {
                // ignore cleanup errors
            }
            finally
            {
                try { _managedCliProcess.Dispose(); } catch { /* ignore */ }
                _managedCliProcess = null;
            }
        }
    }
}
