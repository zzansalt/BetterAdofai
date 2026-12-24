using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using UnityModManagerNet;

namespace BetterAdofai.Core
{
    public enum UpdateStatus
    {
        Idle,
        Checking,
        UpToDate,
        UpdateAvailable,
        Failed
    }

    /// <summary>
    /// UMM Repository.json을 백그라운드에서 조회해 새 버전 여부를 확인합니다.
    /// </summary>
    public static class UpdateChecker
    {
        private static readonly object Sync = new object();
        private static readonly Regex ObjectBlockRegex = new Regex(@"\{[^{}]*\}", RegexOptions.Compiled);
        private static readonly Regex IdRegex = new Regex(@"""Id""\s*:\s*""([^""]*)""", RegexOptions.Compiled);
        private static readonly Regex VersionRegex = new Regex(@"""Version""\s*:\s*""([^""]*)""", RegexOptions.Compiled);

        private static UpdateStatus _status = UpdateStatus.Idle;
        private static string _latestVersion;

        public static UpdateStatus Status
        {
            get { lock (Sync) return _status; }
        }

        public static string LatestVersion
        {
            get { lock (Sync) return _latestVersion; }
        }

        public static void CheckAsync(UnityModManager.ModEntry modEntry, bool force = false)
        {
            if (modEntry == null || modEntry.Info == null)
            {
                return;
            }

            string repoUrl = modEntry.Info.Repository;
            if (string.IsNullOrWhiteSpace(repoUrl) ||
                !repoUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            lock (Sync)
            {
                if (_status == UpdateStatus.Checking)
                {
                    return;
                }

                if (!force && _status != UpdateStatus.Idle)
                {
                    return;
                }

                _status = UpdateStatus.Checking;
            }

            string modId = modEntry.Info.Id;
            string currentVersion = modEntry.Info.Version;

            ThreadPool.QueueUserWorkItem(_ => RunCheck(repoUrl, modId, currentVersion));
        }

        private static void RunCheck(string repoUrl, string modId, string currentVersionStr)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

                var request = (HttpWebRequest)WebRequest.Create(repoUrl);
                request.Method = "GET";
                request.Timeout = 6000;
                request.ReadWriteTimeout = 6000;
                request.UserAgent = "BetterAdofai-UpdateChecker";

                string json;
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                {
                    if (stream == null)
                    {
                        SetResult(UpdateStatus.Failed, null);
                        return;
                    }

                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        json = reader.ReadToEnd();
                    }
                }

                if (!TryParseReleaseVersion(json, modId, out string remoteVerStr))
                {
                    SetResult(UpdateStatus.Failed, null);
                    return;
                }

                string cleanCurrent = currentVersionStr.Trim().TrimStart('v', 'V');
                string cleanRemote = remoteVerStr.Trim().TrimStart('v', 'V');

                if (Version.TryParse(cleanCurrent, out Version currentVer) &&
                    Version.TryParse(cleanRemote, out Version remoteVer))
                {
                    SetResult(
                        remoteVer > currentVer ? UpdateStatus.UpdateAvailable : UpdateStatus.UpToDate,
                        cleanRemote);
                    return;
                }

                bool differs = !string.Equals(cleanCurrent, cleanRemote, StringComparison.OrdinalIgnoreCase);
                SetResult(differs ? UpdateStatus.UpdateAvailable : UpdateStatus.UpToDate, cleanRemote);
            }
            catch
            {
                SetResult(UpdateStatus.Failed, null);
            }
        }

        private static bool TryParseReleaseVersion(string json, string targetId, out string version)
        {
            version = null;
            if (string.IsNullOrEmpty(json))
            {
                return false;
            }

            MatchCollection blocks = ObjectBlockRegex.Matches(json);
            for (int i = 0; i < blocks.Count; i++)
            {
                string block = blocks[i].Value;
                Match idMatch = IdRegex.Match(block);
                if (!idMatch.Success || !string.Equals(idMatch.Groups[1].Value, targetId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Match verMatch = VersionRegex.Match(block);
                if (!verMatch.Success || string.IsNullOrWhiteSpace(verMatch.Groups[1].Value))
                {
                    continue;
                }

                version = verMatch.Groups[1].Value.Trim();
                return true;
            }

            return false;
        }

        private static void SetResult(UpdateStatus status, string latestVersion)
        {
            lock (Sync)
            {
                _status = status;
                _latestVersion = latestVersion;
            }
        }
    }
}
