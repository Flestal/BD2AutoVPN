using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace BD2AutoVpn.Vpn
{
    /// <summary>
    /// Applies a process-local HTTP/HTTPS/SOCKS5 proxy inside BrownDust II.exe only.
    /// Does not create any Windows virtual network adapter or modify system routing/DNS,
    /// so other running processes (e.g. MapleStory, browsers) are completely unaffected.
    /// Supports both direct proxy URLs and auto-launching wireproxy.exe from a WireGuard .conf.
    /// </summary>
    public sealed class ProcessProxyProvider : IVpnProvider
    {
        private static readonly string[] ProxyEnvVars =
        {
            "HTTP_PROXY",
            "HTTPS_PROXY",
            "ALL_PROXY",
            "http_proxy",
            "https_proxy",
            "all_proxy"
        };

        private static readonly string[] NoProxyEnvVars =
        {
            "NO_PROXY",
            "no_proxy"
        };

        private readonly PluginConfig _config;
        private Process _managedWireProxy;
        private string _tempWireProxyConfigPath;
        private bool _proxyApplied;
        private IWebProxy _originalDefaultWebProxy;

        public ProcessProxyProvider(PluginConfig config)
        {
            _config = config;
        }

        public string Id => "ProcessProxy";
        public string DisplayName => "Process Proxy (App-Only)";

        private enum EffectiveMode
        {
            None,
            Direct,
            WireProxy
        }

        private string ResolveWireProxyExe()
        {
            string pluginDir = Path.GetDirectoryName(typeof(ProcessProxyProvider).Assembly.Location) ?? string.Empty;
            string gameDir = AppDomain.CurrentDomain.BaseDirectory ?? string.Empty;

            string[] candidates =
            {
                Path.Combine(pluginDir, "wireproxy.exe"),
                Path.Combine(gameDir, "wireproxy.exe"),
                @"C:\Program Files\wireproxy\wireproxy.exe",
                @"C:\Tools\wireproxy\wireproxy.exe"
            };

            return ProcessRunner.ResolveExecutable(_config.ProcessProxyWireProxyExePath.Value, candidates, "wireproxy.exe");
        }

        private string ResolveWireGuardConfig()
        {
            string primary = _config.ProcessProxyWireGuardConfigPath.Value?.Trim().Trim('"');
            if (!string.IsNullOrWhiteSpace(primary) && File.Exists(primary))
                return primary;

            string fallback = _config.WireGuardConfigPath.Value?.Trim().Trim('"');
            if (!string.IsNullOrWhiteSpace(fallback) && File.Exists(fallback))
                return fallback;

            return null;
        }

        private EffectiveMode ResolveMode(out string reason)
        {
            if (!_config.ProcessProxyEnabled.Value)
            {
                reason = "disabled in config";
                return EffectiveMode.None;
            }

            string mode = _config.ProcessProxyMode.Value;
            bool hasDirectUrl = !string.IsNullOrWhiteSpace(_config.ProcessProxyUrl.Value);
            string wireProxyExe = ResolveWireProxyExe();
            string wgConf = ResolveWireGuardConfig();
            string customWpConf = _config.ProcessProxyWireProxyConfigPath.Value?.Trim().Trim('"');
            bool hasWireProxyConfig = (!string.IsNullOrWhiteSpace(customWpConf) && File.Exists(customWpConf))
                || !string.IsNullOrWhiteSpace(wgConf);

            if (mode.Equals("Direct", StringComparison.OrdinalIgnoreCase))
            {
                if (!hasDirectUrl)
                {
                    reason = "ProcessProxy.ProxyUrl is empty";
                    return EffectiveMode.None;
                }
                reason = null;
                return EffectiveMode.Direct;
            }

            if (mode.Equals("WireProxy", StringComparison.OrdinalIgnoreCase))
            {
                if (wireProxyExe == null)
                {
                    reason = "wireproxy.exe not found";
                    return EffectiveMode.None;
                }
                if (!hasWireProxyConfig)
                {
                    reason = "no WireGuard .conf or wireproxy.conf found";
                    return EffectiveMode.None;
                }
                reason = null;
                return EffectiveMode.WireProxy;
            }

            // Auto mode: prefer Direct if ProxyUrl is set, otherwise WireProxy if ready.
            if (hasDirectUrl)
            {
                reason = null;
                return EffectiveMode.Direct;
            }

            if (wireProxyExe != null && hasWireProxyConfig)
            {
                reason = null;
                return EffectiveMode.WireProxy;
            }

            reason = "neither ProxyUrl nor (wireproxy.exe + WireGuard .conf) is configured";
            return EffectiveMode.None;
        }

        public bool IsAvailable(out string reason)
        {
            return ResolveMode(out reason) != EffectiveMode.None;
        }

        public bool? IsConnected(int timeoutSeconds)
        {
            return _proxyApplied;
        }

        public bool Connect(int timeoutSeconds, out string detail)
        {
            EffectiveMode mode = ResolveMode(out string reason);
            if (mode == EffectiveMode.None)
            {
                detail = reason ?? "ProcessProxy is unavailable.";
                return false;
            }

            if (mode == EffectiveMode.Direct)
            {
                string proxyUrl = _config.ProcessProxyUrl.Value.Trim();
                if (!Uri.TryCreate(proxyUrl, UriKind.Absolute, out Uri uri))
                {
                    detail = $"Invalid ProxyUrl: '{proxyUrl}'. Example: http://127.0.0.1:8080 or socks5h://127.0.0.1:1080";
                    return false;
                }

                if (_config.ProcessProxyVerifyPort.Value && !WaitForTcpPort(uri.Host, uri.Port, Math.Min(timeoutSeconds, 5)))
                {
                    detail = $"Proxy endpoint {uri.Host}:{uri.Port} is not reachable.";
                    return false;
                }

                ApplyProcessProxy(proxyUrl, _config.ProcessProxyBypassList.Value);
                detail = $"Applied process-local proxy '{MaskCredentials(proxyUrl)}' (Direct mode, zero OS network changes).";
                return true;
            }

            // WireProxy mode
            string exe = ResolveWireProxyExe();
            if (exe == null)
            {
                detail = "wireproxy.exe not found.";
                return false;
            }

            int port = _config.ProcessProxyLocalPort.Value;
            string configPath;
            string customWpConf = _config.ProcessProxyWireProxyConfigPath.Value?.Trim().Trim('"');
            if (!string.IsNullOrWhiteSpace(customWpConf) && File.Exists(customWpConf))
            {
                configPath = customWpConf;
                _tempWireProxyConfigPath = null;
            }
            else
            {
                string wgConf = ResolveWireGuardConfig();
                if (string.IsNullOrWhiteSpace(wgConf))
                {
                    detail = "WireGuard .conf path is missing.";
                    return false;
                }

                configPath = CreateTempWireProxyConfig(wgConf, port);
                _tempWireProxyConfigPath = configPath;
            }

            if (!StartWireProxy(exe, configPath, port, timeoutSeconds, out string startError))
            {
                StopManagedWireProxy();
                detail = startError;
                return false;
            }

            string localProxyUrl = $"http://127.0.0.1:{port}";
            ApplyProcessProxy(localProxyUrl, _config.ProcessProxyBypassList.Value);
            detail = $"Started wireproxy on {localProxyUrl} and applied process-local proxy (zero OS network changes).";
            return true;
        }

        public bool Disconnect(int timeoutSeconds, out string detail)
        {
            ClearProcessProxy();
            StopManagedWireProxy();
            detail = "Cleared process-local proxy settings and stopped wireproxy (if managed).";
            return true;
        }

        private bool StartWireProxy(string exe, string configPath, int port, int timeoutSeconds, out string error)
        {
            StopManagedWireProxy();
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = $"-c \"{configPath}\"",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = Path.GetDirectoryName(configPath) ?? string.Empty
                };

                var stderr = new StringBuilder();
                var proc = new Process { StartInfo = psi };
                proc.ErrorDataReceived += (_, e) =>
                {
                    if (e.Data != null && stderr.Length < 1024)
                        stderr.AppendLine(e.Data);
                };

                if (!proc.Start())
                {
                    error = $"Failed to start wireproxy: {exe}";
                    return false;
                }

                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                _managedWireProxy = proc;

                var sw = Stopwatch.StartNew();
                while (sw.Elapsed.TotalSeconds < timeoutSeconds)
                {
                    if (proc.HasExited)
                    {
                        error = $"wireproxy exited prematurely (ExitCode={proc.ExitCode}): {stderr.ToString().Trim()}";
                        return false;
                    }

                    if (TryConnectTcp("127.0.0.1", port, 250))
                    {
                        error = null;
                        return true;
                    }

                    Thread.Sleep(200);
                }

                error = $"Timed out waiting for wireproxy to listen on 127.0.0.1:{port}. {stderr.ToString().Trim()}";
                return false;
            }
            catch (Exception ex)
            {
                error = $"Error starting wireproxy: {ex.Message}";
                return false;
            }
        }

        private void StopManagedWireProxy()
        {
            if (_managedWireProxy != null)
            {
                try
                {
                    if (!_managedWireProxy.HasExited)
                    {
                        _managedWireProxy.Kill();
                        _managedWireProxy.WaitForExit(3000);
                    }
                }
                catch
                {
                    // ignore cleanup errors
                }
                finally
                {
                    try { _managedWireProxy.Dispose(); } catch { /* ignore */ }
                    _managedWireProxy = null;
                }
            }

            if (!string.IsNullOrEmpty(_tempWireProxyConfigPath))
            {
                try
                {
                    if (File.Exists(_tempWireProxyConfigPath))
                        File.Delete(_tempWireProxyConfigPath);
                }
                catch
                {
                    // ignore temp file cleanup errors
                }
                _tempWireProxyConfigPath = null;
            }
        }

        private static string CreateTempWireProxyConfig(string wgConfigPath, int httpPort)
        {
            string dir = Path.Combine(Path.GetTempPath(), "BD2AutoVpn");
            Directory.CreateDirectory(dir);
            string filePath = Path.Combine(dir, $"wireproxy_{Process.GetCurrentProcess().Id}.conf");

            var sb = new StringBuilder();
            sb.AppendLine($"WGConfig = {wgConfigPath}");
            sb.AppendLine();
            sb.AppendLine("[http]");
            sb.AppendLine($"BindAddress = 127.0.0.1:{httpPort}");

            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return filePath;
        }

        private void ApplyProcessProxy(string proxyUrl, string bypassList)
        {
            if (!_proxyApplied)
            {
                _originalDefaultWebProxy = WebRequest.DefaultWebProxy;
            }

            foreach (string varName in ProxyEnvVars)
            {
                SetProcessEnvEverywhere(varName, proxyUrl);
            }

            string noProxy = string.IsNullOrWhiteSpace(bypassList) ? "localhost,127.0.0.1" : bypassList.Trim();
            foreach (string varName in NoProxyEnvVars)
            {
                SetProcessEnvEverywhere(varName, noProxy);
            }

            // Configure .NET DefaultWebProxy for HTTP/HTTPS proxy URLs.
            // (SOCKS5 URLs are handled by libcurl/UnityWebRequest via ALL_PROXY/HTTPS_PROXY.)
            if (Uri.TryCreate(proxyUrl, UriKind.Absolute, out Uri uri)
                && (uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
                    || uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)))
            {
                var webProxy = new WebProxy(uri, BypassOnLocal: true);
                if (!string.IsNullOrEmpty(uri.UserInfo))
                {
                    string[] parts = uri.UserInfo.Split(new[] { ':' }, 2);
                    string user = Uri.UnescapeDataString(parts[0]);
                    string pass = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty;
                    webProxy.Credentials = new NetworkCredential(user, pass);
                }
                WebRequest.DefaultWebProxy = webProxy;
            }

            _proxyApplied = true;
        }

        private void ClearProcessProxy()
        {
            foreach (string varName in ProxyEnvVars)
            {
                SetProcessEnvEverywhere(varName, null);
            }

            foreach (string varName in NoProxyEnvVars)
            {
                SetProcessEnvEverywhere(varName, null);
            }

            if (_proxyApplied)
            {
                WebRequest.DefaultWebProxy = _originalDefaultWebProxy;
                _proxyApplied = false;
            }
        }

        /// <summary>
        /// Updates both the Win32/.NET process environment block and the native C runtime
        /// environment tables (ucrtbase.dll & msvcrt.dll) so UnityPlayer's embedded libcurl
        /// immediately observes runtime proxy ON/OFF changes.
        /// </summary>
        private static void SetProcessEnvEverywhere(string name, string value)
        {
            try
            {
                Environment.SetEnvironmentVariable(name, value, EnvironmentVariableTarget.Process);
            }
            catch
            {
                // ignore
            }

            string crtValue = value ?? string.Empty;
            try { NativeMethods.UcrtPutEnv(name, crtValue); } catch { /* ignore */ }
            try { NativeMethods.MsvcrtPutEnv(name, crtValue); } catch { /* ignore */ }
        }

        private static bool WaitForTcpPort(string host, int port, int timeoutSeconds)
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < timeoutSeconds)
            {
                if (TryConnectTcp(host, port, 500))
                    return true;
                Thread.Sleep(200);
            }
            return false;
        }

        private static bool TryConnectTcp(string host, int port, int timeoutMs)
        {
            try
            {
                using (var client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect(host, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(timeoutMs))
                        return false;
                    client.EndConnect(ar);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string MaskCredentials(string rawUrl)
        {
            if (Uri.TryCreate(rawUrl, UriKind.Absolute, out Uri uri) && !string.IsNullOrEmpty(uri.UserInfo))
            {
                return $"{uri.Scheme}://***@{uri.Host}:{uri.Port}";
            }
            return rawUrl;
        }

        private static class NativeMethods
        {
            [DllImport("ucrtbase.dll", EntryPoint = "_putenv_s", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
            internal static extern int UcrtPutEnv(string varName, string value);

            [DllImport("msvcrt.dll", EntryPoint = "_putenv_s", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
            internal static extern int MsvcrtPutEnv(string varName, string value);
        }
    }
}
