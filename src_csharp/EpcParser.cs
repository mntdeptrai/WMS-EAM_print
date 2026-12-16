using System;
using System.Collections.Generic;
using System.Text;

namespace WmsNative
{
    public static class EpcParser
    {
        public static string SanitizeChar(char c)
        {
            if ((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F'))
            {
                return c.ToString();
            }
            if (c >= 'a' && c <= 'f')
            {
                return ((char)(c - 32)).ToString();
            }

            switch (c)
            {
                case 'Â': case 'â':
                case 'Ă': case 'ă':
                case 'À': case 'à':
                case 'Á': case 'á':
                case 'Ả': case 'ả':
                case 'Ã': case 'ã':
                case 'Ạ': case 'ạ':
                    return "A";

                case 'Ç': case 'ç':
                    return "C";

                case 'Đ': case 'đ':
                    return "D";

                case 'Ê': case 'ê':
                case 'È': case 'è':
                case 'É': case 'é':
                case 'Ẻ': case 'ẻ':
                case 'Ẽ': case 'ẽ':
                case 'Ẹ': case 'ẹ':
                    return "E";

                case 'Ô': case 'ô':
                case 'Ơ': case 'ơ':
                case 'Ò': case 'ò':
                case 'Ó': case 'ó':
                case 'Ỏ': case 'ỏ':
                case 'Õ': case 'õ':
                case 'Ọ': case 'ọ':
                case 'Q': case 'q':
                    return "0";

                case ' ':
                case '\t':
                case '\r':
                case '\n':
                case ',':
                case ';':
                case '|':
                case '/':
                case ':':
                case '-':
                    return " ";

                default:
                    return "";
            }
        }

        public static string CleanHexStream(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            var sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                sb.Append(SanitizeChar(input[i]));
            }
            return sb.ToString();
        }

        private static bool IsHexChar(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f');
        }

        private static string CollapseSpacedHex(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            var lines = raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var outSb = new StringBuilder(raw.Length);
            for (int l = 0; l < lines.Length; l++)
            {
                string line = lines[l].Trim();
                var parts = line.Split(new[] { ' ', '\t', '-', ':' }, StringSplitOptions.RemoveEmptyEntries);
                bool allShortHex = parts.Length >= 4;
                if (allShortHex)
                {
                    for (int p = 0; p < parts.Length; p++)
                    {
                        if (parts[p].Length != 2 && parts[p].Length != 4)
                        {
                            allShortHex = false;
                            break;
                        }
                        for (int k = 0; k < parts[p].Length; k++)
                        {
                            if (!IsHexChar(parts[p][k]))
                            {
                                allShortHex = false;
                                break;
                            }
                        }
                        if (!allShortHex) break;
                    }
                }

                if (allShortHex)
                {
                    for (int p = 0; p < parts.Length; p++)
                    {
                        outSb.Append(parts[p]);
                    }
                    outSb.Append(' ');
                }
                else
                {
                    outSb.Append(line);
                    outSb.Append(' ');
                }
            }
            return outSb.ToString();
        }

        private static bool IsNonHexBarcode(string raw)
        {
            if (raw.IndexOf("E280", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if ((c >= 'G' && c <= 'P') || (c >= 'R' && c <= 'Z') ||
                    (c >= 'g' && c <= 'p') || (c >= 'r' && c <= 'z'))
                {
                    return true;
                }
            }
            return false;
        }

        public static List<string> ExtractEpcs(string raw)
        {
            var results = new List<string>();
            if (string.IsNullOrEmpty(raw)) return results;
            if (IsNonHexBarcode(raw)) return results;

            var normalized = CollapseSpacedHex(raw);
            var cleaned = CleanHexStream(normalized);
            var tokens = cleaned.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            for (int t = 0; t < tokens.Length; t++)
            {
                var token = tokens[t].Trim().ToUpperInvariant();
                if (token.Length == 0) continue;

                if (token.Length == 24 || token.Length == 32)
                {
                    if (!results.Contains(token)) results.Add(token);
                }
                else if (token.Length > 24)
                {
                    int e2Idx = token.IndexOf("E280", StringComparison.Ordinal);
                    if (e2Idx >= 0)
                    {
                        while (e2Idx >= 0 && e2Idx < token.Length)
                        {
                            int nextIdx = token.IndexOf("E280", e2Idx + 4, StringComparison.Ordinal);
                            int segLen = nextIdx > e2Idx ? Math.Min(24, nextIdx - e2Idx) : Math.Min(24, token.Length - e2Idx);
                            if (segLen >= 12)
                            {
                                var chunk = token.Substring(e2Idx, segLen);
                                if (!results.Contains(chunk)) results.Add(chunk);
                            }
                            if (nextIdx > e2Idx)
                            {
                                e2Idx = nextIdx;
                            }
                            else
                            {
                                break;
                            }
                        }
                    }
                    else if (token.Length % 24 == 0)
                    {
                        for (int i = 0; i < token.Length; i += 24)
                        {
                            var chunk = token.Substring(i, 24);
                            if (!results.Contains(chunk)) results.Add(chunk);
                        }
                    }
                    else if (token.Length % 32 == 0)
                    {
                        for (int i = 0; i < token.Length; i += 32)
                        {
                            var chunk = token.Substring(i, 32);
                            if (!results.Contains(chunk)) results.Add(chunk);
                        }
                    }
                    else
                    {
                        int pos = 0;
                        while (pos + 24 <= token.Length)
                        {
                            var chunk = token.Substring(pos, 24);
                            if (!results.Contains(chunk)) results.Add(chunk);
                            pos += 24;
                        }
                        if (pos < token.Length)
                        {
                            var remainder = token.Substring(pos);
                            if (remainder.Length >= 8 && !results.Contains(remainder))
                            {
                                results.Add(remainder);
                            }
                        }
                    }
                }
                else if (token.Length >= 4)
                {
                    if (!results.Contains(token)) results.Add(token);
                }
            }

            return results;
        }

        public static List<string> ExtractFromBytes(byte[] buffer, int count)
        {
            var results = new List<string>();
            if (buffer == null || count <= 0) return results;

            bool startsWithBinaryFrame = (buffer[0] == 0xBB || buffer[0] == 0xE2 || buffer[0] == 0xCF || buffer[0] == 0xA0);
            int asciiCompatible = 0;
            int printableCount = 0;
            for (int i = 0; i < count; i++)
            {
                byte b = buffer[i];
                if (b >= 0x20 && b <= 0x7E)
                {
                    asciiCompatible++;
                    printableCount++;
                }
                else if (b == 0x0D || b == 0x0A || b == 0x09 || b == 0x00 || b == 0x02 || b == 0x03)
                {
                    asciiCompatible++;
                }
            }

            if (!startsWithBinaryFrame && asciiCompatible == count && printableCount >= 4)
            {
                var sbAscii = new StringBuilder(count);
                for (int i = 0; i < count; i++)
                {
                    byte b = buffer[i];
                    if (b == 0x00 || b == 0x02 || b == 0x03)
                    {
                        sbAscii.Append('\n');
                    }
                    else
                    {
                        sbAscii.Append((char)b);
                    }
                }
                string ascii = sbAscii.ToString();
                var textTags = ExtractEpcs(ascii);
                for (int i = 0; i < textTags.Count; i++)
                {
                    if (!results.Contains(textTags[i])) results.Add(textTags[i]);
                }
                if (results.Count > 0) return results;

                var rawLines = ascii.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < rawLines.Length; i++)
                {
                    string cleanLine = rawLines[i].Trim();
                    if (cleanLine.Length >= 4 && !results.Contains(cleanLine))
                    {
                        results.Add(cleanLine);
                    }
                }
                if (results.Count > 0) return results;
            }

            for (int i = 0; i < count; i++)
            {
                if (buffer[i] == 0xBB && i + 7 < count)
                {
                    int plLen = (buffer[i + 3] << 8) | buffer[i + 4];
                    int frameEnd = i + 5 + plLen + 1;
                    if (plLen >= 4 && frameEnd < count && buffer[frameEnd] == 0x7E)
                    {
                        if (buffer[i + 1] == 0x01 && plLen <= 2)
                        {
                            i = frameEnd;
                            continue;
                        }
                        int epcStart = i + 5;
                        int epcLen = plLen;
                        if (buffer[i + 2] == 0x22 && plLen >= 5)
                        {
                            epcStart = i + 8;
                            epcLen = plLen - 5;
                        }
                        if (epcLen >= 4 && epcStart + epcLen <= count)
                        {
                            var sb = new StringBuilder(epcLen * 2);
                            for (int j = 0; j < epcLen; j++)
                            {
                                sb.Append(buffer[epcStart + j].ToString("X2"));
                            }
                            var tag = sb.ToString();
                            if (!results.Contains(tag)) results.Add(tag);
                            i = frameEnd;
                            continue;
                        }
                    }
                }
            }

            for (int i = 0; i <= count - 14; i++)
            {
                if ((buffer[i] == 0x30 || buffer[i] == 0x34) && buffer[i + 1] == 0x00 && buffer[i + 2] != 0x00)
                {
                    var hex = new StringBuilder(24);
                    for (int j = 0; j < 12; j++)
                    {
                        hex.Append(buffer[i + 2 + j].ToString("X2"));
                    }
                    var candidate = hex.ToString();
                    if (!results.Contains(candidate))
                    {
                        results.Add(candidate);
                    }
                    i += 13;
                }
            }

            if (results.Count == 0 && count >= 18 && buffer[0] == count - 1)
            {
                for (int i = 4; i <= count - 15; i++)
                {
                    if (buffer[i] == 0x0C)
                    {
                        var hex = new StringBuilder(24);
                        for (int j = 0; j < 12; j++)
                        {
                            hex.Append(buffer[i + 1 + j].ToString("X2"));
                        }
                        var candidate = hex.ToString();
                        if (!results.Contains(candidate))
                        {
                            results.Add(candidate);
                        }
                        break;
                    }
                }
            }

            for (int i = 0; i <= count - 12; i++)
            {
                if (buffer[i] == 0xE2 || (buffer[i] == 0x54 && buffer[i + 1] == 0x55))
                {
                    var hex = new StringBuilder(24);
                    for (int j = 0; j < 12; j++)
                    {
                        hex.Append(buffer[i + j].ToString("X2"));
                    }
                    var candidate = hex.ToString();
                    if (!results.Contains(candidate))
                    {
                        results.Add(candidate);
                    }
                    i += 11;
                }
            }

            if (results.Count == 0 && count >= 4 && count <= 64)
            {
                var rawHex = new StringBuilder(count * 2);
                for (int i = 0; i < count; i++)
                {
                    rawHex.Append(buffer[i].ToString("X2"));
                }
                var fallback = rawHex.ToString();
                if (!results.Contains(fallback)) results.Add(fallback);
            }

            return results;
        }
    }
}
