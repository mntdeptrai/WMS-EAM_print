using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Web.Script.Serialization;
using System.Xml;

namespace WmsNative
{
    public class PrintDataRow
    {
        public bool Selected { get; set; }
        public int Copies { get; set; }
        public Dictionary<string, string> Values { get; set; }

        public PrintDataRow()
        {
            Selected = true;
            Copies = 1;
            Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public class PrintTableData
    {
        public string SourceTitle { get; set; }
        public List<string> Columns { get; set; }
        public List<PrintDataRow> Rows { get; set; }

        public PrintTableData()
        {
            SourceTitle = "";
            Columns = new List<string>();
            Rows = new List<PrintDataRow>();
        }
    }

    public class InboundReceiptOption
    {
        public string Id { get; set; }
        public string Code { get; set; }
        public string SupplierName { get; set; }
        public string CreatedAt { get; set; }
        public int TotalItems { get; set; }
        public Dictionary<string, object> Raw { get; set; }

        public override string ToString()
        {
            string sup = string.IsNullOrEmpty(SupplierName) ? "" : (" - " + SupplierName);
            return Code + sup + " (" + TotalItems + " SP)";
        }
    }

    public static class LabelDataLoader
    {
        private static JavaScriptSerializer Serializer
        {
            get { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }
        }

        public static PrintTableData LoadFromItems()
        {
            var table = new PrintTableData
            {
                SourceTitle = "Danh mục sản phẩm",
                Columns = new List<string> { "sku", "name", "barcode", "unit", "retail_price", "cost_price" }
            };

            var items = ApiClient.Instance.GetItems();
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                string sku = GetStr(it, "sku");
                string barcode = GetStr(it, "barcode");
                if (string.IsNullOrEmpty(barcode)) barcode = sku;

                var row = new PrintDataRow { Selected = false, Copies = 1 };
                row.Values["sku"] = sku;
                row.Values["name"] = GetStr(it, "name");
                row.Values["barcode"] = barcode;
                row.Values["unit"] = string.IsNullOrEmpty(GetStr(it, "unit")) ? "Cái" : GetStr(it, "unit");
                row.Values["retail_price"] = FormatMoney(GetDecimal(it, "retail_price"));
                row.Values["cost_price"] = FormatMoney(GetDecimal(it, "cost_price"));
                table.Rows.Add(row);
            }
            return table;
        }

        public static PrintTableData LoadFromAssets()
        {
            var table = new PrintTableData
            {
                SourceTitle = "Tài sản / Thẻ RFID EPC",
                Columns = new List<string> { "rfid_epc", "sku", "name", "serial_number", "code", "status", "inbound_receipt_code", "retail_price" }
            };

            var items = ApiClient.Instance.GetItems();
            var itemMap = BuildItemMap(items);
            var assets = ApiClient.Instance.GetAssets();

            for (int i = 0; i < assets.Count; i++)
            {
                var a = assets[i];
                string itemId = GetStr(a, "item_id");
                Dictionary<string, object> itemInfo = null;
                if (!string.IsNullOrEmpty(itemId)) itemMap.TryGetValue(itemId, out itemInfo);

                string sku = GetStr(a, "sku");
                if (string.IsNullOrEmpty(sku) && itemInfo != null) sku = GetStr(itemInfo, "sku");
                string name = GetStr(a, "name");
                if (string.IsNullOrEmpty(name) && itemInfo != null) name = GetStr(itemInfo, "name");
                string price = itemInfo != null ? FormatMoney(GetDecimal(itemInfo, "retail_price")) : "0";
                string barcode = itemInfo != null ? GetStr(itemInfo, "barcode") : "";
                if (string.IsNullOrEmpty(barcode)) barcode = sku;

                var row = new PrintDataRow { Selected = false, Copies = 1 };
                row.Values["rfid_epc"] = GetStr(a, "rfid_epc");
                row.Values["sku"] = sku;
                row.Values["barcode"] = barcode;
                row.Values["name"] = name;
                row.Values["serial_number"] = GetStr(a, "serial_number");
                row.Values["code"] = GetStr(a, "code");
                row.Values["status"] = GetStr(a, "status");
                row.Values["inbound_receipt_code"] = GetStr(a, "inbound_receipt_code");
                row.Values["retail_price"] = price;
                table.Rows.Add(row);
            }
            return table;
        }

        public static List<InboundReceiptOption> LoadInboundReceiptOptions()
        {
            var result = new List<InboundReceiptOption>();
            var receipts = ApiClient.Instance.GetInboundReceipts();
            for (int i = 0; i < receipts.Count; i++)
            {
                var r = receipts[i];
                result.Add(new InboundReceiptOption
                {
                    Id = GetStr(r, "id"),
                    Code = GetStr(r, "code"),
                    SupplierName = GetStr(r, "supplier_name"),
                    CreatedAt = GetStr(r, "created_at"),
                    TotalItems = GetInt(r, "total_items", 0),
                    Raw = r
                });
            }
            return result;
        }

        public static PrintTableData BuildRowsFromInboundReceipt(InboundReceiptOption receipt)
        {
            var table = new PrintTableData
            {
                SourceTitle = receipt != null ? ("Phiếu nhập " + receipt.Code) : "Phiếu nhập kho",
                Columns = new List<string> { "sku", "name", "rfid_epc", "bin_code", "quantity", "receipt_code", "supplier_name", "retail_price", "unit" }
            };
            if (receipt == null || receipt.Raw == null) return table;

            var items = ApiClient.Instance.GetItems();
            var itemMap = BuildItemMap(items);

            object rawItemsObj;
            if (!receipt.Raw.TryGetValue("items", out rawItemsObj) || rawItemsObj == null) return table;

            var rawList = rawItemsObj as System.Collections.IEnumerable;
            if (rawList == null) return table;

            foreach (object obj in rawList)
            {
                var line = obj as Dictionary<string, object>;
                if (line == null) continue;

                string itemId = GetStr(line, "item_id");
                Dictionary<string, object> itemInfo = null;
                if (!string.IsNullOrEmpty(itemId)) itemMap.TryGetValue(itemId, out itemInfo);

                string sku = GetStr(line, "sku");
                if (string.IsNullOrEmpty(sku) && itemInfo != null) sku = GetStr(itemInfo, "sku");
                string name = GetStr(line, "name");
                if (string.IsNullOrEmpty(name) && itemInfo != null) name = GetStr(itemInfo, "name");
                string barcode = itemInfo != null ? GetStr(itemInfo, "barcode") : "";
                if (string.IsNullOrEmpty(barcode)) barcode = sku;
                string price = itemInfo != null ? FormatMoney(GetDecimal(itemInfo, "retail_price")) : "0";
                string unit = itemInfo != null && !string.IsNullOrEmpty(GetStr(itemInfo, "unit")) ? GetStr(itemInfo, "unit") : "Cái";
                string binCode = GetStr(line, "bin_code");
                int qty = Math.Max(1, GetInt(line, "quantity", 1));
                string epcsJson = GetStr(line, "epcs_json");

                var epcs = ParseStringListJson(epcsJson);
                if (epcs.Count > 0)
                {
                    for (int e = 0; e < epcs.Count; e++)
                    {
                        var row = new PrintDataRow { Selected = true, Copies = 1 };
                        row.Values["sku"] = sku;
                        row.Values["barcode"] = barcode;
                        row.Values["name"] = name;
                        row.Values["rfid_epc"] = epcs[e];
                        row.Values["bin_code"] = binCode;
                        row.Values["quantity"] = "1";
                        row.Values["receipt_code"] = receipt.Code;
                        row.Values["supplier_name"] = receipt.SupplierName;
                        row.Values["retail_price"] = price;
                        row.Values["unit"] = unit;
                        table.Rows.Add(row);
                    }
                }
                else
                {
                    var row = new PrintDataRow { Selected = true, Copies = qty };
                    row.Values["sku"] = sku;
                    row.Values["barcode"] = barcode;
                    row.Values["name"] = name;
                    row.Values["rfid_epc"] = "";
                    row.Values["bin_code"] = binCode;
                    row.Values["quantity"] = qty.ToString(CultureInfo.InvariantCulture);
                    row.Values["receipt_code"] = receipt.Code;
                    row.Values["supplier_name"] = receipt.SupplierName;
                    row.Values["retail_price"] = price;
                    row.Values["unit"] = unit;
                    table.Rows.Add(row);
                }
            }

            return table;
        }

        public static PrintTableData LoadFromFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                throw new FileNotFoundException("Không tìm thấy tệp dữ liệu.", filePath);

            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            List<List<string>> rawRows;
            if (ext == ".csv" || ext == ".txt")
            {
                rawRows = ReadCsvRawRows(filePath);
            }
            else if (ext == ".xlsx")
            {
                rawRows = ReadXlsxRawRows(filePath);
            }
            else
            {
                throw new NotSupportedException("Chỉ hỗ trợ tệp .csv và .xlsx (định dạng hiện tại: " + ext + ")");
            }

            return BuildTableFromRawRows(Path.GetFileName(filePath), rawRows);
        }

