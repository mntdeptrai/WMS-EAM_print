using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;

namespace WmsNative
{
    public class BankOption
    {
        public string Bin { get; set; }
        public string ShortCode { get; set; }
        public string DisplayName { get; set; }

        public BankOption(string bin, string shortCode, string displayName)
        {
            Bin = bin;
            ShortCode = shortCode;
            DisplayName = displayName;
        }
    }

    public static class VietQrBuilder
    {
        private static readonly List<BankOption> _banks = new List<BankOption>
        {
            new BankOption("970422", "MB", "MB - Ngân hàng Quân Đội (MBBank)"),
            new BankOption("970436", "VCB", "VCB - Vietcombank"),
            new BankOption("970407", "TCB", "TCB - Techcombank"),
            new BankOption("970416", "ACB", "ACB - Ngân hàng Á Châu"),
            new BankOption("970418", "BIDV", "BIDV - Đầu tư và Phát triển VN"),
            new BankOption("970415", "ICB", "ICB - VietinBank"),
            new BankOption("970432", "VPB", "VPB - VPBank"),
            new BankOption("970423", "TPB", "TPB - TPBank"),
            new BankOption("970405", "VBA", "VBA - Agribank"),
            new BankOption("970403", "STB", "STB - Sacombank"),
            new BankOption("970441", "VIB", "VIB - Quốc Tế"),
            new BankOption("970437", "HDB", "HDB - HDBank"),
            new BankOption("970426", "MSB", "MSB - Hàng Hải"),
            new BankOption("970448", "OCB", "OCB - Phương Đông"),
            new BankOption("970440", "SEAB", "SEAB - SeABank"),
            new BankOption("970443", "SHB", "SHB - Sài Gòn Hà Nội"),
            new BankOption("970449", "LPB", "LPB - LPBank"),
            new BankOption("970431", "EIB", "EIB - Eximbank"),
            new BankOption("970428", "NAB", "NAB - Nam A Bank"),
            new BankOption("970454", "VCCB", "VCCB - BVBank (Bản Việt)"),
            new BankOption("970438", "BVB", "BVB - BaoVietBank (Bảo Việt)"),
            new BankOption("970425", "ABB", "ABB - ABBANK (An Bình)"),
            new BankOption("970409", "BAB", "BAB - Bac A Bank"),
            new BankOption("970412", "PVCB", "PVCB - PVcomBank"),
            new BankOption("970419", "NCB", "NCB - Ngân hàng Quốc Dân"),
            new BankOption("970452", "KLB", "KLB - KienlongBank"),
            new BankOption("970430", "PGB", "PGB - PGBank"),
            new BankOption("970429", "SCB", "SCB - Ngân hàng Sài Gòn"),
            new BankOption("970427", "VAB", "VAB - VietABank"),
            new BankOption("970433", "VIETBANK", "VIETBANK - VietBank"),
            new BankOption("970400", "SGICB", "SGICB - SaigonBank"),
            new BankOption("970446", "COOPBANK", "COOPBANK - Co-opBank"),
            new BankOption("970424", "SHBVN", "SHBVN - Shinhan Bank"),
            new BankOption("970457", "WVN", "WVN - Woori Bank"),
            new BankOption("422589", "CIMB", "CIMB - CIMB Việt Nam"),
            new BankOption("970434", "IVB", "IVB - IndovinaBank"),
            new BankOption("970414", "MBV", "MBV - Việt Nam Hiện Đại"),
            new BankOption("970444", "CBB", "CBB - CBBank (VCBNeo)"),
            new BankOption("668888", "KBank", "KBank - Kasikornbank"),
            new BankOption("546034", "CAKE", "CAKE - CAKE by VPBank"),
            new BankOption("546035", "Ubank", "Ubank - Ubank by VPBank"),
            new BankOption("963388", "TIMO", "TIMO - Timo Digital Bank")
        };

        public static List<BankOption> GetSupportedBanks()
        {
            return _banks;
        }

        private static BankOption FindBankByBin(string bin)
        {
            for (int i = 0; i < _banks.Count; i++)
            {
                if (string.Equals(_banks[i].Bin, bin, StringComparison.Ordinal)) return _banks[i];
            }
            return null;
        }

