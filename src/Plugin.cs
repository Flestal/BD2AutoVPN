using System;
using System.Collections.Generic;
using System.Threading;
using BepInEx;
using BepInEx.Logging;
using BD2AutoVpn.Vpn;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BD2AutoVpn
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.bdx.autovpn";
        public const string PluginName = "BD2 Auto VPN";
        public const string PluginVersion = "1.0.1";

        // Static controller survives even if the game destroys BepInEx_Manager GameObject
        // on initial scene load (when HideManagerGameObject = false in BepInEx.cfg).
        private static int _initialized;
        private static int _quitHandled;
        private static PluginConfig _config;
        private static VpnManager _vpnManager;
        private static ManualLogSource _log;
        private static Timer _pendingDisconnectTimer;
        private static readonly object _timerSync = new object();
        private static string _lastHandledScene = string.Empty;

        private void Awake()
        {
            if (Interlocked.Exchange(ref _initialized, 1) != 0)
                return;

            _log = Logger;
            _config = new PluginConfig(Config);
            _vpnManager = new VpnManager(_config, _log);

            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            Application.quitting += OnApplicationQuitting;
            AppDomain.CurrentDomain.ProcessExit += OnProcessExit;

            _log.LogInfo($"{PluginName} v{PluginVersion} loaded. Priority: {_config.ProviderPriority.Value}");

            if (_config.Enabled.Value && _config.ConnectOnStartup.Value)
            {
                if (_config.BlockStartupUntilConnected.Value)
                {
                    _vpnManager.Connect("Startup");
                }
                else
                {
                    _vpnManager.ConnectAsync("Startup");
                }
            }
        }

        private void Update()
        {
            if (_config == null || _vpnManager == null)
                return;

            if (_config.ToggleVpnHotkey.Value.IsDown())
            {
                CancelPendingDisconnect();
                _vpnManager.ToggleAsync("Hotkey:Toggle");
            }
            else if (_config.ForceDisconnectHotkey.Value.IsDown())
            {
                CancelPendingDisconnect();
                _vpnManager.DisconnectAsync("Hotkey:ForceDisconnect", force: true);
            }
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (_config != null && _config.LogSceneTransitions.Value)
            {
                _log?.LogInfo($"[Scene] Loaded: '{scene.name}' (mode={mode})");
            }

            HandleSceneName(scene.name);
        }

        private static void OnActiveSceneChanged(Scene oldScene, Scene newScene)
        {
            if (_config != null && _config.LogSceneTransitions.Value)
            {
                _log?.LogInfo($"[Scene] Active changed: '{oldScene.name}' -> '{newScene.name}'");
            }

            HandleSceneName(newScene.name);
        }

        private static void HandleSceneName(string sceneName)
        {
            if (_config == null || _vpnManager == null || !_config.Enabled.Value || string.IsNullOrWhiteSpace(sceneName))
                return;

            if (sceneName.Equals(_lastHandledScene, StringComparison.OrdinalIgnoreCase))
                return;

            HashSet<string> connectScenes = _config.GetConnectSceneSet();
            HashSet<string> disconnectScenes = _config.GetDisconnectSceneSet();

            if (connectScenes.Contains(sceneName))
            {
                _lastHandledScene = sceneName;
                CancelPendingDisconnect();
                _vpnManager.ConnectAsync($"Scene:{sceneName}");
                return;
            }

            if (disconnectScenes.Contains(sceneName))
            {
                _lastHandledScene = sceneName;
                ScheduleDisconnect(sceneName);
            }
        }

        private static void ScheduleDisconnect(string sceneName)
        {
            CancelPendingDisconnect();
            float delay = _config.DisconnectDelaySeconds.Value;
            if (delay <= 0f)
            {
                _vpnManager.DisconnectAsync($"Scene:{sceneName}");
                return;
            }

            int delayMs = Math.Max(100, (int)(delay * 1000f));
            _log?.LogInfo($"[Scene] Entered '{sceneName}'. Scheduling VPN disconnect in {delay:0.##}s...");
            lock (_timerSync)
            {
                _pendingDisconnectTimer = new Timer(_ =>
                {
                    CancelPendingDisconnect();
                    _vpnManager.Disconnect($"Scene:{sceneName}");
                }, null, delayMs, Timeout.Infinite);
            }
        }

        private static void CancelPendingDisconnect()
        {
            lock (_timerSync)
            {
                if (_pendingDisconnectTimer != null)
                {
                    try { _pendingDisconnectTimer.Dispose(); } catch { /* ignore */ }
                    _pendingDisconnectTimer = null;
                }
            }
        }

        private void OnDestroy()
        {
            // Intentionally do NOT disconnect or unsubscribe here:
            // BrownDust II destroys the BepInEx_Manager GameObject during initial scene load
            // when HideManagerGameObject = false in BepInEx.cfg.
            _log?.LogInfo("[Lifecycle] Plugin MonoBehaviour destroyed (normal if HideManagerGameObject=false). Static scene hooks remain active.");
        }

        private static void OnApplicationQuitting()
        {
            HandleShutdown("ApplicationQuitting");
        }

        private static void OnProcessExit(object sender, EventArgs e)
        {
            HandleShutdown("ProcessExit");
        }

        private static void HandleShutdown(string reason)
        {
            if (Interlocked.Exchange(ref _quitHandled, 1) != 0)
                return;

            CancelPendingDisconnect();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            Application.quitting -= OnApplicationQuitting;
            AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;

            if (_config != null && _config.DisconnectOnQuit.Value && _vpnManager != null)
            {
                _vpnManager.Disconnect(reason);
            }
        }
    }
}