        private static PrintTableData BuildTableFromRawRows(string title, List<List<string>> rawRows)
        {
            var table = new PrintTableData { SourceTitle = title };
            if (rawRows == null || rawRows.Count == 0) return table;

            var header = rawRows[0];
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int c = 0; c < header.Count; c++)
            {
                string colName = (header[c] ?? "").Trim();
                if (string.IsNullOrEmpty(colName)) colName = "col_" + (c + 1);
                string uniqueName = colName;
                int suffix = 2;
                while (used.Contains(uniqueName))
                {
                    uniqueName = colName + "_" + suffix;
                    suffix++;
                }
                used.Add(uniqueName);
                table.Columns.Add(uniqueName);
            }

            int copiesColIdx = -1;
            for (int c = 0; c < table.Columns.Count; c++)
            {
                string low = table.Columns[c].Trim().ToLowerInvariant();
                if (low == "copies" || low == "so_luong" || low == "số lượng" || low == "sl" || low == "qty" || low == "quantity")
                {
                    copiesColIdx = c;
                    break;
                }
            }

            for (int r = 1; r < rawRows.Count; r++)
            {
                var raw = rawRows[r];
                bool allEmpty = true;
                for (int c = 0; c < raw.Count; c++)
                {
                    if (!string.IsNullOrEmpty((raw[c] ?? "").Trim())) { allEmpty = false; break; }
                }
                if (allEmpty) continue;

                var row = new PrintDataRow { Selected = true, Copies = 1 };
                for (int c = 0; c < table.Columns.Count; c++)
                {
                    string val = c < raw.Count ? (raw[c] ?? "").Trim() : "";
                    row.Values[table.Columns[c]] = val;
                }

                if (copiesColIdx >= 0 && copiesColIdx < raw.Count)
                {
                    int parsed;
                    if (int.TryParse((raw[copiesColIdx] ?? "").Trim(), out parsed) && parsed >= 1 && parsed <= 1000)
                    {
                        row.Copies = parsed;
                    }
                }
                table.Rows.Add(row);
            }