        public static BankOption FindBankOption(string bankCodeOrBin, string bankName)
        {
            string code = NormalizeAscii((bankCodeOrBin ?? "").Trim()).ToUpperInvariant();
            string name = NormalizeAscii((bankName ?? "").Trim()).ToUpperInvariant();

            if (!string.IsNullOrEmpty(name))
            {
                if (name.Contains("BAO VIET") || name.Contains("BAOVIET")) return FindBankByBin("970438");
                if (name.Contains("BAN VIET") || name.Contains("BANVIET") || name.Contains("VIET CAPITAL") || name.Contains("VIETCAPITAL")) return FindBankByBin("970454");
            }

            if (!string.IsNullOrEmpty(code))
            {
                var byBin = FindBankByBin(code);
                if (byBin != null) return byBin;

                for (int i = 0; i < _banks.Count; i++)
                {
                    if (string.Equals(_banks[i].ShortCode, code, StringComparison.OrdinalIgnoreCase))
                    {
                        return _banks[i];
                    }
                }

                string aliasBin = "";
                if (code == "MBB" || code == "MBBANK") aliasBin = "970422";
                else if (code == "VIETCOMBANK" || code == "VCBANK") aliasBin = "970436";
                else if (code == "TECHCOMBANK" || code == "TECHCOM") aliasBin = "970407";
                else if (code == "BID" || code == "BIDVBANK") aliasBin = "970418";
                else if (code == "CTG" || code == "VIETIN" || code == "VIETINBANK") aliasBin = "970415";
                else if (code == "VPBANK") aliasBin = "970432";
                else if (code == "TPBANK") aliasBin = "970423";
                else if (code == "AGR" || code == "AGRI" || code == "AGRIBANK" || code == "VBARD") aliasBin = "970405";
                else if (code == "SACOMBANK" || code == "SACOM") aliasBin = "970403";
                else if (code == "HDBANK") aliasBin = "970437";
                else if (code == "SEABANK") aliasBin = "970440";
                else if (code == "EXIMBANK") aliasBin = "970431";
                else if (code == "NAMABANK") aliasBin = "970428";
                else if (code == "ABBANK") aliasBin = "970425";
                else if (code == "BACABANK") aliasBin = "970409";
                else if (code == "KIENLONGBANK") aliasBin = "970452";
                else if (code == "VIETABANK") aliasBin = "970427";
                else if (code == "SHINHAN" || code == "SHINHANBANK") aliasBin = "970424";
                else if (code == "WOORI" || code == "WOORIBANK" || code == "WOO") aliasBin = "970457";
                else if (code == "PVCOMBANK" || code == "PVB") aliasBin = "970412";
                else if (code == "LIENVIETPOSTBANK" || code == "LVPB") aliasBin = "970449";
                else if (code == "BVBANK") aliasBin = "970454";
                else if (code == "BAOVIETBANK") aliasBin = "970438";
                else if (code == "SAIGONBANK" || code == "SGB") aliasBin = "970400";
                else if (code == "VTB" || code == "VIETTINBANK") aliasBin = "970415";
                else if (code == "MARITIME" || code == "MARITIMEBANK") aliasBin = "970426";
                else if (code == "CAKEBYVPBANK") aliasBin = "546034";
                else if (code == "UBANKBYVPBANK") aliasBin = "546035";
                if (!string.IsNullOrEmpty(aliasBin)) return FindBankByBin(aliasBin);
            }

            if (!string.IsNullOrEmpty(name))
            {
                if (name.Contains("SAIGONBANK") || name.Contains("SAIGON BANK") || name.Contains("SAI GON CONG THUONG")) return FindBankByBin("970400");
                if (name.Contains("VIETCOMBANK") || name.Contains("NGOAI THUONG")) return FindBankByBin("970436");
                if (name.Contains("VIETINBANK") || name.Contains("VIETTINBANK") || name.Contains("CONG THUONG")) return FindBankByBin("970415");
                if (name.Contains("BIDV") || name.Contains("DAU TU VA PHAT TRIEN")) return FindBankByBin("970418");
                if (name.Contains("AGRIBANK") || name.Contains("NONG NGHIEP")) return FindBankByBin("970405");
                if (name.Contains("CAKE")) return FindBankByBin("546034");
                if (name.Contains("UBANK")) return FindBankByBin("546035");
                if (name.Contains("TIMO")) return FindBankByBin("963388");
                if (name.Contains("VPBANK") || (!name.Contains("THINH VUONG VA PHAT TRIEN") && name.Contains("VIET NAM THINH VUONG"))) return FindBankByBin("970432");
                if (name.Contains("TECHCOMBANK") || name.Contains("KY THUONG")) return FindBankByBin("970407");
                if (name.Contains("MBBANK") || name.Contains("MB BANK") || name.Contains("QUAN DOI")) return FindBankByBin("970422");
                if (name.Contains("ACB") || name.Contains("A CHAU")) return FindBankByBin("970416");
                if (name.Contains("TPBANK") || name.Contains("TIEN PHONG")) return FindBankByBin("970423");
                if (name.Contains("SACOMBANK") || name.Contains("SAI GON THUONG TIN") || name.Contains("SAI GON TAI LOC")) return FindBankByBin("970403");
                if (name.Contains("VIB") || name.Contains("QUOC TE")) return FindBankByBin("970441");
                if (name.Contains("HDBANK") || name.Contains("PHAT TRIEN THANH PHO HO CHI MINH")) return FindBankByBin("970437");
                if (name.Contains("MSB") || name.Contains("HANG HAI")) return FindBankByBin("970426");
                if (name.Contains("OCB") || name.Contains("PHUONG DONG")) return FindBankByBin("970448");
                if (name.Contains("SEABANK") || name.Contains("DONG NAM A")) return FindBankByBin("970440");
                if (name.Contains("SHB") || name.Contains("SAI GON - HA NOI") || name.Contains("SAI GON HA NOI")) return FindBankByBin("970443");
                if (name.Contains("LPBANK") || name.Contains("LOC PHAT") || name.Contains("LIEN VIET")) return FindBankByBin("970449");
                if (name.Contains("EXIMBANK") || name.Contains("XUAT NHAP KHAU")) return FindBankByBin("970431");
                if (name.Contains("NAM A")) return FindBankByBin("970428");
                if (name.Contains("AN BINH") || name.Contains("ABBANK")) return FindBankByBin("970425");
                if (name.Contains("BAC A")) return FindBankByBin("970409");
                if (name.Contains("PVCOMBANK") || name.Contains("DAI CHUNG")) return FindBankByBin("970412");
                if (name.Contains("KIEN LONG") || name.Contains("KIENLONG")) return FindBankByBin("970452");
                if (name.Contains("PGBANK") || name.Contains("PETROLIMEX") || name.Contains("THINH VUONG VA PHAT TRIEN")) return FindBankByBin("970430");
                if (name.Contains("NCB") || name.Contains("QUOC DAN")) return FindBankByBin("970419");
                if (name.Contains("VIET A") || name.Contains("VIETABANK")) return FindBankByBin("970427");
                if (name.Contains("VIETBANK") || name.Contains("THUONG TIN")) return FindBankByBin("970433");
                if (name.Contains("SHINHAN")) return FindBankByBin("970424");
                if (name.Contains("WOORI")) return FindBankByBin("970457");
                if (name.Contains("CIMB")) return FindBankByBin("422589");
                if (name.Contains("INDOVINA")) return FindBankByBin("970434");
                if (name.Contains("COOP") || name.Contains("CO-OP") || name.Contains("HOP TAC XA")) return FindBankByBin("970446");
                if (name.Contains("KASIKORN") || name.Contains("KBANK")) return FindBankByBin("668888");
                if (name.Contains("OCEAN") || name.Contains("MBV") || name.Contains("HIEN DAI")) return FindBankByBin("970414");
                if (name.Contains("SAI GON") || name.Contains("SCB")) return FindBankByBin("970429");
                if (name.Contains("BVBANK")) return FindBankByBin("970454");
            }

            return null;
        }

