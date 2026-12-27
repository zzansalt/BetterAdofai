using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json;

namespace BetterAdofai.Modules.Replay
{
    /// <summary>
    /// .bareplay 파일의 저장·헤더 단독 스캔·전체 로드·삭제를 담당합니다.
    /// 포맷: [4B Magic "BARP"][2B Version][4B HeaderByteLen][UTF-8 Header JSON][GZip UTF-8 Body JSON]
    /// </summary>
    public static class ReplayStorage
    {
        public const string FileExtension = ".bareplay";
        private const ushort CurrentContainerVersion = 1;
        private static readonly byte[] MagicBytes = { (byte)'B', (byte)'A', (byte)'R', (byte)'P' };

        private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            Formatting = Formatting.None,
            NullValueHandling = NullValueHandling.Ignore
        };

        public static string GetDefaultDirectory()
        {
            string modPath = Main.ModEntry != null ? Main.ModEntry.Path : AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(modPath, "Replays");
        }

        public static string ResolveDirectory(ReplaySettings settings)
        {
            string custom = settings != null ? settings.StorageDirectory : null;
            if (!string.IsNullOrWhiteSpace(custom))
            {
                try
                {
                    string full = Path.GetFullPath(custom.Trim());
                    Directory.CreateDirectory(full);
                    return full;
                }
                catch
                {
                    // 잘못된 경로면 기본 경로로 안전 폴백합니다.
                }
            }

            string fallback = GetDefaultDirectory();
            try
            {
                Directory.CreateDirectory(fallback);
            }
            catch
            {
                // Ignore directory creation errors; caller handles write failures.
            }

            return fallback;
        }

        public static string Save(ReplayData data, string directory)
        {
            if (data == null || data.Header == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            if (string.IsNullOrWhiteSpace(directory))
            {
                directory = GetDefaultDirectory();
            }

            Directory.CreateDirectory(directory);

            if (string.IsNullOrWhiteSpace(data.Header.Id))
            {
                data.Header.Id = Guid.NewGuid().ToString("N");
            }

            if (string.IsNullOrWhiteSpace(data.Header.RecordedAtUtc))
            {
                data.Header.RecordedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            }

            data.Header.HasEmbeddedLevelJson =
                data.Body != null && !string.IsNullOrEmpty(data.Body.EmbeddedLevelJson);

            string fileName = BuildSafeFileName(data.Header);
            string targetPath = !string.IsNullOrWhiteSpace(data.FilePath) &&
                string.Equals(Path.GetDirectoryName(data.FilePath), directory, StringComparison.OrdinalIgnoreCase)
                ? data.FilePath
                : EnsureUniqueFilePath(directory, fileName);

            string tempPath = targetPath + ".tmp";

            byte[] headerBytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(data.Header, JsonSettings));
            byte[] bodyJsonBytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(data.Body ?? new ReplayBody(), JsonSettings));

            using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new BinaryWriter(fs, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(MagicBytes);
                writer.Write(CurrentContainerVersion);
                writer.Write(headerBytes.Length);
                writer.Write(headerBytes);
                writer.Flush();

                using (var gzip = new GZipStream(fs, CompressionLevel.Fastest, leaveOpen: true))
                {
                    gzip.Write(bodyJsonBytes, 0, bodyJsonBytes.Length);
                }
            }

            if (File.Exists(targetPath))
            {
                File.Delete(targetPath);
            }

