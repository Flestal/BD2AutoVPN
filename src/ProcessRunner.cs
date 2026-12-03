using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace BD2AutoVpn
{
    public sealed class ProcessResult
    {
        public int ExitCode { get; set; }
        public bool TimedOut { get; set; }
        public string StdOut { get; set; } = string.Empty;
        public string StdErr { get; set; } = string.Empty;
        public string ErrorMessage { get; set; } = string.Empty;

        public bool Succeeded => !TimedOut && string.IsNullOrEmpty(ErrorMessage) && ExitCode == 0;

        public string CombinedOutput
        {
            get
            {
                var sb = new StringBuilder();
                if (!string.IsNullOrWhiteSpace(StdOut)) sb.AppendLine(StdOut.Trim());
                if (!string.IsNullOrWhiteSpace(StdErr)) sb.AppendLine(StdErr.Trim());
                if (!string.IsNullOrWhiteSpace(ErrorMessage)) sb.AppendLine(ErrorMessage.Trim());
                return sb.ToString().Trim();
            }
        }
    }

    public static class ProcessRunner
    {
        public static ProcessResult Run(
            string fileName,
            string arguments,
            int timeoutSeconds,
            string workingDirectory = null)
        {
            var result = new ProcessResult { ExitCode = -1 };
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments ?? string.Empty,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
                {
                    psi.WorkingDirectory = workingDirectory;
                }

                var stdout = new StringBuilder();
                var stderr = new StringBuilder();

                using (var process = new Process { StartInfo = psi })
                {
                    process.OutputDataReceived += (_, e) =>
                    {
                        if (e.Data != null) stdout.AppendLine(e.Data);
                    };
                    process.ErrorDataReceived += (_, e) =>
                    {
                        if (e.Data != null) stderr.AppendLine(e.Data);
                    };

                    if (!process.Start())
                    {
                        result.ErrorMessage = $"Failed to start process: {fileName}";
                        return result;
                    }

                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();

                    int timeoutMs = Math.Max(1000, timeoutSeconds * 1000);
                    if (!process.WaitForExit(timeoutMs))
                    {
                        result.TimedOut = true;
                        try { process.Kill(); } catch { /* ignore */ }
                        result.ErrorMessage = $"Process timed out after {timeoutSeconds}s: {fileName} {arguments}";
                    }
                    else
                    {
                        // Ensure async output streams finish flushing.
                        process.WaitForExit();
                        result.ExitCode = process.ExitCode;
                    }

                    result.StdOut = stdout.ToString();
                    result.StdErr = stderr.ToString();
                }
            }
            catch (Exception ex)
            {
                result.ErrorMessage = ex.Message;
            }

            return result;
        }

        public static ProcessResult RunShellCommand(string command, int timeoutSeconds, string workingDirectory = null)
        {
            return Run("cmd.exe", $"/d /s /c \"{command}\"", timeoutSeconds, workingDirectory);
        }

        public static string ResolveExecutable(string configuredPath, string[] candidatePaths, string executableName)
        {
            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                string trimmed = configuredPath.Trim().Trim('"');
                if (File.Exists(trimmed))
                    return trimmed;
            }

            if (candidatePaths != null)
            {
                foreach (string candidate in candidatePaths)
                {
                    if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
                        return candidate;
                }
            }

            if (!string.IsNullOrWhiteSpace(executableName))
            {
                string pathEnv = Environment.GetEnvironmentVariable("PATH");
                if (!string.IsNullOrWhiteSpace(pathEnv))
                {
                    foreach (string dir in pathEnv.Split(Path.PathSeparator))
                    {
                        if (string.IsNullOrWhiteSpace(dir)) continue;
                        try
                        {
                            string full = Path.Combine(dir.Trim().Trim('"'), executableName);
                            if (File.Exists(full))
                                return full;
                        }
                        catch
                        {
                            // Ignore malformed PATH entries
                        }
                    }
                }
            }

            return null;
        }
    }
}