        public static string NormalizeAscii(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            string replaced = input.Replace('Đ', 'D').Replace('đ', 'd');
            string formD = replaced.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(formD.Length);
            for (int i = 0; i < formD.Length; i++)
            {
                char ch = formD[i];
                UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(ch);
                if (cat == UnicodeCategory.NonSpacingMark) continue;
                if (ch >= 32 && ch <= 126)
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        private static string Tlv(string tag, string value)
        {
            if (value == null) value = "";
            return tag + value.Length.ToString("00", CultureInfo.InvariantCulture) + value;
        }

        public static string ComputeCrc16Ccitt(string text)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(text);
            int crc = 0xFFFF;
            for (int i = 0; i < bytes.Length; i++)
            {
                crc ^= (bytes[i] << 8);
                for (int bit = 0; bit < 8; bit++)
                {
                    if ((crc & 0x8000) != 0)
                    {
                        crc = ((crc << 1) ^ 0x1021) & 0xFFFF;
                    }
                    else
                    {
                        crc = (crc << 1) & 0xFFFF;
                    }
                }
            }
            return crc.ToString("X4", CultureInfo.InvariantCulture);
        }

        public static string BuildPayload(string bankBin, string accountNumber, decimal amount, string purpose)
        {
            string cleanBin = (bankBin ?? "").Trim();
            string cleanAcc = (accountNumber ?? "").Trim();
            if (string.IsNullOrEmpty(cleanBin) || string.IsNullOrEmpty(cleanAcc)) return "";

            string beneficiary = Tlv("00", cleanBin) + Tlv("01", cleanAcc);
            string merchantInfo = Tlv("00", "A000000727") + Tlv("01", beneficiary) + Tlv("02", "QRIBFTTA");

            long vndAmount = (long)Math.Round(amount, 0, MidpointRounding.AwayFromZero);
            string initMethod = vndAmount > 0 ? "12" : "11";

            var sb = new StringBuilder();
            sb.Append(Tlv("00", "01"));
            sb.Append(Tlv("01", initMethod));
            sb.Append(Tlv("38", merchantInfo));
            sb.Append(Tlv("53", "704"));
            if (vndAmount > 0)
            {
                sb.Append(Tlv("54", vndAmount.ToString(CultureInfo.InvariantCulture)));
            }
            sb.Append(Tlv("58", "VN"));

            string cleanPurpose = NormalizeAscii(purpose).Trim();
            if (cleanPurpose.Length > 25) cleanPurpose = cleanPurpose.Substring(0, 25).Trim();
            if (!string.IsNullOrEmpty(cleanPurpose))
            {
                sb.Append(Tlv("62", Tlv("08", cleanPurpose)));
            }

            sb.Append("6304");
            string crc = ComputeCrc16Ccitt(sb.ToString());
            sb.Append(crc);
            return sb.ToString();
        }

        public static Bitmap RenderVietQr(string bankBin, string accountNumber, decimal amount, string purpose, int pixelSize)
        {
            string payload = BuildPayload(bankBin, accountNumber, amount, purpose);
            if (string.IsNullOrEmpty(payload)) return null;
            return QrCodeRenderer.RenderQrBitmap(payload, pixelSize);
        }
    }