            File.Move(tempPath, targetPath);
            data.FilePath = targetPath;
            return targetPath;
        }

        public static ReplayHeader ReadHeaderOnly(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return null;
            }

            try
            {
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new BinaryReader(fs, Encoding.UTF8, leaveOpen: true))
                {
                    if (!ReadHeaderBytes(reader, out byte[] headerBytes))
                    {
                        return null;
                    }

                    string headerJson = Encoding.UTF8.GetString(headerBytes);
                    ReplayHeader header = JsonConvert.DeserializeObject<ReplayHeader>(headerJson, JsonSettings);
                    EnsureHeaderArrays(header);
                    return header;
                }
            }
            catch
            {
                return null;
            }
        }

        public static ReplayData Load(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return null;
            }

            try
            {
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new BinaryReader(fs, Encoding.UTF8, leaveOpen: true))
                {
                    if (!ReadHeaderBytes(reader, out byte[] headerBytes))
                    {
                        return null;
                    }

                    string headerJson = Encoding.UTF8.GetString(headerBytes);
                    ReplayHeader header = JsonConvert.DeserializeObject<ReplayHeader>(headerJson, JsonSettings);
                    if (header == null)
                    {
                        return null;
                    }
                    EnsureHeaderArrays(header);

                    ReplayBody body;
                    using (var gzip = new GZipStream(fs, CompressionMode.Decompress, leaveOpen: true))
                    using (var sr = new StreamReader(gzip, Encoding.UTF8))
                    {
                        string bodyJson = sr.ReadToEnd();
                        body = JsonConvert.DeserializeObject<ReplayBody>(bodyJson, JsonSettings) ?? new ReplayBody();
                    }

                    if (body.Events == null) body.Events = new List<ReplayEvent>();
                    if (body.Frames == null) body.Frames = new List<ReplayFrame>();

                    return new ReplayData
                    {
                        Header = header,
                        Body = body,
                        FilePath = filePath
                    };
                }
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[Replay] 리플레이 로드 실패 ({Path.GetFileName(filePath)}): {ex.Message}");
                return null;
            }
        }

        public static List<ReplayListEntry> ScanDirectory(string directory)
        {
            var results = new List<ReplayListEntry>(64);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                return results;
            }

            try
            {
                string[] files = Directory.GetFiles(directory, "*" + FileExtension, SearchOption.TopDirectoryOnly);
                for (int i = 0; i < files.Length; i++)
                {
                    string path = files[i];
                    ReplayHeader header = ReadHeaderOnly(path);
                    if (header == null)
                    {
                        continue;
                    }

                    long size = 0;
                    DateTime fallbackTime = DateTime.MinValue;
                    try
                    {
                        var info = new FileInfo(path);
                        size = info.Length;
                        fallbackTime = info.LastWriteTime;
                    }
                    catch
                    {
                        // Ignore file metadata failure.
                    }

                    DateTime recordedLocal = fallbackTime;
                    if (!string.IsNullOrEmpty(header.RecordedAtUtc) &&
                        DateTime.TryParse(header.RecordedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime parsed))
                    {
                        recordedLocal = parsed.ToLocalTime();
                    }

                    results.Add(new ReplayListEntry
                    {
                        Header = header,
                        FilePath = path,
                        FileSizeBytes = size,
                        RecordedAtLocal = recordedLocal
                    });
                }
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[Replay] 목록 스캔 실패: {ex.Message}");
            }

            results.Sort((a, b) => b.RecordedAtLocal.CompareTo(a.RecordedAtLocal));
            return results;
        }

        public static bool Delete(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return false;
            }

            try
            {
                File.Delete(filePath);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool UpdateLevelPath(string filePath, string newLevelPath)
        {
            ReplayData data = Load(filePath);
            if (data == null || string.IsNullOrWhiteSpace(newLevelPath))
            {
                return false;
            }

            data.Header.LevelPath = newLevelPath.Trim();
            try
            {
                Save(data, Path.GetDirectoryName(filePath));
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool ReadHeaderBytes(BinaryReader reader, out byte[] headerBytes)
        {
            headerBytes = null;
            if (reader.BaseStream.Length < 10)
            {
                return false;
            }

            byte[] magic = reader.ReadBytes(4);
            if (magic.Length != 4 ||
                magic[0] != MagicBytes[0] ||
                magic[1] != MagicBytes[1] ||
                magic[2] != MagicBytes[2] ||
                magic[3] != MagicBytes[3])
            {
                return false;
            }

            ushort version = reader.ReadUInt16();
            if (version < 1 || version > CurrentContainerVersion)
            {
                return false;
            }

            int headerLen = reader.ReadInt32();
            if (headerLen <= 0 || headerLen > 4 * 1024 * 1024 || headerLen > reader.BaseStream.Length - reader.BaseStream.Position)
            {
                return false;
            }

            headerBytes = reader.ReadBytes(headerLen);
            return headerBytes.Length == headerLen;
        }

        private static void EnsureHeaderArrays(ReplayHeader header)
        {
            if (header == null)
            {
                return;
            }

            if (header.JudgementCounts == null || header.JudgementCounts.Length != ReplayJudgementHelper.SlotCount)
            {
                header.JudgementCounts = new int[ReplayJudgementHelper.SlotCount];
            }
        }

        private static string BuildSafeFileName(ReplayHeader header)
        {
            DateTime stampTime = DateTime.Now;
            if (!string.IsNullOrEmpty(header.RecordedAtUtc) &&
                DateTime.TryParse(header.RecordedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime parsed))
            {
                stampTime = parsed.ToLocalTime();
            }

            // Windows 파일명에 ':'가 불가하므로 시간 구분자는 '-'로 저장하고, UI 표시에는 'yyyyMMdd HH:mm:ss 맵 이름'을 사용합니다.
            string stamp = stampTime.ToString("yyyyMMdd HH-mm-ss", CultureInfo.InvariantCulture);
            string title = SanitizeFileNameSegment(header.GetDisplayTitle());
            if (title.Length > 48)
            {
                title = title.Substring(0, 48).Trim();
            }

            return $"{stamp} {title}{FileExtension}";
        }

        private static string EnsureUniqueFilePath(string directory, string fileName)
        {
            string candidate = Path.Combine(directory, fileName);
            if (!File.Exists(candidate))
            {
                return candidate;
            }

            string stem = Path.GetFileNameWithoutExtension(fileName);
            string ext = Path.GetExtension(fileName);
            for (int n = 2; n < 1000; n++)
            {
                string next = Path.Combine(directory, $"{stem} ({n}){ext}");
                if (!File.Exists(next))
                {
                    return next;
                }
            }

            return Path.Combine(directory, $"{stem}_{Guid.NewGuid().ToString("N").Substring(0, 6)}{ext}");
        }

        private static string SanitizeFileNameSegment(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return "Replay";
            }

            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                bool isInvalid = c < 32 || Array.IndexOf(invalid, c) >= 0;
                sb.Append(isInvalid ? '_' : c);
            }

            string cleaned = sb.ToString().Trim(' ', '.');
            return string.IsNullOrEmpty(cleaned) ? "Replay" : cleaned;
        }
    }
}