            return table;
        }

        private static List<List<string>> ReadCsvRawRows(string filePath)
        {
            var rows = new List<List<string>>();
            using (var reader = new StreamReader(filePath, Encoding.UTF8, true))
            {
                string line;
                char sep = ',';
                bool sepDetected = false;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrEmpty(line.Trim())) continue;
                    if (!sepDetected)
                    {
                        if (line.IndexOf(';') >= 0 && line.IndexOf(',') < 0) sep = ';';
                        else if (line.IndexOf('\t') >= 0 && line.IndexOf(',') < 0) sep = '\t';
                        sepDetected = true;
                    }
                    rows.Add(ParseCsvLine(line, sep));
                }
            }
            return rows;
        }

        private static List<string> ParseCsvLine(string line, char sep)
        {
            var result = new List<string>();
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

        private static List<List<string>> ReadXlsxRawRows(string filePath)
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
                                var sb = new StringBuilder();
                                using (var sub = reader.ReadSubtree())
                                {
                                    while (sub.Read())
                                    {
                                        if (sub.NodeType == XmlNodeType.Element && sub.Name == "t")
                                        {
                                            sb.Append(sub.ReadElementContentAsString());
                                        }
                                    }
                                }
                                sharedStrings.Add(sb.ToString());
                            }
                        }
                    }
                }

                var sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml");
                if (sheetEntry == null)
                {
                    foreach (var entry in zip.Entries)
                    {
                        if (entry.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase) &&
                            entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                        {
                            sheetEntry = entry;
                            break;
                        }
                    }
                }
                if (sheetEntry == null)
                    throw new InvalidDataException("Không tìm thấy sheet dữ liệu trong tệp Excel.");

                using (var stream = sheetEntry.Open())
                using (var reader = XmlReader.Create(stream))
                {
                    List<string> currentRow = null;
                    while (reader.Read())
                    {
                        if (reader.NodeType == XmlNodeType.Element && reader.Name == "row")
                        {
                            currentRow = new List<string>();
                            rows.Add(currentRow);
                        }
                        else if (reader.NodeType == XmlNodeType.Element && reader.Name == "c" && currentRow != null)
                        {
                            string rAttr = reader.GetAttribute("r") ?? "";
                            string tAttr = reader.GetAttribute("t") ?? "";
                            int colIdx = ColumnRefToIndex(rAttr);
                            while (currentRow.Count <= colIdx) currentRow.Add("");

                            string val = "";
                            using (var sub = reader.ReadSubtree())
                            {
                                while (sub.Read())
                                {
                                    if (sub.NodeType == XmlNodeType.Element && (sub.Name == "v" || sub.Name == "t"))
                                    {
                                        val = sub.ReadElementContentAsString();
                                    }
                                }
                            }

                            if (tAttr == "s")
                            {
                                int ssIdx;
                                if (int.TryParse(val, out ssIdx) && ssIdx >= 0 && ssIdx < sharedStrings.Count)
                                {
                                    val = sharedStrings[ssIdx];
                                }
                            }
                            currentRow[colIdx] = val;
                        }
                    }
                }
            }

            return rows;
        }

        private static int ColumnRefToIndex(string cellRef)
        {
            if (string.IsNullOrEmpty(cellRef)) return 0;
            int col = 0;
            for (int i = 0; i < cellRef.Length; i++)
            {
                char c = cellRef[i];
                if (c >= 'A' && c <= 'Z') col = col * 26 + (c - 'A' + 1);
                else if (c >= 'a' && c <= 'z') col = col * 26 + (c - 'a' + 1);
                else break;
            }
            return col > 0 ? col - 1 : 0;
        }

        private static Dictionary<string, Dictionary<string, object>> BuildItemMap(List<Dictionary<string, object>> items)
        {
            var map = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            if (items == null) return map;
            for (int i = 0; i < items.Count; i++)
            {
                string id = GetStr(items[i], "id");
                if (!string.IsNullOrEmpty(id)) map[id] = items[i];
            }
            return map;
        }

        private static List<string> ParseStringListJson(string json)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(json) || json.Trim() == "[]") return list;
            try
            {
                var arr = Serializer.Deserialize<string[]>(json);
                if (arr != null)
                {
                    for (int i = 0; i < arr.Length; i++)
                    {
                        if (!string.IsNullOrEmpty(arr[i])) list.Add(arr[i].Trim());
                    }
                }
            }
            catch
            {
            }
            return list;
        }

        private static string GetStr(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return "";
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return "";
            return Convert.ToString(val, CultureInfo.InvariantCulture) ?? "";
        }

        private static int GetInt(Dictionary<string, object> dict, string key, int defVal)
        {
            if (dict == null) return defVal;
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return defVal;
            try { return Convert.ToInt32(val, CultureInfo.InvariantCulture); }
            catch { return defVal; }
        }

        private static decimal GetDecimal(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return 0m;
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return 0m;
            try { return Convert.ToDecimal(val, CultureInfo.InvariantCulture); }
            catch { return 0m; }
        }

        private static string FormatMoney(decimal amount)
        {
            return Math.Round(amount, 0).ToString("#,##0", CultureInfo.InvariantCulture);
        }
    }
}