    public static class QrCodeRenderer
    {
        private static readonly int[] DataCapacityM = { 0, 14, 26, 42, 62, 84, 106, 122, 152, 180, 213 };
        private static readonly int[] TotalDataCodewordsM = { 0, 16, 28, 44, 64, 86, 108, 124, 154, 182, 216 };
        private static readonly int[] EccCodewordsPerBlockM = { 0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };
        private static readonly int[] NumBlocksGroup1M = { 0, 1, 1, 1, 2, 2, 4, 4, 2, 3, 4 };
        private static readonly int[] NumBlocksGroup2M = { 0, 0, 0, 0, 0, 0, 0, 0, 2, 2, 1 };

        private static readonly int[][] AlignCoords =
        {
            new int[0],
            new int[0],
            new[] { 6, 18 },
            new[] { 6, 22 },
            new[] { 6, 26 },
            new[] { 6, 30 },
            new[] { 6, 34 },
            new[] { 6, 22, 38 },
            new[] { 6, 24, 42 },
            new[] { 6, 26, 46 },
            new[] { 6, 28, 50 }
        };

        private static readonly int[] FormatBitsM =
        {
            0x5412, 0x5125, 0x5E7C, 0x5B4B, 0x45F9, 0x40CE, 0x4F97, 0x4AA0
        };

