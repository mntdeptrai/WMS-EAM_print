using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace WmsNative
{
    public static class ExcelImporter
    {
        public static List<Dictionary<string, object>> LoadFromFile(string filePath)
        {
            return MapRowsToItems(ReadRawRows(filePath));
        }

        public static List<Dictionary<string, object>> LoadPoFromFile(string filePath, out string poCode, out string supplierName)
        {
            poCode = "";
            supplierName = "";
            var rows = ReadRawRows(filePath);
            var items = new List<Dictionary<string, object>>();
            if (rows.Count == 0) return items;

            int poCol = -1;
            int skuCol = -1;
            int nameCol = -1;
            int qtyCol = -1;
            int epcCol = -1;
            int supplierCol = -1;
            int startRow = 0;

            var header = rows[0];
            bool hasHeader = false;
            for (int i = 0; i < header.Count; i++)
            {
                var h = CleanHeader(header[i]);
                if (string.IsNullOrEmpty(h)) continue;
                if (h == "po" || h.Contains("mapo") || h.Contains("madon") || h.Contains("orderno") || h.Contains("pono") || h.Contains("sophieu"))
                {
                    poCol = i;
                    hasHeader = true;
                }
                else if (IsSkuHeader(h) || h.Contains("barcode") || h.Contains("mavach") || h.Contains("itemcode") || h.Contains("productcode"))
                {
                    skuCol = i;
                    hasHeader = true;
                }
                else if (IsNameHeader(h) || h.Contains("tenhang") || h.Contains("productname"))
                {
                    nameCol = i;
                    hasHeader = true;
                }
                else if (h == "sl" || h == "qty" || h.Contains("soluong") || h.Contains("quantity") || h.Contains("required"))
                {
                    qtyCol = i;
                    hasHeader = true;
                }
                else if (h == "epc" || h.Contains("rfid") || h.Contains("maepc") || h == "serial" || h.Contains("serialnumber"))
                {
                    epcCol = i;
                    hasHeader = true;
                }
                else if (h.Contains("ncc") || h.Contains("nhacungcap") || h.Contains("supplier") || h.Contains("vendor"))
                {
                    supplierCol = i;
                    hasHeader = true;
                }
            }

            if (hasHeader) startRow = 1;
            if (skuCol < 0) skuCol = 0;
            if (nameCol < 0 && header.Count > 1 && qtyCol != 1) nameCol = 1;
            if (qtyCol < 0 && header.Count > 2) qtyCol = 2;

            var merged = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            for (int r = startRow; r < rows.Count; r++)
            {
                var row = rows[r];
                if (poCol >= 0 && string.IsNullOrEmpty(poCode))
                {
                    string pv = GetCell(row, poCol).Trim();
                    if (!string.IsNullOrEmpty(pv)) poCode = pv.ToUpperInvariant();
                }
                if (supplierCol >= 0 && string.IsNullOrEmpty(supplierName))
                {
                    string sv = GetCell(row, supplierCol).Trim();
                    if (!string.IsNullOrEmpty(sv)) supplierName = sv;
                }
                string sku = GetCell(row, skuCol).Trim();
                if (string.IsNullOrEmpty(sku)) continue;
                string name = nameCol >= 0 ? GetCell(row, nameCol).Trim() : "";
                string epc = epcCol >= 0 ? GetCell(row, epcCol).Replace(" ", "").Trim().ToUpperInvariant() : "";
                int qty = 1;
                if (qtyCol >= 0)
                {
                    string qRaw = GetCell(row, qtyCol).Trim().Replace(",", "").Replace(".", "");
                    int parsed;
                    if (int.TryParse(qRaw, out parsed) && parsed > 0) qty = parsed;
                }

                Dictionary<string, object> entry;
                if (!merged.TryGetValue(sku, out entry))
                {
                    order.Add(sku);
                    var epcList = new List<string>();
                    if (!string.IsNullOrEmpty(epc)) epcList.Add(epc);
                    entry = new Dictionary<string, object>
                    {
                        { "sku", sku },
                        { "name", name },
                        { "required_qty", qty },
                        { "expected_epcs", epcList }
                    };
                    merged[sku] = entry;
                }
                else
                {
                    entry["required_qty"] = ((int)entry["required_qty"]) + qty;
                    if (string.IsNullOrEmpty((string)entry["name"]) && !string.IsNullOrEmpty(name)) entry["name"] = name;
                    if (!string.IsNullOrEmpty(epc))
                    {
                        var epcList = (List<string>)entry["expected_epcs"];
                        if (!epcList.Contains(epc)) epcList.Add(epc);
                    }
                }
            }

            for (int i = 0; i < order.Count; i++) items.Add(merged[order[i]]);
            return items;
        }

        private static List<List<string>> ReadRawRows(string filePath)
        {
            var ext = Path.GetExtension(filePath ?? "").ToLower();
            if (ext == ".csv") return LoadCsvRawRows(filePath);
            if (ext == ".xlsx") return LoadXlsxRawRows(filePath);
            throw new NotSupportedException("Định dạng tệp không được hỗ trợ: " + ext);
        }

        public static void CreateSampleTemplate(string filePath)
        {
            string ext = Path.GetExtension(filePath ?? "").ToLowerInvariant();
            if (ext == ".xlsx")
            {
                ExcelExporter.ExportSampleCatalogTemplate(filePath);
                return;
            }
            var sb = new StringBuilder();
            sb.AppendLine("Mã SKU,Tên sản phẩm,Đơn vị tính,Giá bán");
            sb.AppendLine("AO-THUN-01,Áo Thun Cotton Nam Trắng,Cái,150000");
            sb.AppendLine("AO-THUN-02,Áo Thun Cotton Nam Đen,Cái,150000");
            sb.AppendLine("QUAN-JEAN-01,Quần Jean Nam Slimfit Xanh,Cái,350000");
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
        }

        private static List<List<string>> LoadCsvRawRows(string filePath)
        {
            var rows = new List<List<string>>();
            using (var reader = new StreamReader(filePath, Encoding.UTF8, true))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrEmpty(line.Trim())) continue;
                    rows.Add(ParseCsvLine(line));
                }
            }
            return rows;
        }

        private static List<string> ParseCsvLine(string line)
        {
            var result = new List<string>();
            char sep = ',';
            if (line.IndexOf(';') >= 0 && line.IndexOf(',') < 0) sep = ';';
            else if (line.IndexOf('\t') >= 0 && line.IndexOf(',') < 0) sep = '\t';

            var cur = new StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"')
                {
                    if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        cur.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = !inQuotes;
                    }
                }
                else if (c == sep && !inQuotes)
                {
                    result.Add(cur.ToString().Trim());
                    cur.Length = 0;
                }
                else
                {
                    cur.Append(c);
                }
            }
            result.Add(cur.ToString().Trim());
            return result;
        }

        private static List<List<string>> LoadXlsxRawRows(string filePath)
        {
            var sharedStrings = new List<string>();
            var rows = new List<List<string>>();

            using (var zip = ZipFile.OpenRead(filePath))
            {
                var sharedEntry = zip.GetEntry("xl/sharedStrings.xml");
                if (sharedEntry != null)
                {
                    using (var stream = sharedEntry.Open())
                    using (var reader = XmlReader.Create(stream))
                    {
                        while (reader.Read())
                        {
                            if (reader.NodeType == XmlNodeType.Element && reader.Name == "si")
                            {
                                sharedStrings.Add(ReadSharedString(reader.ReadSubtree()));
                            }
                        }
                    }
                }

                var sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml");
                if (sheetEntry == null)
                {
                    foreach (var entry in zip.Entries)
                    {
                        if (entry.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase) && entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                        {
                            sheetEntry = entry;
                            break;
                        }
                    }
                }

                if (sheetEntry == null) throw new InvalidDataException("Không tìm thấy dữ liệu trang tính sheet1 trong file Excel.");

                using (var stream = sheetEntry.Open())
                using (var reader = XmlReader.Create(stream))
                {
                    int lastRow = 0;
                    List<string> currentRow = null;
                    int maxCol = 0;

                    while (reader.Read())
                    {
                        if (reader.NodeType == XmlNodeType.Element && reader.Name == "row")
                        {
                            int rNum = 0;
                            var rAttr = reader.GetAttribute("r");
                            if (!string.IsNullOrEmpty(rAttr)) int.TryParse(rAttr, out rNum);
                            currentRow = new List<string>();
                            rows.Add(currentRow);
                            lastRow = rNum;
                        }
                        else if (reader.NodeType == XmlNodeType.Element && reader.Name == "c" && currentRow != null)
                        {
                            var rAttr = reader.GetAttribute("r");
                            var tAttr = reader.GetAttribute("t") ?? "";
                            int colIndex = ColumnNameToIndex(rAttr);

                            while (currentRow.Count < colIndex) currentRow.Add("");

                            string cellValue = "";
                            var subtree = reader.ReadSubtree();
                            while (subtree.Read())
                            {
                                if (subtree.NodeType == XmlNodeType.Element)
                                {
                                    if (subtree.Name == "v")
                                    {
                                        cellValue = subtree.ReadElementContentAsString();
                                    }
                                    else if (subtree.Name == "t")
                                    {
                                        cellValue = subtree.ReadElementContentAsString();
                                    }
                                }
                            }

                            if (tAttr == "s")
                            {
                                int sIndex = 0;
                                if (int.TryParse(cellValue, out sIndex) && sIndex >= 0 && sIndex < sharedStrings.Count)
                                {
                                    cellValue = sharedStrings[sIndex];
                                }
                            }

                            if (currentRow.Count == colIndex) currentRow.Add(cellValue);
                            else currentRow[colIndex] = cellValue;

                            if (currentRow.Count > maxCol) maxCol = currentRow.Count;
                        }
                    }
                }
            }

            return rows;
        }

        private static string ReadSharedString(XmlReader reader)
        {
            var sb = new StringBuilder();
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.Name == "t")
                {
                    sb.Append(reader.ReadElementContentAsString());
                }
            }
            return sb.ToString();
        }

        private static int ColumnNameToIndex(string cellRef)
        {
            if (string.IsNullOrEmpty(cellRef)) return 0;
            int col = 0;
            for (int i = 0; i < cellRef.Length; i++)
            {
                char c = cellRef[i];
                if (char.IsLetter(c))
                {
                    col = col * 26 + (char.ToUpper(c) - 'A' + 1);
                }
                else
                {
                    break;
                }
            }
            return Math.Max(0, col - 1);
        }

        private static List<Dictionary<string, object>> MapRowsToItems(List<List<string>> rows)
        {
            var items = new List<Dictionary<string, object>>();
            if (rows.Count < 2) return items;

            int skuCol = -1;
            int nameCol = -1;
            int unitCol = -1;
            int retailCol = -1;

            var header = rows[0];
            for (int i = 0; i < header.Count; i++)
            {
                var h = CleanHeader(header[i]);
                if (IsSkuHeader(h)) skuCol = i;
                else if (IsNameHeader(h)) nameCol = i;
                else if (IsUnitHeader(h)) unitCol = i;
                else if (IsRetailHeader(h)) retailCol = i;
            }

            if (skuCol < 0) skuCol = 0;
            if (nameCol < 0 && header.Count > 1) nameCol = 1;

            for (int r = 1; r < rows.Count; r++)
            {
                var row = rows[r];
                string sku = GetCell(row, skuCol).Trim();
                if (string.IsNullOrEmpty(sku)) continue;

                string name = nameCol >= 0 ? GetCell(row, nameCol).Trim() : "";
                if (string.IsNullOrEmpty(name)) name = sku;

                string unit = unitCol >= 0 ? GetCell(row, unitCol).Trim() : "Cái";
                if (string.IsNullOrEmpty(unit)) unit = "Cái";

                decimal retail = retailCol >= 0 ? ParseMoney(GetCell(row, retailCol)) : 0;

                var it = new Dictionary<string, object>
                {
                    { "sku", sku },
                    { "barcode", sku },
                    { "name", name },
                    { "unit", unit },
                    { "retail_price", retail }
                };
                items.Add(it);
            }

            return items;
        }

        private static string GetCell(List<string> row, int index)
        {
            if (index >= 0 && index < row.Count) return row[index] ?? "";
            return "";
        }

        private static string CleanHeader(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.StartsWith("["))
            {
                int close = s.IndexOf(']');
                if (close > 0 && close + 1 < s.Length)
                {
                    s = s.Substring(close + 1).Trim();
                }
            }
            return s.ToLower();
        }

        private static bool IsSkuHeader(string h)
        {
            return h == "sku" || h == "mã sku" || h == "ma sku" || h == "mã_sku" || h == "mã sp" || h == "ma sp";
        }

        private static bool IsNameHeader(string h)
        {
            return h == "tên sản phẩm" || h == "ten san pham" || h == "tên hàng" || h == "ten hang" || h == "name" || h == "sản phẩm" || h == "san pham" || h == "tên" || h == "ten";
        }

        private static bool IsUnitHeader(string h)
        {
            return h == "đơn vị tính" || h == "don vi tinh" || h == "dvt" || h == "đơn vị" || h == "don vi" || h == "unit";
        }

        private static bool IsRetailHeader(string h)
        {
            return h == "giá bán" || h == "gia ban" || h == "retail_price" || h == "đơn giá" || h == "don gia" || h == "giá lẻ" || h == "gia le" || h == "giá" || h == "gia";
        }

        private static decimal ParseMoney(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 0;
            var sb = new StringBuilder();
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (char.IsDigit(c)) sb.Append(c);
            }
            decimal v = 0;
            if (sb.Length > 0) decimal.TryParse(sb.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out v);
            return v;
        }
    }

    public sealed class OutboundExportLine
    {
        public string Sku;
        public string Name;
        public string Unit;
        public int RequiredQty;
        public int PickedQty;
        public string StatusText;
        public readonly List<string> Epcs = new List<string>();
    }

    public sealed class InventoryReportExportLine
    {
        public string BinCode;
        public string Sku;
        public string Name;
        public string Unit;
        public int BookQty;
        public int ActualQty;
        public int DiffQty;
        public double UnitPrice;
        public double TotalValue;
    }

    public static class ExcelExporter
    {
        private const int StyleDefault = 0;
        private const int StyleBannerTitle = 1;
        private const int StyleBannerSubtitle = 2;
        private const int StyleMetaLabel = 3;
        private const int StyleMetaValue = 4;
        private const int StyleMetaValueBold = 5;
        private const int StyleMetaValueDone = 6;
        private const int StyleMetaValuePending = 7;
        private const int StyleThLeft = 8;
        private const int StyleThCenter = 9;
        private const int StyleThRight = 10;
        private const int StyleTdCenter = 11;
        private const int StyleTdCenterAlt = 12;
        private const int StyleTdLeft = 13;
        private const int StyleTdLeftAlt = 14;
        private const int StyleTdCode = 15;
        private const int StyleTdCodeAlt = 16;
        private const int StyleTdNum = 17;
        private const int StyleTdNumAlt = 18;
        private const int StyleStatusDone = 19;
        private const int StyleStatusProgress = 20;
        private const int StyleStatusWait = 21;
        private const int StyleTotalLabel = 22;
        private const int StyleTotalNum = 23;
        private const int StyleTotalCenter = 24;
        private const int StyleSignTitle = 25;
        private const int StyleSignHint = 26;
        private const int StyleTdCodeCenter = 27;
        private const int StyleTdCodeCenterAlt = 28;
        private const int StyleTdEmpty = 29;

        private sealed class XlsxCell
        {
            public string Text;
            public double? Number;
            public int StyleIndex;
        }

        private sealed class XlsxRow
        {
            public double HeightPt;
            public readonly List<XlsxCell> Cells = new List<XlsxCell>();
        }

        private sealed class XlsxMerge
        {
            public int Row1;
            public int Col1;
            public int Row2;
            public int Col2;
        }

        private sealed class XlsxSheet
        {
            public string Name;
            public double[] ColWidths;
            public int FreezeRows;
            public readonly List<XlsxRow> Rows = new List<XlsxRow>();
            public readonly List<XlsxMerge> Merges = new List<XlsxMerge>();
        }

        public static void ExportSampleCatalogTemplate(string filePath)
        {
            var sheet = new XlsxSheet
            {
                Name = "Danh mục sản phẩm",
                ColWidths = new double[] { 20, 40, 19, 18 },
                FreezeRows = 1
            };

            AddRow(sheet, 28,
                TextCell("[C1] Mã SKU", StyleThLeft),
                TextCell("[C2] Tên sản phẩm", StyleThLeft),
                TextCell("[C3] Đơn vị tính", StyleThCenter),
                TextCell("[C4] Giá bán", StyleThRight));

            var samples = new[]
            {
                new object[] { "AO-THUN-01", "Áo Thun Cotton Nam Trắng", "Cái", 150000d },
                new object[] { "AO-THUN-02", "Áo Thun Cotton Nam Đen", "Cái", 150000d },
                new object[] { "QUAN-JEAN-01", "Quần Jean Nam Slimfit Xanh", "Cái", 350000d }
            };

            for (int i = 0; i < samples.Length; i++)
            {
                bool alt = (i % 2) == 1;
                AddRow(sheet, 24,
                    TextCell((string)samples[i][0], alt ? StyleTdCodeAlt : StyleTdCode),
                    TextCell((string)samples[i][1], alt ? StyleTdLeftAlt : StyleTdLeft),
                    TextCell((string)samples[i][2], alt ? StyleTdCenterAlt : StyleTdCenter),
                    NumberCell((double)samples[i][3], alt ? StyleTdNumAlt : StyleTdNum));
            }

            WriteXlsx(filePath, new List<XlsxSheet> { sheet });
        }

        public static void ExportInventoryReportMisa(
            string filePath,
            string reportTime,
            string filterText,
            List<InventoryReportExportLine> lines)
        {
            var itemLines = lines ?? new List<InventoryReportExportLine>();
            var sheet = new XlsxSheet
            {
                Name = "TongHopTonKho",
                ColWidths = new double[] { 8, 16, 20, 38, 10, 14, 14, 14, 16, 18 },
                FreezeRows = 6
            };

            AddMergedBannerRow(sheet, 10, 34, "BÁO CÁO TỔNG HỢP TỒN KHO", StyleBannerTitle);
            AddMergedBannerRow(
                sheet,
                10,
                22,
                "Đơn vị: Kho hàng WMS & EAM  ·  Ngày lập: " + (string.IsNullOrEmpty(reportTime) ? DateTime.Now.ToString("dd/MM/yyyy HH:mm") : reportTime)
                + (string.IsNullOrEmpty(filterText) ? "" : ("  ·  Bộ lọc: " + filterText)),
                StyleBannerSubtitle);
            AddSpacerRow(sheet, 10);

            AddRow(sheet, 28,
                TextCell("STT", StyleThCenter),
                TextCell("Mã kho / Ô", StyleThCenter),
                TextCell("Mã hàng", StyleThLeft),
                TextCell("Tên hàng", StyleThLeft),
                TextCell("ĐVT", StyleThCenter),
                TextCell("Tồn sổ sách", StyleThRight),
                TextCell("Tồn thực tế", StyleThRight),
                TextCell("Chênh lệch", StyleThRight),
                TextCell("Đơn giá", StyleThRight),
                TextCell("Giá trị tồn", StyleThRight));

            int sumBook = 0;
            int sumActual = 0;
            int sumDiff = 0;
            double sumValue = 0.0;

            for (int i = 0; i < itemLines.Count; i++)
            {
                var ln = itemLines[i];
                bool alt = (i % 2) == 1;
                sumBook += ln.BookQty;
                sumActual += ln.ActualQty;
                sumDiff += ln.DiffQty;
                sumValue += ln.TotalValue;

                string prodName = string.IsNullOrEmpty(ln.Name) ? "-" : ln.Name.Trim();
                double rowH = CalcRowHeight(prodName, sheet.ColWidths[3], 24);

                AddRow(sheet, rowH,
                    NumberCell(i + 1, alt ? StyleTdCenterAlt : StyleTdCenter),
                    TextCell(string.IsNullOrEmpty(ln.BinCode) ? "CHƯA GÁN" : ln.BinCode.Trim(), alt ? StyleTdCenterAlt : StyleTdCenter),
                    TextCell(string.IsNullOrEmpty(ln.Sku) ? "-" : ln.Sku.Trim(), alt ? StyleTdCodeAlt : StyleTdCode),
                    TextCell(prodName, alt ? StyleTdLeftAlt : StyleTdLeft),
                    TextCell(string.IsNullOrEmpty(ln.Unit) ? "Cái" : ln.Unit.Trim(), alt ? StyleTdCenterAlt : StyleTdCenter),
                    NumberCell(ln.BookQty, alt ? StyleTdNumAlt : StyleTdNum),
                    NumberCell(ln.ActualQty, alt ? StyleTdNumAlt : StyleTdNum),
                    NumberCell(ln.DiffQty, alt ? StyleTdNumAlt : StyleTdNum),
                    NumberCell(ln.UnitPrice, alt ? StyleTdNumAlt : StyleTdNum),
                    NumberCell(ln.TotalValue, alt ? StyleTdNumAlt : StyleTdNum));
            }

            if (itemLines.Count == 0)
            {
                AddMergedRow(sheet, 0, 9, 28, "Không có dữ liệu tồn kho theo bộ lọc hiện tại.", StyleTdEmpty);
            }

            AddRow(sheet, 26,
                TextCell("CỘNG (" + itemLines.Count.ToString(CultureInfo.InvariantCulture) + " dòng)", StyleTotalLabel),
                TextCell("", StyleTotalLabel),
                TextCell("", StyleTotalLabel),
                TextCell("", StyleTotalLabel),
                TextCell("", StyleTotalCenter),
                NumberCell(sumBook, StyleTotalNum),
                NumberCell(sumActual, StyleTotalNum),
                NumberCell(sumDiff, StyleTotalNum),
                TextCell("", StyleTotalNum),
                NumberCell(sumValue, StyleTotalNum));
            int totalRow = sheet.Rows.Count;
            sheet.Merges.Add(new XlsxMerge { Row1 = totalRow, Col1 = 0, Row2 = totalRow, Col2 = 3 });

            AddSpacerRow(sheet, 16);
            AddRow(sheet, 22,
                TextCell("Người lập biểu", StyleSignTitle),
                TextCell("", StyleSignTitle),
                TextCell("", StyleSignTitle),
                TextCell("Thủ kho", StyleSignTitle),
                TextCell("", StyleSignTitle),
                TextCell("", StyleSignTitle),
                TextCell("Kế toán trưởng", StyleSignTitle),
                TextCell("", StyleSignTitle),
                TextCell("", StyleSignTitle),
                TextCell("", StyleSignTitle));
            int signTitleRow = sheet.Rows.Count;
            sheet.Merges.Add(new XlsxMerge { Row1 = signTitleRow, Col1 = 0, Row2 = signTitleRow, Col2 = 2 });
            sheet.Merges.Add(new XlsxMerge { Row1 = signTitleRow, Col1 = 3, Row2 = signTitleRow, Col2 = 5 });
            sheet.Merges.Add(new XlsxMerge { Row1 = signTitleRow, Col1 = 6, Row2 = signTitleRow, Col2 = 9 });

            AddRow(sheet, 18,
                TextCell("(Ký, họ tên)", StyleSignHint),
                TextCell("", StyleSignHint),
                TextCell("", StyleSignHint),
                TextCell("(Ký, họ tên)", StyleSignHint),
                TextCell("", StyleSignHint),
                TextCell("", StyleSignHint),
                TextCell("(Ký, họ tên)", StyleSignHint),
                TextCell("", StyleSignHint),
                TextCell("", StyleSignHint),
                TextCell("", StyleSignHint));
            int signHintRow = sheet.Rows.Count;
            sheet.Merges.Add(new XlsxMerge { Row1 = signHintRow, Col1 = 0, Row2 = signHintRow, Col2 = 2 });
            sheet.Merges.Add(new XlsxMerge { Row1 = signHintRow, Col1 = 3, Row2 = signHintRow, Col2 = 5 });
            sheet.Merges.Add(new XlsxMerge { Row1 = signHintRow, Col1 = 6, Row2 = signHintRow, Col2 = 9 });

            WriteXlsx(filePath, new List<XlsxSheet> { sheet });
        }

        public static void ExportOutboundGdn(
            string filePath,
            string code,
            string createdTime,
            string deliveryModeText,
            string customer,
            string reason,
            string statusText,
            bool isVerify,
            List<OutboundExportLine> lines)
        {
            var itemLines = lines ?? new List<OutboundExportLine>();

            string codeDisplay = string.IsNullOrEmpty(code) ? "-" : code.Trim();
            string createdDisplay = NormalizeCreatedTimeDisplay(createdTime);
            string modeDisplay = string.IsNullOrEmpty(deliveryModeText) ? "-" : deliveryModeText.Trim();
            string customerDisplay = string.IsNullOrEmpty(customer) ? "-" : customer.Trim();
            string reasonDisplay = string.IsNullOrEmpty(reason) ? "-" : reason.Trim();
            string statusDisplay = string.IsNullOrEmpty(statusText) ? "-" : statusText.Trim();

            int maxSkuLen = 10;
            int maxNameLen = 14;
            int maxUnitLen = 6;
            int maxEpcLen = 24;
            for (int i = 0; i < itemLines.Count; i++)
            {
                var ln = itemLines[i];
                if (!string.IsNullOrEmpty(ln.Sku) && ln.Sku.Length > maxSkuLen) maxSkuLen = ln.Sku.Length;
                if (!string.IsNullOrEmpty(ln.Name) && ln.Name.Length > maxNameLen) maxNameLen = ln.Name.Length;
                if (!string.IsNullOrEmpty(ln.Unit) && ln.Unit.Length > maxUnitLen) maxUnitLen = ln.Unit.Length;
                for (int e = 0; e < ln.Epcs.Count; e++)
                {
                    if (!string.IsNullOrEmpty(ln.Epcs[e]) && ln.Epcs[e].Length > maxEpcLen) maxEpcLen = ln.Epcs[e].Length;
                }
            }

            double skuWidth = ClampWidth(maxSkuLen + 5, 19, 28);
            double nameWidth = ClampWidth(maxNameLen + 4, 34, 44);
            double unitWidth = ClampWidth(maxUnitLen + 4, 12, 16);
            double epcWidth = ClampWidth(maxEpcLen + 6, 30, 40);

            var sheet1 = new XlsxSheet
            {
                Name = "Chi tiết phiếu xuất",
                ColWidths = new double[] { 11, skuWidth, nameWidth, unitWidth, 18, 18, 19 },
                FreezeRows = 9
            };

            AddMergedBannerRow(sheet1, 7, 34, "CHI TIẾT PHIẾU XUẤT ĐIỀU CHUYỂN", StyleBannerTitle);
            AddMergedBannerRow(
                sheet1,
                7,
                22,
                "Mã phiếu: " + codeDisplay + "  ·  Ngày tạo: " + createdDisplay + "  ·  Trạng thái: " + statusDisplay,
                StyleBannerSubtitle);
            AddSpacerRow(sheet1, 10);

            bool voucherDone = statusDisplay.IndexOf("Đã xuất", StringComparison.OrdinalIgnoreCase) >= 0;
            AddMetaPairRow(
                sheet1,
                24,
                "Mã phiếu xuất:", codeDisplay, StyleMetaValueBold,
                "Thời gian tạo:", createdDisplay, StyleMetaValue);
            AddMetaPairRow(
                sheet1,
                24,
                "Dạng phiếu:", modeDisplay, StyleMetaValue,
                "Trạng thái:", statusDisplay, voucherDone ? StyleMetaValueDone : StyleMetaValuePending);

            double wideValueWidth = sheet1.ColWidths[2] + sheet1.ColWidths[3] + sheet1.ColWidths[4] + sheet1.ColWidths[5] + sheet1.ColWidths[6];
            AddMetaFullRow(sheet1, CalcRowHeight(customerDisplay, wideValueWidth, 24), "Đơn vị nhận:", customerDisplay, StyleMetaValue);
            AddMetaFullRow(sheet1, CalcRowHeight(reasonDisplay, wideValueWidth, 24), "Lý do điều chuyển:", reasonDisplay, StyleMetaValue);
            AddSpacerRow(sheet1, 12);

            AddRow(sheet1, 28,
                TextCell("[C1] STT", StyleThCenter),
                TextCell("[C2] Mã SKU", StyleThLeft),
                TextCell("[C3] Tên sản phẩm", StyleThLeft),
                TextCell("[C4] ĐVT", StyleThCenter),
                TextCell("[C5] SL yêu cầu", isVerify ? StyleThRight : StyleThCenter),
                TextCell("[C6] SL đã xuất", StyleThRight),
                TextCell("[C7] Trạng thái", StyleThCenter));

            int totalReq = 0;
            int totalPicked = 0;
            var allEpcs = new List<string[]>();

            for (int i = 0; i < itemLines.Count; i++)
            {
                var ln = itemLines[i];
                bool alt = (i % 2) == 1;
                int req = Math.Max(0, ln.RequiredQty);
                int picked = Math.Max(0, ln.PickedQty);
                totalReq += req;
                totalPicked += picked;

                string prodName = string.IsNullOrEmpty(ln.Name) ? "-" : ln.Name.Trim();
                double rowH = CalcRowHeight(prodName, sheet1.ColWidths[2], 24);
                string rowStatus = ln.StatusText ?? "";

                AddRow(sheet1, rowH,
                    NumberCell(i + 1, alt ? StyleTdCenterAlt : StyleTdCenter),
                    TextCell(string.IsNullOrEmpty(ln.Sku) ? "-" : ln.Sku.Trim(), alt ? StyleTdCodeAlt : StyleTdCode),
                    TextCell(prodName, alt ? StyleTdLeftAlt : StyleTdLeft),
                    TextCell(string.IsNullOrEmpty(ln.Unit) ? "Cái" : ln.Unit.Trim(), alt ? StyleTdCenterAlt : StyleTdCenter),
                    isVerify ? NumberCell(req, alt ? StyleTdNumAlt : StyleTdNum) : TextCell("-", alt ? StyleTdCenterAlt : StyleTdCenter),
                    NumberCell(picked, alt ? StyleTdNumAlt : StyleTdNum),
                    TextCell(rowStatus, ResolveLineStatusStyle(rowStatus)));

                for (int e = 0; e < ln.Epcs.Count; e++)
                {
                    allEpcs.Add(new[] { ln.Sku ?? "-", prodName, ln.Epcs[e] });
                }
            }

            if (itemLines.Count == 0)
            {
                AddMergedRow(sheet1, 0, 6, 28, "Chưa có dữ liệu sản phẩm cho phiếu xuất này.", StyleTdEmpty);
            }

            AddTotalRow(
                sheet1,
                "Tổng cộng (" + itemLines.Count.ToString(CultureInfo.InvariantCulture) + " dòng sản phẩm)",
                isVerify,
                totalReq,
                totalPicked,
                allEpcs.Count > 0 ? (allEpcs.Count.ToString(CultureInfo.InvariantCulture) + " thẻ RFID") : "-");

            AddSpacerRow(sheet1, 16);
            AddSignatureRows(sheet1);

            var sheet2 = new XlsxSheet
            {
                Name = "Danh sách thẻ RFID",
                ColWidths = new double[] { 11, skuWidth, nameWidth, epcWidth },
                FreezeRows = 4
            };

            AddMergedBannerRow(sheet2, 4, 34, "DANH SÁCH THẺ RFID (EPC)", StyleBannerTitle);
            AddMergedBannerRow(
                sheet2,
                4,
                22,
                "Phiếu xuất: " + codeDisplay + "  ·  Tổng cộng: " + allEpcs.Count.ToString(CultureInfo.InvariantCulture) + " thẻ RFID",
                StyleBannerSubtitle);
            AddSpacerRow(sheet2, 10);

            AddRow(sheet2, 28,
                TextCell("[C1] STT", StyleThCenter),
                TextCell("[C2] Mã SKU", StyleThLeft),
                TextCell("[C3] Tên sản phẩm", StyleThLeft),
                TextCell("[C4] Mã thẻ RFID (EPC)", StyleThCenter));

            if (allEpcs.Count > 0)
            {
                for (int i = 0; i < allEpcs.Count; i++)
                {
                    bool alt = (i % 2) == 1;
                    string epcName = allEpcs[i][1];
                    double rowH = CalcRowHeight(epcName, sheet2.ColWidths[2], 22);
                    AddRow(sheet2, rowH,
                        NumberCell(i + 1, alt ? StyleTdCenterAlt : StyleTdCenter),
                        TextCell(allEpcs[i][0], alt ? StyleTdCodeAlt : StyleTdCode),
                        TextCell(epcName, alt ? StyleTdLeftAlt : StyleTdLeft),
                        TextCell(allEpcs[i][2], alt ? StyleTdCodeCenterAlt : StyleTdCodeCenter));
                }
            }
            else
            {
                AddMergedRow(sheet2, 0, 3, 28, "Chưa có dữ liệu mã thẻ RFID lưu kèm cho phiếu xuất này.", StyleTdEmpty);
            }

            WriteXlsx(filePath, new List<XlsxSheet> { sheet1, sheet2 });
        }

        private static string NormalizeCreatedTimeDisplay(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0) return "-";
            DateTime parsed;
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
            {
                return parsed.ToString("dd/MM/yyyy HH:mm");
            }
            return s;
        }

        private static int ResolveLineStatusStyle(string statusText)
        {
            string s = (statusText ?? "").Trim();
            if (s.IndexOf("Đã xuất", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("Đủ", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return StyleStatusDone;
            }
            if (s.IndexOf("Đang", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return StyleStatusProgress;
            }
            return StyleStatusWait;
        }

        private static double ClampWidth(double val, double min, double max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }

        private static double CalcRowHeight(string text, double colWidth, double baseHeight)
        {
            if (string.IsNullOrEmpty(text)) return baseHeight;
            int charsPerLine = Math.Max(14, (int)Math.Floor(colWidth - 4));
            string[] explicitLines = text.Split(new[] { '\n' }, StringSplitOptions.None);
            int totalLines = 0;
            for (int i = 0; i < explicitLines.Length; i++)
            {
                int len = explicitLines[i].TrimEnd('\r').Length;
                totalLines += Math.Max(1, (int)Math.Ceiling((double)Math.Max(1, len) / charsPerLine));
            }
            if (totalLines <= 1) return baseHeight;
            return Math.Max(baseHeight, 10 + 16 * totalLines);
        }

        private static void AddRow(XlsxSheet sheet, double heightPt, params XlsxCell[] cells)
        {
            var row = new XlsxRow { HeightPt = heightPt };
            for (int i = 0; i < cells.Length; i++)
            {
                row.Cells.Add(cells[i]);
            }
            sheet.Rows.Add(row);
        }

        private static void AddSpacerRow(XlsxSheet sheet, double heightPt)
        {
            sheet.Rows.Add(new XlsxRow { HeightPt = heightPt });
        }

        private static void AddMergedBannerRow(XlsxSheet sheet, int colCount, double heightPt, string text, int styleIndex)
        {
            AddMergedRow(sheet, 0, colCount - 1, heightPt, text, styleIndex);
        }

        private static void AddMergedRow(XlsxSheet sheet, int startCol, int endCol, double heightPt, string text, int styleIndex)
        {
            var row = new XlsxRow { HeightPt = heightPt };
            for (int c = 0; c <= endCol; c++)
            {
                if (c < startCol) row.Cells.Add(null);
                else if (c == startCol) row.Cells.Add(TextCell(text, styleIndex));
                else row.Cells.Add(TextCell("", styleIndex));
            }
            sheet.Rows.Add(row);
            int r = sheet.Rows.Count;
            sheet.Merges.Add(new XlsxMerge { Row1 = r, Col1 = startCol, Row2 = r, Col2 = endCol });
        }

        private static void AddMetaPairRow(
            XlsxSheet sheet,
            double heightPt,
            string labelLeft,
            string valueLeft,
            int styleLeft,
            string labelRight,
            string valueRight,
            int styleRight)
        {
            var row = new XlsxRow { HeightPt = heightPt };
            row.Cells.Add(TextCell(labelLeft, StyleMetaLabel));
            row.Cells.Add(TextCell("", StyleMetaLabel));
            row.Cells.Add(TextCell(valueLeft, styleLeft));
            row.Cells.Add(TextCell(labelRight, StyleMetaLabel));
            row.Cells.Add(TextCell("", StyleMetaLabel));
            row.Cells.Add(TextCell(valueRight, styleRight));
            row.Cells.Add(TextCell("", styleRight));
            sheet.Rows.Add(row);

            int r = sheet.Rows.Count;
            sheet.Merges.Add(new XlsxMerge { Row1 = r, Col1 = 0, Row2 = r, Col2 = 1 });
            sheet.Merges.Add(new XlsxMerge { Row1 = r, Col1 = 3, Row2 = r, Col2 = 4 });
            sheet.Merges.Add(new XlsxMerge { Row1 = r, Col1 = 5, Row2 = r, Col2 = 6 });
        }

        private static void AddMetaFullRow(XlsxSheet sheet, double heightPt, string label, string value, int valueStyle)
        {
            var row = new XlsxRow { HeightPt = heightPt };
            row.Cells.Add(TextCell(label, StyleMetaLabel));
            row.Cells.Add(TextCell("", StyleMetaLabel));
            row.Cells.Add(TextCell(value, valueStyle));
            for (int c = 3; c <= 6; c++) row.Cells.Add(TextCell("", valueStyle));
            sheet.Rows.Add(row);

            int r = sheet.Rows.Count;
            sheet.Merges.Add(new XlsxMerge { Row1 = r, Col1 = 0, Row2 = r, Col2 = 1 });
            sheet.Merges.Add(new XlsxMerge { Row1 = r, Col1 = 2, Row2 = r, Col2 = 6 });
        }

        private static void AddTotalRow(
            XlsxSheet sheet,
            string label,
            bool isVerify,
            int totalReq,
            int totalPicked,
            string tagSummary)
        {
            var row = new XlsxRow { HeightPt = 26 };
            row.Cells.Add(TextCell(label, StyleTotalLabel));
            row.Cells.Add(TextCell("", StyleTotalLabel));
            row.Cells.Add(TextCell("", StyleTotalLabel));
            row.Cells.Add(TextCell("", StyleTotalLabel));
            row.Cells.Add(isVerify ? NumberCell(totalReq, StyleTotalNum) : TextCell("-", StyleTotalCenter));
            row.Cells.Add(NumberCell(totalPicked, StyleTotalNum));
            row.Cells.Add(TextCell(tagSummary, StyleTotalCenter));
            sheet.Rows.Add(row);

            int r = sheet.Rows.Count;
            sheet.Merges.Add(new XlsxMerge { Row1 = r, Col1 = 0, Row2 = r, Col2 = 3 });
        }

        private static void AddSignatureRows(XlsxSheet sheet)
        {
            var titles = new XlsxRow { HeightPt = 22 };
            titles.Cells.Add(TextCell("Người lập phiếu", StyleSignTitle));
            titles.Cells.Add(TextCell("", StyleSignTitle));
            titles.Cells.Add(TextCell("Thủ kho / Người giao", StyleSignTitle));
            titles.Cells.Add(TextCell("", StyleSignTitle));
            titles.Cells.Add(TextCell("Đơn vị nhận hàng", StyleSignTitle));
            titles.Cells.Add(TextCell("", StyleSignTitle));
            titles.Cells.Add(TextCell("", StyleSignTitle));
            sheet.Rows.Add(titles);
            int rTitle = sheet.Rows.Count;
            sheet.Merges.Add(new XlsxMerge { Row1 = rTitle, Col1 = 0, Row2 = rTitle, Col2 = 1 });
            sheet.Merges.Add(new XlsxMerge { Row1 = rTitle, Col1 = 2, Row2 = rTitle, Col2 = 3 });
            sheet.Merges.Add(new XlsxMerge { Row1 = rTitle, Col1 = 4, Row2 = rTitle, Col2 = 6 });

            var hints = new XlsxRow { HeightPt = 18 };
            hints.Cells.Add(TextCell("(Ký, ghi rõ họ tên)", StyleSignHint));
            hints.Cells.Add(TextCell("", StyleSignHint));
            hints.Cells.Add(TextCell("(Ký, ghi rõ họ tên)", StyleSignHint));
            hints.Cells.Add(TextCell("", StyleSignHint));
            hints.Cells.Add(TextCell("(Ký, ghi rõ họ tên)", StyleSignHint));
            hints.Cells.Add(TextCell("", StyleSignHint));
            hints.Cells.Add(TextCell("", StyleSignHint));
            sheet.Rows.Add(hints);
            int rHint = sheet.Rows.Count;
            sheet.Merges.Add(new XlsxMerge { Row1 = rHint, Col1 = 0, Row2 = rHint, Col2 = 1 });
            sheet.Merges.Add(new XlsxMerge { Row1 = rHint, Col1 = 2, Row2 = rHint, Col2 = 3 });
            sheet.Merges.Add(new XlsxMerge { Row1 = rHint, Col1 = 4, Row2 = rHint, Col2 = 6 });
        }

        private static XlsxCell TextCell(string text, int styleIndex)
        {
            return new XlsxCell { Text = text ?? "", StyleIndex = styleIndex };
        }

        private static XlsxCell NumberCell(double number, int styleIndex)
        {
            return new XlsxCell { Number = number, StyleIndex = styleIndex };
        }

        private static void WriteXlsx(string filePath, List<XlsxSheet> sheets)
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using (var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create, false))
            {
                WriteEntry(zip, "[Content_Types].xml", BuildContentTypesXml(sheets.Count));
                WriteEntry(zip, "_rels/.rels", BuildRootRelsXml());
                WriteEntry(zip, "xl/_rels/workbook.xml.rels", BuildWorkbookRelsXml(sheets.Count));
                WriteEntry(zip, "xl/workbook.xml", BuildWorkbookXml(sheets));
                WriteEntry(zip, "xl/styles.xml", BuildStylesXml());
                for (int i = 0; i < sheets.Count; i++)
                {
                    WriteEntry(zip, "xl/worksheets/sheet" + (i + 1) + ".xml", BuildWorksheetXml(sheets[i], i == 0));
                }
            }
        }

        private static void WriteEntry(ZipArchive zip, string entryName, string content)
        {
            var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
            using (var sw = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
            {
                sw.Write(content);
            }
        }

        private static string BuildContentTypesXml(int sheetCount)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            sb.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
            sb.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            sb.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
            sb.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            for (int i = 0; i < sheetCount; i++)
            {
                sb.Append("<Override PartName=\"/xl/worksheets/sheet").Append(i + 1).Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            }
            sb.Append("</Types>");
            return sb.ToString();
        }

        private static string BuildRootRelsXml()
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
                + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>"
                + "</Relationships>";
        }

        private static string BuildWorkbookRelsXml(int sheetCount)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (int i = 0; i < sheetCount; i++)
            {
                sb.Append("<Relationship Id=\"rId").Append(i + 1).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet").Append(i + 1).Append(".xml\"/>");
            }
            sb.Append("<Relationship Id=\"rId").Append(sheetCount + 1).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            sb.Append("</Relationships>");
            return sb.ToString();
        }

        private static string BuildWorkbookXml(List<XlsxSheet> sheets)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
            sb.Append("<sheets>");
            for (int i = 0; i < sheets.Count; i++)
            {
                string safeName = SanitizeSheetName(sheets[i].Name, "Sheet" + (i + 1));
                sb.Append("<sheet name=\"").Append(XmlEscape(safeName)).Append("\" sheetId=\"").Append(i + 1).Append("\" r:id=\"rId").Append(i + 1).Append("\"/>");
            }
            sb.Append("</sheets></workbook>");
            return sb.ToString();
        }

        private static string SolidFill(string argb)
        {
            return "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"" + argb + "\"/></patternFill></fill>";
        }

        private static string FontXml(bool bold, bool italic, string size, string argb, string family)
        {
            var sb = new StringBuilder();
            sb.Append("<font>");
            if (bold) sb.Append("<b/>");
            if (italic) sb.Append("<i/>");
            sb.Append("<sz val=\"").Append(size).Append("\"/>");
            sb.Append("<color rgb=\"").Append(argb).Append("\"/>");
            sb.Append("<name val=\"").Append(family).Append("\"/>");
            sb.Append("</font>");
            return sb.ToString();
        }

        private static string XfXml(int numFmtId, int fontId, int fillId, int borderId, string hAlign, bool indent, bool wrap)
        {
            var sb = new StringBuilder();
            sb.Append("<xf numFmtId=\"").Append(numFmtId)
              .Append("\" fontId=\"").Append(fontId)
              .Append("\" fillId=\"").Append(fillId)
              .Append("\" borderId=\"").Append(borderId)
              .Append("\" xfId=\"0\"");
            if (numFmtId > 0) sb.Append(" applyNumberFormat=\"1\"");
            if (fontId > 0 || fillId > 0 || borderId > 0 || !string.IsNullOrEmpty(hAlign)) sb.Append(" applyFont=\"1\"");
            if (fillId > 0) sb.Append(" applyFill=\"1\"");
            if (borderId > 0) sb.Append(" applyBorder=\"1\"");
            if (!string.IsNullOrEmpty(hAlign))
            {
                sb.Append(" applyAlignment=\"1\"><alignment horizontal=\"").Append(hAlign).Append("\" vertical=\"center\"");
                if (indent) sb.Append(" indent=\"1\"");
                if (wrap) sb.Append(" wrapText=\"1\"");
                sb.Append("/></xf>");
            }
            else
            {
                sb.Append("/>");
            }
            return sb.ToString();
        }

        private static string BuildStylesXml()
        {
            var fonts = new List<string>
            {
                FontXml(false, false, "11", "FF161B26", "Calibri"),
                FontXml(true, false, "14", "FFFFFFFF", "Calibri"),
                FontXml(false, false, "10", "FF334155", "Calibri"),
                FontXml(true, false, "10", "FF334155", "Calibri"),
                FontXml(true, false, "11", "FF161B26", "Calibri"),
                FontXml(false, false, "10", "FF1E293B", "Consolas"),
                FontXml(true, false, "10", "FF15803D", "Calibri"),
                FontXml(true, false, "10", "FFB45309", "Calibri"),
                FontXml(false, false, "10", "FF64748B", "Calibri"),
                FontXml(false, true, "9.5", "FF64748B", "Calibri")
            };

            var fills = new List<string>
            {
                "<fill><patternFill patternType=\"none\"/></fill>",
                "<fill><patternFill patternType=\"gray125\"/></fill>",
                SolidFill("FF1E3A5F"),
                SolidFill("FFEEF3FB"),
                SolidFill("FFF4F6FA"),
                SolidFill("FFDCE7FE"),
                SolidFill("FFFAF9F5"),
                SolidFill("FFFFFFFF"),
                SolidFill("FFECFDF5"),
                SolidFill("FFFEF3C7"),
                SolidFill("FFF1F5F9")
            };

            var borders = new List<string>
            {
                "<border><left/><right/><top/><bottom/><diagonal/></border>",
                "<border><left style=\"thin\"><color rgb=\"FFCBD5E1\"/></left><right style=\"thin\"><color rgb=\"FFCBD5E1\"/></right><top style=\"thin\"><color rgb=\"FFCBD5E1\"/></top><bottom style=\"thin\"><color rgb=\"FFCBD5E1\"/></bottom><diagonal/></border>",
                "<border><left style=\"thin\"><color rgb=\"FF94A3B8\"/></left><right style=\"thin\"><color rgb=\"FF94A3B8\"/></right><top style=\"thin\"><color rgb=\"FF94A3B8\"/></top><bottom style=\"medium\"><color rgb=\"FF1E3A5F\"/></bottom><diagonal/></border>",
                "<border><left style=\"thin\"><color rgb=\"FFCBD5E1\"/></left><right style=\"thin\"><color rgb=\"FFCBD5E1\"/></right><top style=\"medium\"><color rgb=\"FF1E3A5F\"/></top><bottom style=\"double\"><color rgb=\"FF1E3A5F\"/></bottom><diagonal/></border>",
                "<border><left/><right/><top/><bottom style=\"thin\"><color rgb=\"FFCBD5E1\"/></bottom><diagonal/></border>"
            };

            var xfs = new List<string>
            {
                XfXml(0, 0, 0, 0, null, false, false),
                XfXml(0, 1, 2, 0, "center", false, false),
                XfXml(0, 2, 3, 4, "center", false, true),
                XfXml(0, 3, 4, 1, "left", true, false),
                XfXml(0, 0, 7, 1, "left", true, true),
                XfXml(0, 4, 7, 1, "left", true, true),
                XfXml(0, 6, 8, 1, "center", false, false),
                XfXml(0, 7, 9, 1, "center", false, false),
                XfXml(0, 4, 5, 2, "left", true, true),
                XfXml(0, 4, 5, 2, "center", false, true),
                XfXml(0, 4, 5, 2, "right", true, true),
                XfXml(0, 0, 7, 1, "center", false, false),
                XfXml(0, 0, 6, 1, "center", false, false),
                XfXml(0, 0, 7, 1, "left", true, true),
                XfXml(0, 0, 6, 1, "left", true, true),
                XfXml(0, 5, 7, 1, "left", true, false),
                XfXml(0, 5, 6, 1, "left", true, false),
                XfXml(3, 0, 7, 1, "right", true, false),
                XfXml(3, 0, 6, 1, "right", true, false),
                XfXml(0, 6, 8, 1, "center", false, false),
                XfXml(0, 7, 9, 1, "center", false, false),
                XfXml(0, 8, 10, 1, "center", false, false),
                XfXml(0, 4, 10, 3, "left", true, false),
                XfXml(3, 4, 10, 3, "right", true, false),
                XfXml(0, 4, 10, 3, "center", false, false),
                XfXml(0, 4, 0, 0, "center", false, false),
                XfXml(0, 9, 0, 0, "center", false, false),
                XfXml(0, 5, 7, 1, "center", false, false),
                XfXml(0, 5, 6, 1, "center", false, false),
                XfXml(0, 8, 7, 1, "center", false, true)
            };

            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
            sb.Append("<fonts count=\"").Append(fonts.Count).Append("\">");
            for (int i = 0; i < fonts.Count; i++) sb.Append(fonts[i]);
            sb.Append("</fonts>");
            sb.Append("<fills count=\"").Append(fills.Count).Append("\">");
            for (int i = 0; i < fills.Count; i++) sb.Append(fills[i]);
            sb.Append("</fills>");
            sb.Append("<borders count=\"").Append(borders.Count).Append("\">");
            for (int i = 0; i < borders.Count; i++) sb.Append(borders[i]);
            sb.Append("</borders>");
            sb.Append("<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>");
            sb.Append("<cellXfs count=\"").Append(xfs.Count).Append("\">");
            for (int i = 0; i < xfs.Count; i++) sb.Append(xfs[i]);
            sb.Append("</cellXfs>");
            sb.Append("<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>");
            sb.Append("</styleSheet>");
            return sb.ToString();
        }

        private static string BuildWorksheetXml(XlsxSheet sheet, bool isFirstSheet)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
            sb.Append("<sheetPr><pageSetUpPr fitToPage=\"1\"/></sheetPr>");
            sb.Append("<sheetViews><sheetView");
            if (isFirstSheet) sb.Append(" tabSelected=\"1\"");
            sb.Append(" workbookViewId=\"0\">");
            if (sheet.FreezeRows > 0)
            {
                string topLeft = "A" + (sheet.FreezeRows + 1).ToString(CultureInfo.InvariantCulture);
                sb.Append("<pane ySplit=\"").Append(sheet.FreezeRows).Append("\" topLeftCell=\"").Append(topLeft).Append("\" activePane=\"bottomLeft\" state=\"frozen\"/>");
            }
            sb.Append("</sheetView></sheetViews>");
            sb.Append("<sheetFormatPr defaultRowHeight=\"22\"/>");
            if (sheet.ColWidths != null && sheet.ColWidths.Length > 0)
            {
                sb.Append("<cols>");
                for (int c = 0; c < sheet.ColWidths.Length; c++)
                {
                    sb.Append("<col min=\"").Append(c + 1).Append("\" max=\"").Append(c + 1).Append("\" width=\"").Append(sheet.ColWidths[c].ToString("0.##", CultureInfo.InvariantCulture)).Append("\" customWidth=\"1\"/>");
                }
                sb.Append("</cols>");
            }
            sb.Append("<sheetData>");
            for (int r = 0; r < sheet.Rows.Count; r++)
            {
                int rowNum = r + 1;
                var row = sheet.Rows[r];
                string heightAttr = "";
                if (row != null && row.HeightPt > 0)
                {
                    heightAttr = " ht=\"" + row.HeightPt.ToString("0.##", CultureInfo.InvariantCulture) + "\" customHeight=\"1\"";
                }
                if (row == null || row.Cells.Count == 0)
                {
                    sb.Append("<row r=\"").Append(rowNum).Append("\"").Append(heightAttr).Append("/>");
                    continue;
                }
                sb.Append("<row r=\"").Append(rowNum).Append("\"").Append(heightAttr).Append(">");
                for (int c = 0; c < row.Cells.Count; c++)
                {
                    var cell = row.Cells[c];
                    if (cell == null) continue;
                    string cellRef = ColumnIndexToName(c) + rowNum.ToString(CultureInfo.InvariantCulture);
                    if (cell.Number.HasValue)
                    {
                        sb.Append("<c r=\"").Append(cellRef).Append("\" s=\"").Append(cell.StyleIndex).Append("\" t=\"n\"><v>").Append(cell.Number.Value.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");
                    }
                    else
                    {
                        sb.Append("<c r=\"").Append(cellRef).Append("\" s=\"").Append(cell.StyleIndex).Append("\" t=\"inlineStr\"><is><t xml:space=\"preserve\">").Append(XmlEscape(cell.Text)).Append("</t></is></c>");
                    }
                }
                sb.Append("</row>");
            }
            sb.Append("</sheetData>");
            if (sheet.Merges.Count > 0)
            {
                sb.Append("<mergeCells count=\"").Append(sheet.Merges.Count).Append("\">");
                for (int m = 0; m < sheet.Merges.Count; m++)
                {
                    var mg = sheet.Merges[m];
                    string r1 = ColumnIndexToName(mg.Col1) + mg.Row1.ToString(CultureInfo.InvariantCulture);
                    string r2 = ColumnIndexToName(mg.Col2) + mg.Row2.ToString(CultureInfo.InvariantCulture);
                    sb.Append("<mergeCell ref=\"").Append(r1).Append(":").Append(r2).Append("\"/>");
                }
                sb.Append("</mergeCells>");
            }
            sb.Append("<printOptions horizontalCentered=\"1\"/>");
            sb.Append("<pageMargins left=\"0.4\" right=\"0.4\" top=\"0.5\" bottom=\"0.5\" header=\"0.25\" footer=\"0.25\"/>");
            sb.Append("<pageSetup paperSize=\"9\" orientation=\"portrait\" fitToWidth=\"1\" fitToHeight=\"0\"/>");
            sb.Append("</worksheet>");
            return sb.ToString();
        }

        private static string ColumnIndexToName(int index)
        {
            var sb = new StringBuilder();
            int n = index;
            while (n >= 0)
            {
                sb.Insert(0, (char)('A' + (n % 26)));
                n = (n / 26) - 1;
            }
            return sb.ToString();
        }

        private static string SanitizeSheetName(string name, string fallback)
        {
            string s = (name ?? "").Trim();
            char[] bad = new[] { ':', '\\', '/', '?', '*', '[', ']' };
            for (int i = 0; i < bad.Length; i++) s = s.Replace(bad[i], ' ');
            s = s.Trim();
            if (s.Length == 0) s = fallback;
            if (s.Length > 31) s = s.Substring(0, 31).Trim();
            return s;
        }

        private static string XmlEscape(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            var sb = new StringBuilder(input.Length + 16);
            for (int i = 0; i < input.Length; i++)
            {
                char ch = input[i];
                if (ch < 0x20 && ch != '\t' && ch != '\n' && ch != '\r') continue;
                if (ch == '&') sb.Append("&amp;");
                else if (ch == '<') sb.Append("&lt;");
                else if (ch == '>') sb.Append("&gt;");
                else if (ch == '"') sb.Append("&quot;");
                else if (ch == '\'') sb.Append("&apos;");
                else sb.Append(ch);
            }
            return sb.ToString();
        }
    }
}

