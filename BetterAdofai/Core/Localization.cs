using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace BetterAdofai.Core
{
    public sealed class LocaleInfo
    {
        public string Code { get; }
        public string DisplayName { get; }

        public LocaleInfo(string code, string displayName)
        {
            Code = code;
            DisplayName = displayName;
        }
    }

    /// <summary>
    /// Locales/*.json 파일을 자동으로 불러오는 기여 친화적 i18n 로더.
    /// 새 언어는 Locales/&lt;code&gt;.json 파일만 추가하면 코드 수정 없이 인식됩니다.
    /// </summary>
    public static class Loc
    {
        private const string FallbackCode = "en";
        private const string SecondaryFallbackCode = "ko";
        private const string NameKey = "_name";

        private static readonly Dictionary<string, Dictionary<string, string>> Bundles =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        private static readonly List<LocaleInfo> AvailableList = new List<LocaleInfo>();

        public static string CurrentCode { get; private set; } = "ko";
        public static IReadOnlyList<LocaleInfo> AvailableLocales => AvailableList;

        public static void Initialize(string modPath, string preferredCode)
        {
            Bundles.Clear();
            AvailableList.Clear();

            string localesDir = Path.Combine(modPath, "Locales");
            if (Directory.Exists(localesDir))
            {
                string[] files = Directory.GetFiles(localesDir, "*.json", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < files.Length; i++)
                {
                    LoadLocaleFile(files[i]);
                }
            }

            AvailableList.Sort((a, b) =>
            {
                // 기본 제공 언어(ko, en)를 앞쪽에 두고 나머지는 코드순 정렬
                int pa = GetSortPriority(a.Code);
                int pb = GetSortPriority(b.Code);
                if (pa != pb) return pa.CompareTo(pb);
                return string.Compare(a.Code, b.Code, StringComparison.OrdinalIgnoreCase);
            });

            SetLanguage(preferredCode);
        }

        public static bool SetLanguage(string code)
        {
            if (!string.IsNullOrWhiteSpace(code) && Bundles.ContainsKey(code.Trim()))
            {
                CurrentCode = code.Trim();
                return true;
            }

            if (Bundles.ContainsKey(SecondaryFallbackCode))
            {
                CurrentCode = SecondaryFallbackCode;
                return false;
            }

            if (Bundles.ContainsKey(FallbackCode))
            {
                CurrentCode = FallbackCode;
                return false;
            }

            if (AvailableList.Count > 0)
            {
                CurrentCode = AvailableList[0].Code;
            }

            return false;
        }

        public static string T(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return string.Empty;
            }

            if (TryGet(CurrentCode, key, out string value)) return value;
            if (TryGet(FallbackCode, key, out value)) return value;
            if (TryGet(SecondaryFallbackCode, key, out value)) return value;
            return key;
        }

        public static string F(string key, params object[] args)
        {
            string format = T(key);
            try
            {
                return string.Format(CultureInfo.InvariantCulture, format, args);
            }
            catch (FormatException)
            {
                return format;
            }
        }

        private static bool TryGet(string code, string key, out string value)
        {
            value = null;
            if (string.IsNullOrEmpty(code))
            {
                return false;
            }

            return Bundles.TryGetValue(code, out var dict) && dict.TryGetValue(key, out value);
        }

        private static int GetSortPriority(string code)
        {
            if (string.Equals(code, "ko", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(code, "en", StringComparison.OrdinalIgnoreCase)) return 1;
            return 2;
        }

        private static void LoadLocaleFile(string filePath)
        {
            string code = Path.GetFileNameWithoutExtension(filePath);
            if (string.IsNullOrWhiteSpace(code))
            {
                return;
            }

            try
            {
                string json = File.ReadAllText(filePath, Encoding.UTF8);
                var map = ParseFlatJson(json);
                Bundles[code] = map;

                string displayName = map.TryGetValue(NameKey, out string n) && !string.IsNullOrWhiteSpace(n)
                    ? n
                    : code;
                AvailableList.Add(new LocaleInfo(code, displayName));
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[Loc] Failed to load locale '{filePath}': {ex.Message}");
            }
        }

        /// <summary>
        /// 외부 의존성 없이 flat JSON 오브젝트({"key": "value"})를 파싱합니다.
        /// </summary>
        private static Dictionary<string, string> ParseFlatJson(string json)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(json))
            {
                return result;
            }

            int pos = 0;
            int len = json.Length;

            SkipWhitespace(json, ref pos);
            if (pos >= len || json[pos] != '{')
            {
                return result;
            }
            pos++;

            while (pos < len)
            {
                SkipWhitespace(json, ref pos);
                if (pos >= len || json[pos] == '}')
                {
                    break;
                }

                if (json[pos] == ',')
                {
                    pos++;
                    continue;
                }

                if (json[pos] != '"')
                {
                    break;
                }

                string key = ReadJsonString(json, ref pos);
                SkipWhitespace(json, ref pos);
                if (pos >= len || json[pos] != ':')
                {
                    break;
                }
                pos++;

                SkipWhitespace(json, ref pos);
                if (pos >= len || json[pos] != '"')
                {
                    break;
                }

                string value = ReadJsonString(json, ref pos);
                if (!string.IsNullOrEmpty(key))
                {
                    result[key] = value;
                }
            }

            return result;
        }

        private static void SkipWhitespace(string s, ref int pos)
        {
            while (pos < s.Length && char.IsWhiteSpace(s[pos]))
            {
                pos++;
            }
        }

        private static string ReadJsonString(string s, ref int pos)
        {
            var sb = new StringBuilder();
            pos++; // skip opening '"'

            while (pos < s.Length)
            {
                char c = s[pos++];
                if (c == '"')
                {
                    break;
                }

                if (c == '\\' && pos < s.Length)
                {
                    char esc = s[pos++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (pos + 4 <= s.Length &&
                                ushort.TryParse(s.Substring(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code))
                            {
                                sb.Append((char)code);
                                pos += 4;
                            }
                            break;
                        default:
                            sb.Append(esc);
                            break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }

            return sb.ToString();
        }
    }
}