        private static readonly int[] VersionBits =
        {
            0, 0, 0, 0, 0, 0, 0, 0x07C94, 0x085BC, 0x09A99, 0x0A4D3
        };

        public static bool[,] EncodeMatrix(string text)
        {
            byte[] raw = Encoding.UTF8.GetBytes(text ?? "");
            int version = -1;
            for (int v = 1; v <= 10; v++)
            {
                if (raw.Length <= DataCapacityM[v])
                {
                    version = v;
                    break;
                }
            }
            if (version < 0) return null;

            int totalDataCw = TotalDataCodewordsM[version];
            var bitBuf = new List<int>(totalDataCw * 8);
            AppendBits(bitBuf, 4, 4);
            AppendBits(bitBuf, raw.Length, version >= 10 ? 16 : 8);
            for (int i = 0; i < raw.Length; i++)
            {
                AppendBits(bitBuf, raw[i], 8);
            }
            int capBits = totalDataCw * 8;
            int termLen = Math.Min(4, capBits - bitBuf.Count);
            AppendBits(bitBuf, 0, termLen);
            while (bitBuf.Count % 8 != 0)
            {
                bitBuf.Add(0);
            }
            int padIdx = 0;
            while (bitBuf.Count < capBits)
            {
                AppendBits(bitBuf, (padIdx % 2 == 0) ? 0xEC : 0x11, 8);
                padIdx++;
            }

            byte[] dataCw = new byte[totalDataCw];
            for (int i = 0; i < totalDataCw; i++)
            {
                int val = 0;
                for (int b = 0; b < 8; b++)
                {
                    val = (val << 1) | bitBuf[i * 8 + b];
                }
                dataCw[i] = (byte)val;
            }

            byte[] finalCodewords = BuildInterleavedCodewords(version, dataCw);
            int size = version * 4 + 17;
            bool[,] modules = new bool[size, size];
            bool[,] isFunction = new bool[size, size];

            DrawFunctionPatterns(version, size, modules, isFunction);
            DrawCodewords(size, modules, isFunction, finalCodewords);

            int bestMask = 0;
            int bestPenalty = int.MaxValue;
            for (int mask = 0; mask < 8; mask++)
            {
                ApplyMask(size, modules, isFunction, mask);
                DrawFormatBits(size, modules, isFunction, mask);
                int penalty = ComputePenalty(size, modules);
                if (penalty < bestPenalty)
                {
                    bestPenalty = penalty;
                    bestMask = mask;
                }
                ApplyMask(size, modules, isFunction, mask);
            }

            ApplyMask(size, modules, isFunction, bestMask);
            DrawFormatBits(size, modules, isFunction, bestMask);
            return modules;
        }

        public static Bitmap RenderQrBitmap(string text, int pixelSize)
        {
            bool[,] matrix = EncodeMatrix(text);
            if (matrix == null) return null;
            int count = matrix.GetLength(0);
            int quiet = 4;
            int totalModules = count + quiet * 2;
            int scale = Math.Max(2, pixelSize / totalModules);
            int imgSize = totalModules * scale;

            var bmp = new Bitmap(imgSize, imgSize, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                using (var darkBrush = new SolidBrush(Color.FromArgb(17, 24, 39)))
                {
                    for (int y = 0; y < count; y++)
                    {
                        for (int x = 0; x < count; x++)
                        {
                            if (matrix[y, x])
                            {
                                g.FillRectangle(darkBrush, (x + quiet) * scale, (y + quiet) * scale, scale, scale);
                            }
                        }
                    }
                }
            }
            return bmp;
        }

        private static void AppendBits(List<int> buf, int val, int len)
        {
            for (int i = len - 1; i >= 0; i--)
            {
                buf.Add((val >> i) & 1);
            }
        }

        private static byte[] BuildInterleavedCodewords(int version, byte[] data)
        {
            int g1 = NumBlocksGroup1M[version];
            int g2 = NumBlocksGroup2M[version];
            int totalBlocks = g1 + g2;
            int eccLen = EccCodewordsPerBlockM[version];
            int shortDataLen = TotalDataCodewordsM[version] / totalBlocks;

            byte[] rsDiv = ComputeRsDivisor(eccLen);
            var dataBlocks = new List<byte[]>(totalBlocks);
            var eccBlocks = new List<byte[]>(totalBlocks);

            int offset = 0;
            for (int i = 0; i < totalBlocks; i++)
            {
                int blockLen = shortDataLen + (i >= g1 ? 1 : 0);
                byte[] block = new byte[blockLen];
                Array.Copy(data, offset, block, 0, blockLen);
                offset += blockLen;
                dataBlocks.Add(block);
                eccBlocks.Add(ComputeRsRemainder(block, rsDiv));
            }

            var result = new List<byte>(data.Length + totalBlocks * eccLen);
            int maxDataLen = shortDataLen + (g2 > 0 ? 1 : 0);
            for (int col = 0; col < maxDataLen; col++)
            {
                for (int b = 0; b < totalBlocks; b++)
                {
                    if (col < dataBlocks[b].Length)
                    {
                        result.Add(dataBlocks[b][col]);
                    }
                }
            }
            for (int col = 0; col < eccLen; col++)
            {
                for (int b = 0; b < totalBlocks; b++)
                {
                    result.Add(eccBlocks[b][col]);
                }
            }
            return result.ToArray();
        }

        private static byte[] ComputeRsDivisor(int degree)
        {
            byte[] result = new byte[degree];
            result[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    result[j] = MultiplyGf(result[j], (byte)root);
                    if (j + 1 < degree)
                    {
                        result[j] ^= result[j + 1];
                    }
                }
                root = MultiplyGf((byte)root, 0x02);
            }
            return result;
        }

        private static byte[] ComputeRsRemainder(byte[] data, byte[] divisor)
        {
            int degree = divisor.Length;
            byte[] result = new byte[degree];
            for (int i = 0; i < data.Length; i++)
            {
                byte factor = (byte)(data[i] ^ result[0]);
                Array.Copy(result, 1, result, 0, degree - 1);
                result[degree - 1] = 0;
                for (int j = 0; j < degree; j++)
                {
                    result[j] ^= MultiplyGf(divisor[j], factor);
                }
            }
            return result;
        }

        private static byte MultiplyGf(byte x, byte y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return (byte)z;
        }

        private static void DrawFunctionPatterns(int version, int size, bool[,] modules, bool[,] isFunction)
        {
            for (int i = 0; i < size; i++)
            {
                SetFunctionModule(modules, isFunction, 6, i, i % 2 == 0);
                SetFunctionModule(modules, isFunction, i, 6, i % 2 == 0);
            }

            DrawFinderPattern(size, modules, isFunction, 3, 3);
            DrawFinderPattern(size, modules, isFunction, size - 4, 3);
            DrawFinderPattern(size, modules, isFunction, 3, size - 4);

            int[] align = AlignCoords[version];
            for (int i = 0; i < align.Length; i++)
            {
                for (int j = 0; j < align.Length; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == align.Length - 1) || (i == align.Length - 1 && j == 0))
                    {
                        continue;
                    }
                    DrawAlignmentPattern(modules, isFunction, align[i], align[j]);
                }
            }

            DrawFormatBits(size, modules, isFunction, 0);

            if (version >= 7)
            {
                int rem = VersionBits[version];
                for (int i = 0; i < 18; i++)
                {
                    bool bit = ((rem >> i) & 1) != 0;
                    int a = size - 11 + (i % 3);
                    int b = i / 3;
                    SetFunctionModule(modules, isFunction, a, b, bit);
                    SetFunctionModule(modules, isFunction, b, a, bit);
                }
            }
        }

        private static void DrawFinderPattern(int size, bool[,] modules, bool[,] isFunction, int x, int y)
        {
            for (int dy = -4; dy <= 4; dy++)
            {
                for (int dx = -4; dx <= 4; dx++)
                {
                    int xx = x + dx;
                    int yy = y + dy;
                    if (xx >= 0 && xx < size && yy >= 0 && yy < size)
                    {
                        int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                        SetFunctionModule(modules, isFunction, xx, yy, dist != 2 && dist != 4);
                    }
                }
            }
        }

        private static void DrawAlignmentPattern(bool[,] modules, bool[,] isFunction, int x, int y)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    SetFunctionModule(modules, isFunction, x + dx, y + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                }
            }
        }

        private static void DrawFormatBits(int size, bool[,] modules, bool[,] isFunction, int mask)
        {
            int bits = FormatBitsM[mask];
            for (int i = 0; i <= 5; i++)
            {
                SetFunctionModule(modules, isFunction, 8, i, ((bits >> i) & 1) != 0);
            }
            SetFunctionModule(modules, isFunction, 8, 7, ((bits >> 6) & 1) != 0);
            SetFunctionModule(modules, isFunction, 8, 8, ((bits >> 7) & 1) != 0);
            SetFunctionModule(modules, isFunction, 7, 8, ((bits >> 8) & 1) != 0);
            for (int i = 9; i < 15; i++)
            {
                SetFunctionModule(modules, isFunction, 14 - i, 8, ((bits >> i) & 1) != 0);
            }

            for (int i = 0; i < 8; i++)
            {
                SetFunctionModule(modules, isFunction, size - 1 - i, 8, ((bits >> i) & 1) != 0);
            }
            for (int i = 8; i < 15; i++)
            {
                SetFunctionModule(modules, isFunction, 8, size - 15 + i, ((bits >> i) & 1) != 0);
            }
            SetFunctionModule(modules, isFunction, 8, size - 8, true);
        }

        private static void SetFunctionModule(bool[,] modules, bool[,] isFunction, int x, int y, bool isDark)
        {
            modules[y, x] = isDark;
            isFunction[y, x] = true;
        }

        private static void DrawCodewords(int size, bool[,] modules, bool[,] isFunction, byte[] data)
        {
            int bitIdx = 0;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? (size - 1 - vert) : vert;
                        if (!isFunction[y, x] && bitIdx < data.Length * 8)
                        {
                            modules[y, x] = ((data[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
                            bitIdx++;
                        }
                    }
                }
            }
        }

        private static void ApplyMask(int size, bool[,] modules, bool[,] isFunction, int mask)
        {
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (isFunction[y, x]) continue;
                    bool invert;
                    switch (mask)
                    {
                        case 0: invert = (x + y) % 2 == 0; break;
                        case 1: invert = y % 2 == 0; break;
                        case 2: invert = x % 3 == 0; break;
                        case 3: invert = (x + y) % 3 == 0; break;
                        case 4: invert = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: invert = x * y % 2 + x * y % 3 == 0; break;
                        case 6: invert = (x * y % 2 + x * y % 3) % 2 == 0; break;
                        default: invert = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                    }
                    if (invert) modules[y, x] = !modules[y, x];
                }
            }
        }

        private static int ComputePenalty(int size, bool[,] modules)
        {
            int penalty = 0;
            for (int y = 0; y < size; y++)
            {
                bool runColor = false;
                int runX = 0;
                for (int x = 0; x < size; x++)
                {
                    if (modules[y, x] == runColor)
                    {
                        runX++;
                        if (runX == 5) penalty += 3;
                        else if (runX > 5) penalty++;
                    }
                    else
                    {
                        runColor = modules[y, x];
                        runX = 1;
                    }
                }
            }
            for (int x = 0; x < size; x++)
            {
                bool runColor = false;
                int runY = 0;
                for (int y = 0; y < size; y++)
                {
                    if (modules[y, x] == runColor)
                    {
                        runY++;
                        if (runY == 5) penalty += 3;
                        else if (runY > 5) penalty++;
                    }
                    else
                    {
                        runColor = modules[y, x];
                        runY = 1;
                    }
                }
            }
            for (int y = 0; y < size - 1; y++)
            {
                for (int x = 0; x < size - 1; x++)
                {
                    bool color = modules[y, x];
                    if (color == modules[y, x + 1] && color == modules[y + 1, x] && color == modules[y + 1, x + 1])
                    {
                        penalty += 3;
                    }
                }
            }
            return penalty;
        }
    }
}

