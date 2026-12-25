using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using OpenFileDialog = System.Windows.Forms.OpenFileDialog;
using SaveFileDialog = System.Windows.Forms.SaveFileDialog;

namespace WmsNative
{
    public partial class MainForm : Form
    {
        private void LoadPosCustomers(string selectCustomerId = null)
        {
            SafeThread.Run((state) =>
            {
                var list = ApiClient.Instance.GetCustomers();
                SafeInvoke(() =>
                {
                    if (cmbPosCustomer == null) return;
                    string targetId = selectCustomerId;
                    string prevId = cmbPosCustomer.SelectedItem != null ? cmbPosCustomer.SelectedItem.Value : "";
                    if (string.IsNullOrEmpty(targetId) && cmbPosCustomer.SelectedItem != null)
                    {
                        targetId = prevId;
                    }
                    _customerItems = list ?? new List<Dictionary<string, object>>();
                    _posUpdatingCustomers = true;
                    try
                    {
                        cmbPosCustomer.ClearItems();
                        cmbPosCustomer.Items.Add(new ComboBoxItem("", "Khách lẻ"));
                        int selectIdx = 0;
                        for (int i = 0; i < _customerItems.Count; i++)
                        {
                            var c = _customerItems[i];
                            string cid = SafeString(c, "id");
                            string ccode = SafeString(c, "code");
                            string cname = SafeString(c, "name");
                            string cphone = SafeString(c, "phone");
                            string label = (ccode.Length > 0 ? (ccode + " · ") : "") + cname + (cphone.Length > 0 ? (" (" + cphone + ")") : "");
                            cmbPosCustomer.Items.Add(new ComboBoxItem(cid, label));
                            if (!string.IsNullOrEmpty(targetId) && string.Equals(cid, targetId, StringComparison.OrdinalIgnoreCase))
                            {
                                selectIdx = cmbPosCustomer.Items.Count - 1;
                            }
                        }
                        cmbPosCustomer.SelectedIndex = selectIdx;
                    }
                    finally
                    {
                        _posUpdatingCustomers = false;
                    }
                    string nextId = cmbPosCustomer.SelectedItem != null ? cmbPosCustomer.SelectedItem.Value : "";
                    if (!string.Equals(prevId, nextId, StringComparison.OrdinalIgnoreCase) && _posCart.Count > 0)
                    {
                        TriggerPosCouponRefresh();
                    }
                });
            });
        }

        private List<Dictionary<string, object>> BuildPosCartPayload()
        {
            var itemsList = new List<Dictionary<string, object>>(_posCart.Count);
            for (int i = 0; i < _posCart.Count; i++)
            {
                var item = _posCart[i];
                var qty = (int)item["quantity"];
                var price = (decimal)item["price"];
                var epcs = item.ContainsKey("epcs") ? (item["epcs"] as List<string>) : null;
                var epcsSnapshot = epcs != null ? new List<string>(epcs) : new List<string>();
                itemsList.Add(new Dictionary<string, object>
                {
                    { "item_id", item["id"] },
                    { "sku", item["sku"] },
                    { "name", item.ContainsKey("name") ? item["name"] : item["sku"] },
                    { "quantity", qty },
                    { "unit_price", price },
                    { "epcs", epcsSnapshot }
                });
            }
            return itemsList;
        }

        private void ClearPosCoupon(bool clearInput = true)
        {
            _couponValidationSeq++;
            _appliedPosCouponCode = "";
            _posCouponAutoApplied = false;
            _posDiscount = 0m;
            if (clearInput && txtPosCoupon != null) txtPosCoupon.Text = "";
            if (btnPosApplyCoupon != null) btnPosApplyCoupon.Text = "Áp dụng";
            if (lblPosCouponInfo != null)
            {
                lblPosCouponInfo.Text = "";
                lblPosCouponInfo.Visible = false;
            }
            UpdatePosSummaryNumbers();
        }

        private void UpdatePosSummaryNumbers()
        {
            decimal afterDiscount = Math.Max(0m, _posSubtotal - _posDiscount);
            decimal vatAmt = AppConfig.CalcVatAmount(afterDiscount);
            decimal finalTotal = afterDiscount + vatAmt;
            if (lblPosSubtotalAmount != null) lblPosSubtotalAmount.Text = Ui.Money(_posSubtotal);
            if (lblPosDiscountAmount != null)
            {
                lblPosDiscountAmount.Text = _posDiscount > 0m ? ("-" + Ui.Money(_posDiscount)) : Ui.Money(0m);
                lblPosDiscountAmount.ForeColor = _posDiscount > 0m ? Theme.Success : Theme.Muted;
            }
            if (_posVatRow != null) _posVatRow.Visible = AppConfig.VatRate > 0m;
            if (lblPosVatAmount != null)
            {
                lblPosVatAmount.Text = AppConfig.VatRate > 0m
                    ? ("+" + Ui.Money(vatAmt) + " (" + AppConfig.VatRate.ToString("0.##", CultureInfo.InvariantCulture) + "%)")
                    : Ui.Money(0m);
                lblPosVatAmount.ForeColor = vatAmt > 0m ? Theme.Ink : Theme.Muted;
            }
            if (lblPosTotalAmount != null) lblPosTotalAmount.Text = Ui.Money(finalTotal);
            RefreshCustomerDisplayCart(false);
        }

        private void HandleApplyPosCoupon()
        {
            if (_posCart.Count == 0)
            {
                Notify("Giỏ hàng đang trống.", true);
                return;
            }
            string code = txtPosCoupon != null ? txtPosCoupon.Text.Trim().ToUpperInvariant() : "";
            if (string.IsNullOrEmpty(code))
            {
                Notify("Vui lòng nhập mã coupon.", true);
                return;
            }
            int seq = ++_couponValidationSeq;
            var payload = BuildPosCartPayload();
            string customerId = (cmbPosCustomer != null && cmbPosCustomer.SelectedItem != null) ? cmbPosCustomer.SelectedItem.Value : "";
            btnPosApplyCoupon.Enabled = false;
            SafeThread.Run((state) =>
            {
                Dictionary<string, object> res;
                string err;
                bool ok = ApiClient.Instance.ValidateCoupon(code, payload, customerId, out res, out err);
                SafeInvoke(() =>
                {
                    if (btnPosApplyCoupon != null) btnPosApplyCoupon.Enabled = true;
                    if (seq != _couponValidationSeq) return;
                    if (ok && res != null)
                    {
                        _appliedPosCouponCode = SafeString(res, "code", code).ToUpperInvariant();
                        _posCouponManualOverride = true;
                        _posCouponAutoApplied = false;
                        _posDiscount = SafeDecimal(res, "discount_amount");
                        if (txtPosCoupon != null) txtPosCoupon.Text = _appliedPosCouponCode;
                        if (btnPosApplyCoupon != null) btnPosApplyCoupon.Text = "Bỏ mã";
                        if (lblPosCouponInfo != null)
                        {
                            lblPosCouponInfo.Text = "Đang áp dụng " + _appliedPosCouponCode + " (-" + Ui.Money(_posDiscount) + ")";
                            lblPosCouponInfo.ForeColor = Theme.Success;
                            lblPosCouponInfo.Visible = true;
                        }
                        UpdatePosSummaryNumbers();
                        Notify("Đã áp dụng coupon " + _appliedPosCouponCode + " · Giảm " + Ui.Money(_posDiscount));
                    }
                    else
                    {
                        _appliedPosCouponCode = "";
                        _posDiscount = 0m;
                        if (btnPosApplyCoupon != null) btnPosApplyCoupon.Text = "Áp dụng";
                        if (lblPosCouponInfo != null)
                        {
                            lblPosCouponInfo.Text = string.IsNullOrEmpty(err) ? "Mã coupon không hợp lệ." : err;
                            lblPosCouponInfo.ForeColor = Theme.Danger;
                            lblPosCouponInfo.Visible = true;
                        }
                        UpdatePosSummaryNumbers();
                        Notify(string.IsNullOrEmpty(err) ? "Mã coupon không hợp lệ." : err, true);
                    }
                });
            });
        }

        private void TriggerPosCouponRefresh()
        {
            if (_posCart.Count == 0) return;
            if (_posCouponManualOverride)
            {
                if (!string.IsNullOrEmpty(_appliedPosCouponCode))
                {
                    TriggerPosCouponRevalidation();
                }
                return;
            }
            TriggerAutoBestPosCoupon();
        }

        private int _autoCouponInFlight;
        private volatile bool _autoCouponRerunNeeded;

        private void TriggerAutoBestPosCoupon()
        {
            if (_posCart.Count == 0 || _posCouponManualOverride)
            {
                _autoCouponRerunNeeded = false;
                return;
            }
            if (Interlocked.CompareExchange(ref _autoCouponInFlight, 1, 0) != 0)
            {
                _autoCouponRerunNeeded = true;
                return;
            }
            _autoCouponRerunNeeded = false;
            int seq = ++_couponValidationSeq;
            var payload = BuildPosCartPayload();
            string customerId = (cmbPosCustomer != null && cmbPosCustomer.SelectedItem != null) ? cmbPosCustomer.SelectedItem.Value : "";
            SafeThread.Run((state) =>
            {
                Dictionary<string, object> res = null;
                bool found = false;
                try
                {
                    found = ApiClient.Instance.FindBestCoupon(payload, customerId, out res);
                }
                finally
                {
                    Interlocked.Exchange(ref _autoCouponInFlight, 0);
                    SafeInvoke(() =>
                    {
                        if (_autoCouponRerunNeeded && !_posCouponManualOverride && _posCart.Count > 0)
                        {
                            _autoCouponRerunNeeded = false;
                            TriggerAutoBestPosCoupon();
                            return;
                        }
                        if (seq != _couponValidationSeq || _posCouponManualOverride || _posCart.Count == 0) return;
                        if (found && res != null)
                        {
                            string bestCode = SafeString(res, "code").Trim().ToUpperInvariant();
                            decimal bestDisc = SafeDecimal(res, "discount_amount");
                            if (!string.IsNullOrEmpty(bestCode) && bestDisc > 0m)
                            {
                                _appliedPosCouponCode = bestCode;
                                _posCouponAutoApplied = true;
                                _posDiscount = bestDisc;
                                if (txtPosCoupon != null) txtPosCoupon.Text = bestCode;
                                if (btnPosApplyCoupon != null) btnPosApplyCoupon.Text = "Bỏ mã";
                                if (lblPosCouponInfo != null)
                                {
                                    lblPosCouponInfo.Text = "Tự động áp dụng " + bestCode + " (-" + Ui.Money(bestDisc) + ")";
                                    lblPosCouponInfo.ForeColor = Theme.Success;
                                    lblPosCouponInfo.Visible = true;
                                }
                                UpdatePosSummaryNumbers();
                                return;
                            }
                        }
                        if (_posCouponAutoApplied || !string.IsNullOrEmpty(_appliedPosCouponCode))
                        {
                            _appliedPosCouponCode = "";
                            _posCouponAutoApplied = false;
                            _posDiscount = 0m;
                            if (txtPosCoupon != null) txtPosCoupon.Text = "";
                            if (btnPosApplyCoupon != null) btnPosApplyCoupon.Text = "Áp dụng";
                            if (lblPosCouponInfo != null)
                            {
                                lblPosCouponInfo.Text = "";
                                lblPosCouponInfo.Visible = false;
                            }
                            UpdatePosSummaryNumbers();
                        }
                    });
                }
            });
        }

        private void TriggerPosCouponRevalidation()
        {
            string code = _appliedPosCouponCode;
            if (string.IsNullOrEmpty(code) || _posCart.Count == 0) return;
            int seq = ++_couponValidationSeq;
            var payload = BuildPosCartPayload();
            string customerId = (cmbPosCustomer != null && cmbPosCustomer.SelectedItem != null) ? cmbPosCustomer.SelectedItem.Value : "";
            SafeThread.Run((state) =>
            {
                Dictionary<string, object> res;
                string err;
                bool ok = ApiClient.Instance.ValidateCoupon(code, payload, customerId, out res, out err);
                SafeInvoke(() =>
                {
                    if (seq != _couponValidationSeq || _appliedPosCouponCode != code) return;
                    if (ok && res != null)
                    {
                        _posDiscount = SafeDecimal(res, "discount_amount");
                        if (lblPosCouponInfo != null)
                        {
                            lblPosCouponInfo.Text = "Đang áp dụng " + _appliedPosCouponCode + " (-" + Ui.Money(_posDiscount) + ")";
                            lblPosCouponInfo.ForeColor = Theme.Success;
                            lblPosCouponInfo.Visible = true;
                        }
                        UpdatePosSummaryNumbers();
                    }
                    else
                    {
                        _appliedPosCouponCode = "";
                        _posDiscount = 0m;
                        if (btnPosApplyCoupon != null) btnPosApplyCoupon.Text = "Áp dụng";
                        if (lblPosCouponInfo != null)
                        {
                            lblPosCouponInfo.Text = "Đã gỡ mã " + code + ": " + (err ?? "không còn đủ điều kiện.");
                            lblPosCouponInfo.ForeColor = Theme.Warn;
                            lblPosCouponInfo.Visible = true;
                        }
                        UpdatePosSummaryNumbers();
                        Notify("Mã coupon " + code + " không còn đủ điều kiện: " + (err ?? ""), true);
                    }
                });
            });
        }

        private int GetInStockQuantityForSku(string sku)
        {
            if (string.IsNullOrEmpty(sku)) return 0;
            int assetInStock = 0;
            for (int i = 0; i < _assetItems.Count; i++)
            {
                var a = _assetItems[i];
                if (SafeString(a, "sku").Equals(sku, StringComparison.OrdinalIgnoreCase) &&
                    SafeString(a, "status").Equals("IN_STOCK", StringComparison.OrdinalIgnoreCase))
                {
                    assetInStock++;
                }
            }
            if (assetInStock > 0) return assetInStock;
            var matched = _catalogItems.Find(it => SafeString(it, "sku").Equals(sku, StringComparison.OrdinalIgnoreCase));
            return matched != null ? SafeInt(matched, "total_stock", 0) : 0;
        }

        private int GetSoldQuantityForSku(string sku)
        {
            if (string.IsNullOrEmpty(sku)) return 0;
            if (_posSalesOrders == null || _posSalesOrders.Count == 0) return 0;

            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            int orderSold = 0;
            for (int o = 0; o < _posSalesOrders.Count; o++)
            {
                string rawJson = SafeString(_posSalesOrders[o], "items_json", "[]");
                try
                {
                    var parsedItems = serializer.DeserializeObject(rawJson) as object[];
                    if (parsedItems != null)
                    {
                        for (int k = 0; k < parsedItems.Length; k++)
                        {
                            var oi = parsedItems[k] as Dictionary<string, object>;
                            if (oi == null) continue;
                            string itemSku = SafeString(oi, "sku");
                            if (itemSku.Equals(sku, StringComparison.OrdinalIgnoreCase))
                            {
                                orderSold += Math.Max(0, SafeInt(oi, "quantity", SafeInt(oi, "qty", 1)));
                            }
                        }
                    }
                }
                catch
                {
                }
            }
            return orderSold;
        }

        private bool ProcessPosTag(string rawTag, bool isManual = false)
        {
            if (string.IsNullOrEmpty(rawTag)) return false;
            var tags = EpcParser.ExtractEpcs(rawTag);
            if (tags.Count == 0)
            {
                var clean = rawTag.Trim().ToUpperInvariant();
                if (clean.Length > 0) tags.Add(clean);
            }

            bool modified = false;
            for (int t = 0; t < tags.Count; t++)
            {
                var tag = tags[t];
                bool isEpc = tag.Length >= 16;
                if (!isManual || isEpc)
                {
                    if (_posScannedEpcs.Contains(tag)) continue;
                }

                Dictionary<string, object> matched = null;
                var assetMatch = _assetItems.Find(a => SafeString(a, "rfid_epc").Equals(tag, StringComparison.OrdinalIgnoreCase));
                if (assetMatch != null)
                {
                    string assetStatus = SafeString(assetMatch, "status").ToUpperInvariant();
                    if (assetStatus != "IN_STOCK")
                    {
                        if (isManual)
                        {
                            Notify("Thẻ sản phẩm này đã bán hoặc đã xuất kho.", true);
                        }
                        continue;
                    }
                    var itemId = SafeString(assetMatch, "item_id");
                    var itemSku = SafeString(assetMatch, "sku");
                    matched = _catalogItems.Find(it => SafeString(it, "id") == itemId || SafeString(it, "sku").Equals(itemSku, StringComparison.OrdinalIgnoreCase));
                }
                else
                {
                    if (isEpc)
                    {
                        if (isManual)
                        {
                            Notify("Thẻ " + tag + " chưa đăng ký nhập kho.", true);
                        }
                        continue;
                    }
                    matched = _catalogItems.Find(it => SafeString(it, "sku").Equals(tag, StringComparison.OrdinalIgnoreCase) || SafeString(it, "barcode").Equals(tag, StringComparison.OrdinalIgnoreCase));
                }

                if (assetMatch == null && matched == null)
                {
                    if (isManual)
                    {
                        Notify("Mã " + tag + " chưa có trong danh mục sản phẩm.", true);
                    }
                    continue;
                }

                string finalSku = matched != null ? SafeString(matched, "sku", tag) : SafeString(assetMatch, "sku", tag);
                string finalName = matched != null ? SafeString(matched, "name", finalSku) : SafeString(assetMatch, "name", finalSku);
                decimal itemPrice = 0m;

                if (matched != null)
                {
                    if (matched.ContainsKey("selling_price") && matched["selling_price"] != null)
                    {
                        decimal.TryParse(matched["selling_price"].ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out itemPrice);
                    }
                    else if (matched.ContainsKey("retail_price") && matched["retail_price"] != null)
                    {
                        decimal.TryParse(matched["retail_price"].ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out itemPrice);
                    }
                }
                else if (assetMatch != null && assetMatch.ContainsKey("retail_price") && assetMatch["retail_price"] != null)
                {
                    decimal.TryParse(assetMatch["retail_price"].ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out itemPrice);
                }

                var existing = _posCart.Find(c => SafeString(c, "sku").Equals(finalSku, StringComparison.OrdinalIgnoreCase));
                int currentCartQty = existing != null ? (int)existing["quantity"] : 0;
                int availStock = GetInStockQuantityForSku(finalSku);
                if (availStock <= 0 || currentCartQty >= availStock)
                {
                    if (isManual)
                    {
                        Notify("Sản phẩm " + finalName + " không đủ tồn kho để bán.", true);
                    }
                    continue;
                }

                if (!isManual || isEpc)
                {
                    _posScannedEpcs.Add(tag);
                }

                if (existing != null)
                {
                    existing["quantity"] = currentCartQty + 1;
                    if (existing.ContainsKey("epcs"))
                    {
                        var epcList = existing["epcs"] as List<string>;
                        if (epcList != null && !epcList.Contains(tag)) epcList.Add(tag);
                    }
                }
                else
                {
                    _posCart.Add(new Dictionary<string, object>
                    {
                        { "id", matched != null ? SafeString(matched, "id", tag) : SafeString(assetMatch, "item_id", tag) },
                        { "sku", finalSku },
                        { "name", finalName },
                        { "quantity", 1 },
                        { "price", itemPrice },
                        { "epc", tag },
                        { "epcs", new List<string> { tag } }
                    });
                }
                modified = true;
            }

            return modified;
        }

        private void UpdatePosDisplay(bool revalidateCoupon = true)
        {
            gridPosCart.Rows.Clear();
            decimal total = 0m;
            int count = 0;

            for (int i = 0; i < _posCart.Count; i++)
            {
                var item = _posCart[i];
                var qty = (int)item["quantity"];
                var price = (decimal)item["price"];
                var itemTotal = qty * price;
                total += itemTotal;
                count += qty;
                gridPosCart.Rows.Add(i + 1, item["sku"], item["name"], qty, Ui.Money(price), Ui.Money(itemTotal));
            }

            _posSubtotal = total;
            lblPosTotalItems.Text = count.ToString(CultureInfo.InvariantCulture);

            if (_posCart.Count == 0)
            {
                _posCouponManualOverride = false;
                ClearPosCoupon(true);
            }
            else
            {
                UpdatePosSummaryNumbers();
                if (revalidateCoupon)
                {
                    TriggerPosCouponRefresh();
                }
            }
        }

        private void HandlePosCheckout()
        {
            if (_posCart.Count == 0)
            {
                Notify("Giỏ hàng đang trống.", true);
                return;
            }
            ShowSalesBillPreviewDialog(BuildDraftBillData(), true, true);
        }

        private void ExecutePosCheckout()
        {
            if (_posCart.Count == 0)
            {
                Notify("Giỏ hàng đang trống.", true);
                return;
            }

            string customerId = (cmbPosCustomer != null && cmbPosCustomer.SelectedItem != null) ? cmbPosCustomer.SelectedItem.Value : "";
            string customerName = "Khách lẻ";
            string customerCode = "";
            string customerPhone = "";
            if (!string.IsNullOrEmpty(customerId))
            {
                var matchedCust = _customerItems.Find(x => SafeString(x, "id").Equals(customerId, StringComparison.OrdinalIgnoreCase));
                if (matchedCust != null)
                {
                    string cName = SafeString(matchedCust, "name").Trim();
                    if (!string.IsNullOrEmpty(cName)) customerName = cName;
                    customerCode = SafeString(matchedCust, "code").Trim();
                    customerPhone = SafeString(matchedCust, "phone").Trim();
                }
            }

            var itemsList = BuildPosCartPayload();
            decimal subtotalSnap = _posSubtotal;
            decimal discountSnap = _posDiscount;
            decimal vatPctSnap = AppConfig.VatRate;
            decimal afterDiscSnap = Math.Max(0m, subtotalSnap - discountSnap);
            decimal vatAmtSnap = AppConfig.CalcVatAmount(afterDiscSnap);
            string couponSnap = _appliedPosCouponCode;
            decimal payableTotal = afterDiscSnap + vatAmtSnap;
            int lines = _posCart.Count;
            int totalQtySnap = 0;
            for (int i = 0; i < _posCart.Count; i++) totalQtySnap += (int)_posCart[i]["quantity"];

            string accountId = SafeString(_currentAccount, "id");
            string salespersonName = SafeString(_currentAccount, "full_name", SafeString(_currentAccount, "username"));

            if (_posCheckoutBusy) return;
            _posCheckoutBusy = true;
            UseWaitCursor = true;
            SafeThread.Run((checkoutState) =>
            {
                Dictionary<string, object> checkoutRes = null;
                string err = "";
                bool checkoutOk = false;
                try
                {
                    checkoutOk = ApiClient.Instance.PosCheckout(itemsList, payableTotal, customerId, customerName, couponSnap, accountId, salespersonName, out checkoutRes, out err);
                }
                catch (Exception ex)
                {
                    err = ex.Message;
                }
                SafeInvoke(() =>
                {
                    _posCheckoutBusy = false;
                    UseWaitCursor = false;
                    if (checkoutOk)
                    {
                        decimal finalPaid = checkoutRes != null && checkoutRes.ContainsKey("total_amount") ? SafeDecimal(checkoutRes, "total_amount") : payableTotal;
                        string billCode = checkoutRes != null && checkoutRes.ContainsKey("order_code") ? SafeString(checkoutRes, "order_code") : ("POS-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
                        string billTime = checkoutRes != null && checkoutRes.ContainsKey("created_at") ? SafeString(checkoutRes, "created_at") : DateTime.Now.ToString("s");
                        string billSeller = checkoutRes != null && checkoutRes.ContainsKey("salesperson_name") && !string.IsNullOrEmpty(SafeString(checkoutRes, "salesperson_name"))
                            ? SafeString(checkoutRes, "salesperson_name")
                            : salespersonName;
                        decimal billSub = checkoutRes != null && checkoutRes.ContainsKey("subtotal_amount") ? SafeDecimal(checkoutRes, "subtotal_amount") : subtotalSnap;
                        decimal billDisc = checkoutRes != null && checkoutRes.ContainsKey("discount_amount") ? SafeDecimal(checkoutRes, "discount_amount") : discountSnap;
                        decimal billVatPct = checkoutRes != null && checkoutRes.ContainsKey("vat_percent") ? SafeDecimal(checkoutRes, "vat_percent") : vatPctSnap;
                        decimal billVatAmt = checkoutRes != null && checkoutRes.ContainsKey("vat_amount") ? SafeDecimal(checkoutRes, "vat_amount") : vatAmtSnap;
                        string billCust = checkoutRes != null && checkoutRes.ContainsKey("customer_name") && !string.IsNullOrEmpty(SafeString(checkoutRes, "customer_name"))
                            ? SafeString(checkoutRes, "customer_name")
                            : customerName;
                        string billCoupon = checkoutRes != null && checkoutRes.ContainsKey("coupon_code") ? SafeString(checkoutRes, "coupon_code") : couponSnap;

                        var billData = new Dictionary<string, object>
                        {
                            { "order_code", billCode },
                            { "code", billCode },
                            { "salesperson_name", billSeller },
                            { "customer_name", billCust },
                            { "coupon_code", billCoupon },
                            { "subtotal_amount", billSub },
                            { "discount_amount", billDisc },
                            { "vat_percent", billVatPct },
                            { "vat_amount", billVatAmt },
                            { "total_amount", finalPaid },
                            { "total_items", totalQtySnap },
                            { "created_at", billTime },
                            { "items", itemsList }
                        };

                        Notify("Đã thanh toán " + lines + " dòng hàng · " + Ui.Money(finalPaid));
                        var activeChannel = SalesChannelManager.Instance.ActiveClient;
                        if (activeChannel != null && activeChannel.IsConfigured)
                        {
                            string pushCode = billCode;
                            string pushCustCode = customerCode;
                            string pushCustName = billCust;
                            string pushCustPhone = customerPhone;
                            decimal pushDisc = billDisc;
                            decimal pushPaid = finalPaid;
                            var pushItems = new List<Dictionary<string, object>>(itemsList);
                            string channelLabel = activeChannel.DisplayName;
                            string currentSellerName = SafeString(_currentAccount, "full_name", SafeString(_currentAccount, "username"));
                            SafeThread.Run((pushState) =>
                            {
                                string extInvCode;
                                string pushErr;
                                if (activeChannel.PushSalesInvoice(pushCode, pushCustCode, pushCustName, pushCustPhone, pushDisc, pushPaid, pushItems, out extInvCode, out pushErr, currentSellerName))
                                {
                                    SafeInvoke(() => Notify("Đã đồng bộ hóa đơn " + channelLabel + ": " + (string.IsNullOrEmpty(extInvCode) ? pushCode : extInvCode)));
                                }
                                else
                                {
                                    SafeInvoke(() => Notify("Lỗi đẩy " + channelLabel + ": " + pushErr, true));
                                }
                            });
                        }
                        _customerDisplayCheckoutActive = true;
                        try
                        {
                            var soldEpcs = new List<string>();
                            for (int i = 0; i < itemsList.Count; i++)
                            {
                                var it = itemsList[i];
                                if (it.ContainsKey("epcs") && it["epcs"] is List<string>)
                                {
                                    soldEpcs.AddRange((List<string>)it["epcs"]);
                                }
                                else if (it.ContainsKey("epc") && it["epc"] != null)
                                {
                                    string oneEpc = it["epc"].ToString().Trim();
                                    if (!string.IsNullOrEmpty(oneEpc)) soldEpcs.Add(oneEpc);
                                }
                            }
                            ApplyOptimisticAssetStatus(soldEpcs, "SOLD", null, null, null);
                            _posCart.Clear();
                            _posScannedEpcs.Clear();
                            _posCouponManualOverride = false;
                            ClearPosCoupon(true);
                            UpdatePosDisplay(false);
                        }
                        finally
                        {
                            _customerDisplayCheckoutActive = false;
                        }
                        ShowCustomerPaid(billData);
                        LoadCatalogData();
                        ShowSalesBillPreviewDialog(billData, false);
                    }
                    else
                    {
                        Notify(string.IsNullOrEmpty(err) ? "Không thể thanh toán. Kiểm tra kết nối máy chủ." : err, true);
                    }
                });
            });
        }

        private Dictionary<string, object> BuildDraftBillData()
        {
            string customerId = (cmbPosCustomer != null && cmbPosCustomer.SelectedItem != null) ? cmbPosCustomer.SelectedItem.Value : "";
            string customerName = "Khách lẻ";
            string customerCode = "";
            string customerPhone = "";
            if (!string.IsNullOrEmpty(customerId))
            {
                var matchedCust = _customerItems.Find(x => SafeString(x, "id").Equals(customerId, StringComparison.OrdinalIgnoreCase));
                if (matchedCust != null)
                {
                    string cName = SafeString(matchedCust, "name").Trim();
                    if (!string.IsNullOrEmpty(cName)) customerName = cName;
                    customerCode = SafeString(matchedCust, "code").Trim();
                    customerPhone = SafeString(matchedCust, "phone").Trim();
                }
            }
            int totalQty = 0;
            for (int i = 0; i < _posCart.Count; i++) totalQty += (int)_posCart[i]["quantity"];
            string sellerName = SafeString(_currentAccount, "full_name", SafeString(_currentAccount, "username"));
            decimal afterDisc = Math.Max(0m, _posSubtotal - _posDiscount);
            decimal vatAmt = AppConfig.CalcVatAmount(afterDisc);
            decimal finalTotal = afterDisc + vatAmt;
            return new Dictionary<string, object>
            {
                { "order_code", "(TẠM TÍNH)" },
                { "code", "(TẠM TÍNH)" },
                { "salesperson_name", sellerName },
                { "customer_name", customerName },
                { "coupon_code", _appliedPosCouponCode ?? "" },
                { "subtotal_amount", _posSubtotal },
                { "discount_amount", _posDiscount },
                { "vat_percent", AppConfig.VatRate },
                { "vat_amount", vatAmt },
                { "total_amount", finalTotal },
                { "total_items", totalQty },
                { "created_at", DateTime.Now.ToString("s") },
                { "items", BuildPosCartPayload() }
            };
        }

        private static List<Dictionary<string, object>> ExtractBillItems(Dictionary<string, object> bill)
        {
            var items = new List<Dictionary<string, object>>();
            if (bill == null) return items;
            if (bill.ContainsKey("items"))
            {
                if (bill["items"] is List<Dictionary<string, object>>)
                {
                    return (List<Dictionary<string, object>>)bill["items"];
                }
                if (bill["items"] is object[])
                {
                    var arr = (object[])bill["items"];
                    for (int i = 0; i < arr.Length; i++)
                    {
                        var d = arr[i] as Dictionary<string, object>;
                        if (d != null) items.Add(d);
                    }
                    if (items.Count > 0) return items;
                }
            }
            string itemsJson = SafeString(bill, "items_json", "[]");
            if (!string.IsNullOrEmpty(itemsJson) && itemsJson != "[]")
            {
                try
                {
                    var parsed = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(itemsJson) as object[];
                    if (parsed != null)
                    {
                        for (int i = 0; i < parsed.Length; i++)
                        {
                            var d = parsed[i] as Dictionary<string, object>;
                            if (d != null) items.Add(d);
                        }
                    }
                }
                catch
                {
                }
            }
            return items;
        }

        private bool ProcessReturnTag(string rawTag, bool isManual = false)
        {
            if (string.IsNullOrEmpty(rawTag)) return false;
            var tags = EpcParser.ExtractEpcs(rawTag);
            if (tags.Count == 0)
            {
                var clean = rawTag.Trim().ToUpperInvariant();
                if (clean.Length > 0) tags.Add(clean);
            }

            bool modified = false;
            string rejectedUnsoldName = null;
            for (int t = 0; t < tags.Count; t++)
            {
                var tag = tags[t];
                bool isEpc = tag.Length >= 16;
                if (!isManual || isEpc)
                {
                    if (_returnScannedEpcs.Contains(tag)) continue;
                }

                Dictionary<string, object> matched = null;
                var assetMatch = _assetItems.Find(a => SafeString(a, "rfid_epc").Equals(tag, StringComparison.OrdinalIgnoreCase));
                if (assetMatch != null)
                {
                    string assetStatus = SafeString(assetMatch, "status").ToUpperInvariant();
                    if (assetStatus != "SOLD")
                    {
                        rejectedUnsoldName = SafeString(assetMatch, "name", SafeString(assetMatch, "sku", tag));
                        continue;
                    }
                    var itemId = SafeString(assetMatch, "item_id");
                    var itemSku = SafeString(assetMatch, "sku");
                    matched = _catalogItems.Find(it => SafeString(it, "id") == itemId || SafeString(it, "sku").Equals(itemSku, StringComparison.OrdinalIgnoreCase));
                }
                else
                {
                    if (isEpc)
                    {
                        continue;
                    }
                    matched = _catalogItems.Find(it => SafeString(it, "sku").Equals(tag, StringComparison.OrdinalIgnoreCase) || SafeString(it, "barcode").Equals(tag, StringComparison.OrdinalIgnoreCase));
                }

                if (assetMatch == null && matched == null)
                {
                    if (isManual)
                    {
                        Notify("Mã " + tag + " chưa có trong danh mục sản phẩm.", true);
                    }
                    continue;
                }

                string finalSku = matched != null ? SafeString(matched, "sku", tag) : SafeString(assetMatch, "sku", tag);
                string finalName = matched != null ? SafeString(matched, "name", finalSku) : SafeString(assetMatch, "name", finalSku);
                int soldQty = GetSoldQuantityForSku(finalSku);
                if (soldQty <= 0)
                {
                    rejectedUnsoldName = finalName;
                    continue;
                }

                var existing = _returnCart.Find(c => SafeString(c, "sku").Equals(finalSku, StringComparison.OrdinalIgnoreCase));
                int currentReturnQty = existing != null ? (int)existing["quantity"] : 0;
                if (currentReturnQty >= soldQty)
                {
                    if (isManual || (DateTime.Now - _lastReturnRejectNotify).TotalSeconds >= 2.5)
                    {
                        _lastReturnRejectNotify = DateTime.Now;
                        Notify("Chỉ có thể hoàn tối đa số lượng đã bán (" + soldQty + ") của " + finalName + ".", true);
                    }
                    continue;
                }

                decimal itemPrice = 0m;
                if (matched != null)
                {
                    if (matched.ContainsKey("selling_price") && matched["selling_price"] != null)
                    {
                        decimal.TryParse(matched["selling_price"].ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out itemPrice);
                    }
                    else if (matched.ContainsKey("retail_price") && matched["retail_price"] != null)
                    {
                        decimal.TryParse(matched["retail_price"].ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out itemPrice);
                    }
                }
                else if (assetMatch != null && assetMatch.ContainsKey("retail_price") && assetMatch["retail_price"] != null)
                {
                    decimal.TryParse(assetMatch["retail_price"].ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out itemPrice);
                }

                if (!isManual || isEpc)
                {
                    _returnScannedEpcs.Add(tag);
                }

                if (existing != null)
                {
                    existing["quantity"] = currentReturnQty + 1;
                    if (existing.ContainsKey("epcs"))
                    {
                        var epcList = existing["epcs"] as List<string>;
                        if (epcList != null && !epcList.Contains(tag)) epcList.Add(tag);
                    }
                }
                else
                {
                    _returnCart.Add(new Dictionary<string, object>
                    {
                        { "id", matched != null ? SafeString(matched, "id", tag) : SafeString(assetMatch, "item_id", tag) },
                        { "sku", finalSku },
                        { "name", finalName },
                        { "quantity", 1 },
                        { "price", itemPrice },
                        { "epc", tag },
                        { "epcs", new List<string> { tag } }
                    });
                }
                modified = true;
            }

            if (!modified && !string.IsNullOrEmpty(rejectedUnsoldName))
            {
                if (isManual || (DateTime.Now - _lastReturnRejectNotify).TotalSeconds >= 2.5)
                {
                    _lastReturnRejectNotify = DateTime.Now;
                    Notify("Sản phẩm " + rejectedUnsoldName + " chưa bán (đang tồn kho), không thể hoàn hàng.", true);
                }
            }

            return modified;
        }

        private void UpdateReturnDisplay()
        {
            gridReturnCart.Rows.Clear();
            decimal total = 0;
            int count = 0;

            for (int i = 0; i < _returnCart.Count; i++)
            {
                var item = _returnCart[i];
                var qty = (int)item["quantity"];
                var price = (decimal)item["price"];
                var itemTotal = qty * price;
                total += itemTotal;
                count += qty;
                gridReturnCart.Rows.Add(i + 1, item["sku"], item["name"], qty, Ui.Money(price), Ui.Money(itemTotal));
            }

            lblReturnTotalItems.Text = count.ToString(CultureInfo.InvariantCulture);
            lblReturnTotalAmount.Text = Ui.Money(total);
        }

        private void HandlePosReturn()
        {
            if (_returnCart.Count == 0)
            {
                Notify("Danh sách hoàn hàng đang trống.", true);
                return;
            }
            decimal total = 0;
            int totalQty = 0;
            var itemsList = new List<Dictionary<string, object>>();

            foreach (var item in _returnCart)
            {
                var qty = (int)item["quantity"];
                var price = (decimal)item["price"];
                total += (qty * price);
                totalQty += qty;
                var epcs = item.ContainsKey("epcs") ? (item["epcs"] as List<string>) : null;
                var epcsSnapshot = epcs != null ? new List<string>(epcs) : new List<string>();
                itemsList.Add(new Dictionary<string, object>
                {
                    { "item_id", item["id"] },
                    { "sku", item["sku"] },
                    { "name", item.ContainsKey("name") ? item["name"] : item["sku"] },
                    { "quantity", qty },
                    { "unit_price", price },
                    { "epcs", epcsSnapshot }
                });
            }

            string reason;
            if (!ShowReturnConfirmDialog(totalQty, total, out reason))
            {
                return;
            }

            string accountId = SafeString(_currentAccount, "id");
            string salespersonName = SafeString(_currentAccount, "full_name", SafeString(_currentAccount, "username"));
            if (_posReturnBusy) return;
            _posReturnBusy = true;
            UseWaitCursor = true;
            SafeThread.Run((returnState) =>
            {
                Dictionary<string, object> retRes = null;
                string retErr = "";
                bool returnOk = false;
                try
                {
                    returnOk = ApiClient.Instance.PosReturn(itemsList, total, reason, accountId, salespersonName, out retRes, out retErr);
                }
                catch (Exception ex)
                {
                    retErr = ex.Message;
                }
                SafeInvoke(() =>
                {
                    _posReturnBusy = false;
                    UseWaitCursor = false;
                    if (returnOk)
                    {
                        var returnedEpcs = new List<string>();
                        for (int i = 0; i < itemsList.Count; i++)
                        {
                            var it = itemsList[i];
                            if (it.ContainsKey("epcs") && it["epcs"] is List<string>)
                            {
                                returnedEpcs.AddRange((List<string>)it["epcs"]);
                            }
                        }
                        ApplyOptimisticAssetStatus(returnedEpcs, "IN_STOCK", null, null, null);
                        Notify("Đã hoàn hàng " + totalQty + " sản phẩm · " + Ui.Money(total) + " (" + reason + ")");
                        _returnCart.Clear();
                        _returnScannedEpcs.Clear();
                        UpdateReturnDisplay();
                        LoadCatalogData();
                    }
                    else
                    {
                        Notify(string.IsNullOrEmpty(retErr) ? "Không thể hoàn hàng. Kiểm tra kết nối máy chủ." : retErr, true);
                    }
                });
            });
        }

        private void HandleRemoveReturnItem()
        {
            if (gridReturnCart.SelectedRows.Count == 0)
            {
                Notify("Chọn một dòng trong danh sách hoàn hàng để xóa.", true);
                return;
            }
            int idx = gridReturnCart.SelectedRows[0].Index;
            if (idx >= 0 && idx < _returnCart.Count)
            {
                var removed = _returnCart[idx];
                if (removed.ContainsKey("epcs"))
                {
                    var epcList = removed["epcs"] as List<string>;
                    if (epcList != null)
                    {
                        for (int e = 0; e < epcList.Count; e++)
                        {
                            _returnScannedEpcs.Remove(epcList[e]);
                        }
                    }
                }
                else if (removed.ContainsKey("epc") && removed["epc"] != null)
                {
                    _returnScannedEpcs.Remove(removed["epc"].ToString());
                }
                _returnCart.RemoveAt(idx);
                UpdateReturnDisplay();
                Notify("Đã xóa " + SafeString(removed, "name", SafeString(removed, "sku")) + " khỏi phiếu hoàn hàng.");
            }
        }

        private void HandleEditReturnQuantity()
        {
            if (gridReturnCart.SelectedRows.Count == 0) return;
            int idx = gridReturnCart.SelectedRows[0].Index;
            if (idx < 0 || idx >= _returnCart.Count) return;
            var item = _returnCart[idx];
            var currentQty = (int)item["quantity"];

            var form = Ui.CreateDialog("Sửa số lượng hoàn", 440, 350);
            var txtQty = new SoftInput(null) { Placeholder = "Nhập số lượng" };
            txtQty.Text = currentQty.ToString(CultureInfo.InvariantCulture);
            txtQty.Box.KeyPress += (s, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
            };

            var stack = new VStack { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(28, 26, 28, 0), Gap = 16 };
            stack.Controls.Add(new DialogHeader("Sửa số lượng hoàn", SafeString(item, "name", SafeString(item, "sku"))));
            stack.Controls.Add(new Field("Số lượng hoàn", txtQty));

            var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null);
            btnCancel.Click += (s, e) => form.Close();
            var btnSave = new SoftButton("Cập nhật", ButtonKind.Primary, "check");
            Label err;
            var footer = DialogFooter(out err, btnSave, btnCancel);

            btnSave.Click += (s, e) =>
            {
                int newQty;
                if (!int.TryParse(txtQty.Text.Trim(), out newQty) || newQty <= 0)
                {
                    err.Text = "Số lượng phải lớn hơn 0.";
                    return;
                }
                int soldQty = GetSoldQuantityForSku(SafeString(item, "sku"));
                if (soldQty <= 0)
                {
                    err.Text = "Sản phẩm này chưa có lịch sử bán ra.";
                    return;
                }
                if (newQty > soldQty)
                {
                    err.Text = "Chỉ có thể hoàn tối đa số lượng đã bán (" + soldQty + ").";
                    return;
                }
                item["quantity"] = newQty;
                form.Close();
                UpdateReturnDisplay();
            };

            form.Controls.Add(stack);
            form.Controls.Add(footer);
            form.ShowDialog(this);
        }

        private void HandleRemoveCartItem()
        {
            if (gridPosCart.SelectedRows.Count == 0)
            {
                Notify("Chọn một dòng trong giỏ hàng để xóa.", true);
                return;
            }
            int idx = gridPosCart.SelectedRows[0].Index;
            if (idx >= 0 && idx < _posCart.Count)
            {
                var removed = _posCart[idx];
                if (removed.ContainsKey("epcs"))
                {
                    var epcList = removed["epcs"] as List<string>;
                    if (epcList != null)
                    {
                        for (int e = 0; e < epcList.Count; e++)
                        {
                            _posScannedEpcs.Remove(epcList[e]);
                        }
                    }
                }
                else if (removed.ContainsKey("epc") && removed["epc"] != null)
                {
                    _posScannedEpcs.Remove(removed["epc"].ToString());
                }
                _posCart.RemoveAt(idx);
                UpdatePosDisplay();
                Notify("Đã xóa " + SafeString(removed, "name", SafeString(removed, "sku")) + " khỏi đơn hàng.");
            }
        }

        private void HandleEditCartQuantity()
        {
            if (gridPosCart.SelectedRows.Count == 0) return;
            int idx = gridPosCart.SelectedRows[0].Index;
            if (idx < 0 || idx >= _posCart.Count) return;
            var item = _posCart[idx];
            var currentQty = (int)item["quantity"];

            var form = Ui.CreateDialog("Sửa số lượng", 440, 350);
            var txtQty = new SoftInput(null) { Placeholder = "Nhập số lượng" };
            txtQty.Text = currentQty.ToString(CultureInfo.InvariantCulture);
            txtQty.Box.KeyPress += (s, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
            };

            var stack = new VStack { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(28, 26, 28, 0), Gap = 16 };
            stack.Controls.Add(new DialogHeader("Sửa số lượng", SafeString(item, "name", SafeString(item, "sku"))));
            stack.Controls.Add(new Field("Số lượng", txtQty));

            var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null);
            btnCancel.Click += (s, e) => form.Close();
            var btnSave = new SoftButton("Cập nhật", ButtonKind.Primary, "check");
            Label err;
            var footer = DialogFooter(out err, btnSave, btnCancel);

            btnSave.Click += (s, e) =>
            {
                int newQty;
                if (!int.TryParse(txtQty.Text.Trim(), out newQty) || newQty <= 0)
                {
                    err.Text = "Số lượng phải lớn hơn 0.";
                    return;
                }
                int availStock = GetInStockQuantityForSku(SafeString(item, "sku"));
                if (availStock > 0 && newQty > availStock)
                {
                    err.Text = "Chỉ còn " + availStock + " sản phẩm tồn kho.";
                    return;
                }
                item["quantity"] = newQty;
                form.Close();
                UpdatePosDisplay();
            };

            form.Controls.Add(stack);
            form.Controls.Add(footer);
            form.ShowDialog(this);
        }

        private void ApplyOptimisticAssetStatus(IEnumerable<string> epcs, string newStatus, string itemId, string sku, string binId)
        {
            if (epcs == null || string.IsNullOrEmpty(newStatus)) return;
            Interlocked.Increment(ref _catalogLoadSeq);
            if (_assetItems == null) _assetItems = new List<Dictionary<string, object>>();
            var byEpc = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _assetItems.Count; i++)
            {
                string existingEpc = SafeString(_assetItems[i], "rfid_epc").Trim();
                if (!string.IsNullOrEmpty(existingEpc) && !byEpc.ContainsKey(existingEpc))
                {
                    byEpc[existingEpc] = _assetItems[i];
                }
            }
            foreach (var raw in epcs)
            {
                string epc = (raw ?? "").Trim().ToUpperInvariant();
                if (string.IsNullOrEmpty(epc)) continue;
                Dictionary<string, object> existing;
                if (byEpc.TryGetValue(epc, out existing))
                {
                    existing["status"] = newStatus;
                    if (!string.IsNullOrEmpty(itemId)) existing["item_id"] = itemId;
                    if (!string.IsNullOrEmpty(sku)) existing["sku"] = sku;
                    if (binId != null) existing["bin_id"] = binId;
                }
                else
                {
                    var created = new Dictionary<string, object>
                    {
                        { "rfid_epc", epc },
                        { "status", newStatus },
                        { "item_id", itemId ?? "" },
                        { "sku", sku ?? "" },
                        { "bin_id", binId ?? "" }
                    };
                    _assetItems.Add(created);
                    byEpc[epc] = created;
                }
            }
        }

        private void LoadCatalogData()
        {
            int loadSeq = Interlocked.Increment(ref _catalogLoadSeq);
            SafeThread.Run((state) =>
            {
                var items = ApiClient.Instance.GetItems();
                var assets = ApiClient.Instance.GetAssets();
                var salesOrders = ApiClient.Instance.GetSalesOrders(null, null);
                SafeInvoke(() =>
                {
                    if (loadSeq != _catalogLoadSeq) return;
                    _catalogItems = items;
                    _assetItems = assets;
                    _posSalesOrders = salesOrders ?? new List<Dictionary<string, object>>();
                    FilterCatalogData();
                    if (_returnCart.Count > 0)
                    {
                        bool changed = false;
                        for (int i = _returnCart.Count - 1; i >= 0; i--)
                        {
                            string sku = SafeString(_returnCart[i], "sku");
                            int soldQty = GetSoldQuantityForSku(sku);
                            if (soldQty <= 0)
                            {
                                _returnCart.RemoveAt(i);
                                changed = true;
                            }
                            else if ((int)_returnCart[i]["quantity"] > soldQty)
                            {
                                _returnCart[i]["quantity"] = soldQty;
                                changed = true;
                            }
                        }
                        if (changed) UpdateReturnDisplay();
                    }
                });
            });
        }

        private static string SafeString(Dictionary<string, object> dict, string key, string fallback = "")
        {
            if (dict != null && dict.ContainsKey(key) && dict[key] != null)
            {
                return dict[key].ToString();
            }
            return fallback;
        }

        private static decimal SafeDecimal(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return 0m;
            object raw = dict[key];
            if (raw is decimal) return (decimal)raw;
            if (raw is int) return (int)raw;
            if (raw is long) return (long)raw;
            if (raw is double) return Convert.ToDecimal((double)raw);
            if (raw is float) return Convert.ToDecimal((float)raw);
            decimal value = 0m;
            decimal.TryParse(raw.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out value);
            return value;
        }

        private static int SafeInt(Dictionary<string, object> dict, string key, int fallback = 0)
        {
            int value = fallback;
            if (dict != null && dict.ContainsKey(key) && dict[key] != null)
            {
                int.TryParse(dict[key].ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out value);
            }
            return value;
        }

        private void FilterCatalogData()
        {
            var q = txtCatalogSearch.Text.Trim().ToLower();
            Ui.BatchGridUpdate(gridCatalog, () =>
            {
                gridCatalog.Rows.Clear();
                for (int i = 0; i < _catalogItems.Count; i++)
                {
                    var it = _catalogItems[i];
                    var sku = SafeString(it, "sku");
                    var name = SafeString(it, "name");

                    if (q.Length > 0 && !sku.ToLower().Contains(q) && !name.ToLower().Contains(q))
                    {
                        continue;
                    }

                    string unit = SafeString(it, "unit", "Cái");
                    if (string.IsNullOrEmpty(unit)) unit = "Cái";
                    decimal retailPrice = it.ContainsKey("selling_price") ? SafeDecimal(it, "selling_price") : SafeDecimal(it, "retail_price");
                    string imageUrl = SafeString(it, "image_url");
                    int rowIndex = gridCatalog.Rows.Add(
                        gridCatalog.Rows.Count + 1,
                        ProductImageCache.Placeholder,
                        sku,
                        name,
                        unit,
                        Ui.Money(retailPrice));
                    var addedRow = gridCatalog.Rows[rowIndex];
                    addedRow.Tag = it;
                    Image thumb = ProductImageCache.GetOrFetchThumbnail(imageUrl, (loadedThumb) =>
                    {
                        SafeInvoke(() =>
                        {
                            if (gridCatalog.IsDisposed || addedRow.DataGridView != gridCatalog) return;
                            addedRow.Cells["image"].Value = loadedThumb;
                        });
                    });
                    addedRow.Cells["image"].Value = thumb;
                }
            });
        }

        private static decimal ParseMoney(string raw)
        {
            var digits = new StringBuilder();
            foreach (var c in raw ?? "")
            {
                if (char.IsDigit(c)) digits.Append(c);
            }
            decimal value = 0;
            if (digits.Length > 0) decimal.TryParse(digits.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out value);
            return value;
        }

        private void HandleEditSelectedProduct()
        {
            if (gridCatalog.SelectedRows.Count == 0)
            {
                Notify("Chọn một sản phẩm trong danh sách để sửa.", true);
                return;
            }
            var row = gridCatalog.SelectedRows[0];
            var it = row.Tag as Dictionary<string, object>;
            if (it == null)
            {
                var skuCol = gridCatalog.Columns["sku"];
                int skuIdx = skuCol != null ? skuCol.Index : 2;
                var sku = row.Cells[skuIdx].Value != null ? row.Cells[skuIdx].Value.ToString() : "";
                it = _catalogItems.Find(x => SafeString(x, "sku").Equals(sku, StringComparison.OrdinalIgnoreCase));
            }
            if (it == null)
            {
                Notify("Không tìm thấy thông tin sản phẩm.", true);
                return;
            }
            ShowEditProductDialog(it);
        }

        private void DeleteProduct(Dictionary<string, object> it)
        {
            if (it == null)
            {
                Notify("Không tìm thấy thông tin sản phẩm.", true);
                return;
            }

            var id = SafeString(it, "id");
            var name = SafeString(it, "name");
            var skuCode = SafeString(it, "sku");

            var confirm = MessageBox.Show(
                "Bạn có chắc chắn muốn xóa sản phẩm sau khỏi hệ thống?\n\n• Mã SKU: " + skuCode + "\n• Tên: " + name + "\n\nThao tác này sẽ xóa sản phẩm khỏi cơ sở dữ liệu SQLite.",
                "Xác nhận xóa sản phẩm",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (confirm == DialogResult.Yes)
            {
                if (ApiClient.Instance.DeleteItem(id))
                {
                    Notify("Đã xóa sản phẩm " + skuCode);
                    LoadCatalogData();
                }
                else
                {
                    Notify("Không thể xóa sản phẩm. Kiểm tra kết nối máy chủ.", true);
                }
            }
        }

        private void HandleDeleteSelectedProduct()
        {
            if (gridCatalog.SelectedRows.Count == 0)
            {
                Notify("Chọn một sản phẩm trong danh sách để xóa.", true);
                return;
            }
            var row = gridCatalog.SelectedRows[0];
            var it = row.Tag as Dictionary<string, object>;
            if (it == null)
            {
                var skuCol = gridCatalog.Columns["sku"];
                int skuIdx = skuCol != null ? skuCol.Index : 1;
                var sku = row.Cells[skuIdx].Value != null ? row.Cells[skuIdx].Value.ToString() : "";
                it = _catalogItems.Find(x => SafeString(x, "sku").Equals(sku, StringComparison.OrdinalIgnoreCase));
            }
            DeleteProduct(it);
        }

        private void HandleDownloadTemplate()
        {
            using (var sfd = new SaveFileDialog())
            {
                sfd.Title = "Lưu file mẫu danh mục sản phẩm";
                sfd.Filter = "Excel Workbook (*.xlsx)|*.xlsx|File CSV (*.csv)|*.csv";
                sfd.DefaultExt = "xlsx";
                sfd.AddExtension = true;
                sfd.FileName = "Mau_Nhap_San_Pham.xlsx";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        ExcelImporter.CreateSampleTemplate(sfd.FileName);
                        Notify("Đã lưu file mẫu: " + Path.GetFileName(sfd.FileName));
                    }
                    catch (Exception ex)
                    {
                        Notify("Không thể lưu file mẫu: " + ex.Message, true);
                    }
                }
            }
        }

        private void HandleImportExcel()
        {
            using (var ofd = new OpenFileDialog())
            {
                ofd.Title = "Chọn file Excel hoặc CSV chứa danh mục sản phẩm";
                ofd.Filter = "Tệp Excel & CSV (*.xlsx;*.csv)|*.xlsx;*.csv|Excel Workbook (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv|Tất cả tệp (*.*)|*.*";
                if (ofd.ShowDialog(this) != DialogResult.OK) return;

                List<Dictionary<string, object>> items;
                try
                {
                    items = ExcelImporter.LoadFromFile(ofd.FileName);
                }
                catch (Exception ex)
                {
                    Notify("Lỗi đọc file: " + ex.Message, true);
                    return;
                }

                if (items == null || items.Count == 0)
                {
                    Notify("Không tìm thấy dòng sản phẩm hợp lệ trong file.", true);
                    return;
                }

                ShowImportPreviewDialog(ofd.FileName, items);
            }
        }

        private static void SelectComboValue(SoftSelect combo, string value, int fallbackIndex)
        {
            if (combo == null || combo.Items.Count == 0) return;
            string target = value ?? "";
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (string.Equals(combo.Items[i].Value, target, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
            combo.SelectedIndex = (fallbackIndex >= 0 && fallbackIndex < combo.Items.Count) ? fallbackIndex : 0;
        }

        private static void PopulateBranchSelect(SoftSelect combo, List<ChannelBranchOption> options, long selectedId, string selectedName, string zeroLabel)
        {
            if (combo == null) return;
            combo.ClearItems();
            if (options != null && options.Count > 0)
            {
                int selIdx = 0;
                for (int i = 0; i < options.Count; i++)
                {
                    var opt = options[i];
                    string idStr = opt.Id.ToString(CultureInfo.InvariantCulture);
                    string nm = string.IsNullOrEmpty(opt.Name) ? ("Kho #" + idStr) : opt.Name;
                    combo.Items.Add(new ComboBoxItem(idStr, nm));
                    if (selectedId > 0 && opt.Id == selectedId)
                    {
                        selIdx = i;
                    }
                }
                combo.SelectedIndex = selIdx;
                combo.Enabled = true;
                return;
            }
            if (selectedId > 0)
            {
                string label = string.IsNullOrEmpty(selectedName)
                    ? ("Kho / Chi nhánh #" + selectedId.ToString(CultureInfo.InvariantCulture))
                    : selectedName;
                combo.Items.Add(new ComboBoxItem(selectedId.ToString(CultureInfo.InvariantCulture), label));
                combo.SelectedIndex = 0;
                combo.Enabled = true;
            }
            else
            {
                string lockedLabel = options != null
                    ? zeroLabel
                    : (zeroLabel + " (chọn sau khi liên kết)");
                combo.Items.Add(new ComboBoxItem("0", lockedLabel));
                combo.SelectedIndex = 0;
                combo.Enabled = (options != null);
            }
        }

        private void TryRefreshLinkedChannelBranchesAsync(SalesChannelKind kind)
        {
            ISalesChannelClient client = null;
            SoftSelect targetCombo = null;
            long savedId = 0;
            string savedName = "";
            string zeroLabel = "";
            if (kind == SalesChannelKind.KiotViet && KiotVietClient.Instance.IsConfigured)
            {
                client = KiotVietClient.Instance;
                targetCombo = _cmbKvBranch;
                savedId = KiotVietClient.Instance.BranchId;
                savedName = KiotVietClient.Instance.BranchName;
                zeroLabel = "Tự động chọn chi nhánh đầu tiên";
            }
            else if (kind == SalesChannelKind.NhanhVn && NhanhClient.Instance.IsConfigured)
            {
                client = NhanhClient.Instance;
                targetCombo = _cmbNhDepot;
                savedId = NhanhClient.Instance.DepotId;
                savedName = NhanhClient.Instance.DepotName;
                zeroLabel = "Mặc định / Kho chính";
            }
            else if (kind == SalesChannelKind.Haravan && HaravanClient.Instance.IsConfigured)
            {
                client = HaravanClient.Instance;
                targetCombo = _cmbHrvLocation;
                savedId = HaravanClient.Instance.LocationId;
                savedName = HaravanClient.Instance.LocationName;
                zeroLabel = "Tự động chọn địa điểm đầu tiên";
            }
            else if (kind == SalesChannelKind.Sapo && SapoClient.Instance.IsConfigured)
            {
                client = SapoClient.Instance;
                targetCombo = _cmbSapoLocation;
                savedId = SapoClient.Instance.LocationId;
                savedName = SapoClient.Instance.LocationName;
                zeroLabel = "Tự động chọn chi nhánh đầu tiên";
            }
            if (client == null || targetCombo == null) return;

            SafeThread.Run((state) =>
            {
                List<ChannelBranchOption> branches;
                string err;
                bool ok = client.TestConnection(out branches, out err);
                if (!ok || branches == null || branches.Count == 0) return;
                SafeInvoke(() =>
                {
                    if (IsDisposed || targetCombo == null) return;
                    long curId;
                    string curName;
                    ReadSelectedBranch(targetCombo, out curId, out curName);
                    long pickId = curId > 0 ? curId : savedId;
                    string pickName = !string.IsNullOrEmpty(curName) ? curName : savedName;
                    if (pickId <= 0 && branches.Count > 0)
                    {
                        pickId = branches[0].Id;
                        pickName = branches[0].Name;
                    }
                    PopulateBranchSelect(targetCombo, branches, pickId, pickName, zeroLabel);
                });
            });
        }

        private SalesChannelKind GetSelectedChannelKind()
        {
            string code = (_cmbChannelMode != null && _cmbChannelMode.SelectedItem != null)
                ? _cmbChannelMode.SelectedItem.Value
                : "NONE";
            return SalesChannelManager.CodeToKind(code);
        }

        private void RefreshConfigHardwareLists()
        {
            if (_cmbCfgReaderPort == null || _cmbCfgScannerPort == null) return;
            var vcpSet = new HashSet<string>(RfidManager.GetUsbVirtualComPorts(), StringComparer.OrdinalIgnoreCase);
            var excludedSet = RfidManager.GetBluetoothAndSystemComPorts();
            string[] sysPorts = System.IO.Ports.SerialPort.GetPortNames();
            Array.Sort(sysPorts);
            ApplyConfigHardwareLists(vcpSet, excludedSet, sysPorts);
        }

        private void RefreshConfigHardwareListsAsync()
        {
            if (_cmbCfgReaderPort == null || _cmbCfgScannerPort == null) return;
            int seq = Interlocked.Increment(ref _hardwareScanSeq);
            SafeThread.Run((state) =>
            {
                var vcpSet = new HashSet<string>(RfidManager.GetUsbVirtualComPorts(), StringComparer.OrdinalIgnoreCase);
                var excludedSet = RfidManager.GetBluetoothAndSystemComPorts();
                string[] sysPorts = System.IO.Ports.SerialPort.GetPortNames();
                Array.Sort(sysPorts);
                SafeInvoke(() =>
                {
                    if (seq != _hardwareScanSeq || IsDisposed || _cmbCfgReaderPort == null || _cmbCfgScannerPort == null) return;
                    bool prevLoading = _configLoadingInputs;
                    _configLoadingInputs = true;
                    try
                    {
                        ApplyConfigHardwareLists(vcpSet, excludedSet, sysPorts);
                        string curPort = RfidManager.Instance.PreferredPort ?? "AUTO";
                        if (curPort.StartsWith("SCAN:", StringComparison.OrdinalIgnoreCase)) curPort = "AUTO";
                        SelectComboValue(_cmbCfgReaderPort, curPort, 0);

                        string curScannerPort = (RfidManager.Instance.ScannerPort ?? "AUTO").Trim().ToUpperInvariant();
                        if (curScannerPort.StartsWith("SCAN:")) curScannerPort = curScannerPort.Substring(5);
                        SelectComboValue(_cmbCfgScannerPort, curScannerPort, 0);
                    }
                    finally
                    {
                        _configLoadingInputs = prevLoading;
                    }
                });
            });
        }

        private void ApplyConfigHardwareLists(HashSet<string> vcpSet, HashSet<string> excludedSet, string[] sysPorts)
        {
            if (_cmbCfgReaderPort == null || _cmbCfgScannerPort == null) return;

            _cmbCfgReaderPort.ClearItems();
            _cmbCfgReaderPort.Items.Add(new ComboBoxItem("AUTO", "Tự động kết nối"));
            _cmbCfgReaderPort.Items.Add(new ComboBoxItem("USB", "Cổng USB"));
            for (int i = 0; i < sysPorts.Length; i++)
            {
                if (!sysPorts[i].Equals("COM1", StringComparison.OrdinalIgnoreCase))
                {
                    _cmbCfgReaderPort.Items.Add(new ComboBoxItem(sysPorts[i], sysPorts[i]));
                }
            }
            _cmbCfgReaderPort.Items.Add(new ComboBoxItem("NONE", "Không sử dụng"));

            _cmbCfgScannerPort.ClearItems();
            _cmbCfgScannerPort.Items.Add(new ComboBoxItem("AUTO", "Tự động nhận diện"));
            for (int i = 0; i < sysPorts.Length; i++)
            {
                string sp = sysPorts[i];
                if (sp.Equals("COM1", StringComparison.OrdinalIgnoreCase)) continue;
                string label = vcpSet.Contains(sp)
                    ? (sp + " · Máy cầm tay (USB VCP)")
                    : (excludedSet.Contains(sp) ? (sp + " · Bluetooth / Hệ thống") : sp);
                _cmbCfgScannerPort.Items.Add(new ComboBoxItem(sp, label));
            }
            string curScannerPort = (RfidManager.Instance.ScannerPort ?? "AUTO").Trim().ToUpperInvariant();
            if (curScannerPort.StartsWith("SCAN:")) curScannerPort = curScannerPort.Substring(5);
            bool foundScannerItem = false;
            for (int i = 0; i < _cmbCfgScannerPort.Items.Count; i++)
            {
                if (string.Equals(_cmbCfgScannerPort.Items[i].Value, curScannerPort, StringComparison.OrdinalIgnoreCase))
                {
                    foundScannerItem = true;
                    break;
                }
            }
            if (!foundScannerItem && curScannerPort.StartsWith("COM"))
            {
                _cmbCfgScannerPort.Items.Add(new ComboBoxItem(curScannerPort, curScannerPort + " (Đang ngắt)"));
            }
            _cmbCfgScannerPort.Items.Add(new ComboBoxItem("NONE", "Không sử dụng"));
        }

        private void RefreshConfigHardwareStatus()
        {
            if (_lblCfgReaderStatus == null || _lblCfgScannerStatus == null) return;
            bool conn = RfidManager.Instance.IsConnected;
            string rText = conn
                ? ("Trạng thái bàn đọc: Đang kết nối (" + RfidManager.Instance.ConnectedPort + ")")
                : "Trạng thái bàn đọc: Chưa kết nối";
            Color rColor = conn ? Theme.Success : Theme.Faint;
            if (_lblCfgReaderStatus.Text != rText) _lblCfgReaderStatus.Text = rText;
            if (_lblCfgReaderStatus.ForeColor != rColor) _lblCfgReaderStatus.ForeColor = rColor;

            bool sConn = RfidManager.Instance.IsScannerConnected;
            string sText = sConn
                ? ("Trạng thái máy cầm tay: Đang kết nối (" + RfidManager.Instance.ConnectedScannerPort + ")")
                : "Trạng thái máy cầm tay: Chưa kết nối";
            Color sColor = sConn ? Theme.Success : Theme.Faint;
            if (_lblCfgScannerStatus.Text != sText) _lblCfgScannerStatus.Text = sText;
            if (_lblCfgScannerStatus.ForeColor != sColor) _lblCfgScannerStatus.ForeColor = sColor;
        }

        private void RefreshConfigLicenseSummary()
        {
            if (_lblCfgLicenseSummary == null) return;
            _lblCfgLicenseSummary.Text = AppLicenseManager.Instance.GetStatusSummary();
            _lblCfgLicenseSummary.ForeColor = AppLicenseManager.Instance.IsOfflineGraceMode ? Theme.Warn : Theme.Muted;
        }

        private void RefreshConfigScreenList()
        {
            if (_cmbCfgCustDispScreen == null) return;
            _cmbCfgCustDispScreen.ClearItems();
            _cmbCfgCustDispScreen.Items.Add(new ComboBoxItem("AUTO", "Tự động (Chọn màn khác màn thu ngân)"));
            Screen[] detectedScreens = Screen.AllScreens;
            string savedScreenDev = (AppConfig.CustomerDisplayDevice ?? "AUTO").Trim();
            int selScreenIdx = 0;
            for (int i = 0; i < detectedScreens.Length; i++)
            {
                var sc = detectedScreens[i];
                string scLabel = string.Format(
                    CultureInfo.InvariantCulture,
                    "Màn hình {0} ({1}×{2}){3}",
                    i + 1,
                    sc.Bounds.Width,
                    sc.Bounds.Height,
                    sc.Primary ? " [Chính]" : " [Phụ]");
                _cmbCfgCustDispScreen.Items.Add(new ComboBoxItem(sc.DeviceName, scLabel));
                if (!string.Equals(savedScreenDev, "AUTO", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(sc.DeviceName, savedScreenDev, StringComparison.OrdinalIgnoreCase))
                {
                    selScreenIdx = _cmbCfgCustDispScreen.Items.Count - 1;
                }
            }
            if (selScreenIdx == 0 &&
                !string.IsNullOrEmpty(savedScreenDev) &&
                !string.Equals(savedScreenDev, "AUTO", StringComparison.OrdinalIgnoreCase))
            {
                _cmbCfgCustDispScreen.Items.Add(new ComboBoxItem(savedScreenDev, savedScreenDev + " (Đang ngắt)"));
                selScreenIdx = _cmbCfgCustDispScreen.Items.Count - 1;
            }
            _cmbCfgCustDispScreen.SelectedIndex = selScreenIdx;
        }

        private void RefreshConfigTombstoneLabel()
        {
            if (_lblTombstoneCount == null || _btnResetTombstones == null) return;
            int cnt = SalesChannelManager.Instance.GetDeletedExternalOrderCodes().Length;
            _lblTombstoneCount.Text = cnt > 0
                ? string.Format(CultureInfo.InvariantCulture, "Đơn kênh ngoài đã xóa tay (không kéo lại): {0} phiếu.", cnt)
                : "Đơn kênh ngoài đã xóa tay (không kéo lại): 0 phiếu.";
            _btnResetTombstones.Enabled = cnt > 0;
        }

        private void RefreshQrConfigPreview()
        {
            if (_cmbCfgBankBin == null || _txtCfgBankAccNo == null || _txtCfgBankAccName == null || _picConfigQrSample == null || _lblQrPreviewInfo == null) return;
            string binVal = _cmbCfgBankBin.SelectedItem != null ? _cmbCfgBankBin.SelectedItem.Value : "";
            string accVal = _txtCfgBankAccNo.Text.Trim();
            string holderVal = VietQrBuilder.NormalizeAscii(_txtCfgBankAccName.Text.Trim()).ToUpperInvariant();
            if (_picConfigQrSample.Image != null)
            {
                var old = _picConfigQrSample.Image;
                _picConfigQrSample.Image = null;
                old.Dispose();
            }
            if (string.IsNullOrEmpty(binVal) || string.IsNullOrEmpty(accVal))
            {
                _lblQrPreviewInfo.ForeColor = Theme.Faint;
                _lblQrPreviewInfo.Text = "Chọn ngân hàng và nhập số tài khoản để hiển thị mã VietQR tự động khi thanh toán.";
                return;
            }
            _picConfigQrSample.Image = VietQrBuilder.RenderVietQr(binVal, accVal, 100000m, "Xem truoc VietQR", 96);
            var supportedBanks = VietQrBuilder.GetSupportedBanks();
            string shortCode = "";
            for (int i = 0; i < supportedBanks.Count; i++)
            {
                if (supportedBanks[i].Bin == binVal)
                {
                    shortCode = supportedBanks[i].ShortCode;
                    break;
                }
            }
            string holderLine = string.IsNullOrEmpty(holderVal) ? "CHU TAI KHOAN" : holderVal;
            string bankLine = string.IsNullOrEmpty(shortCode) ? holderLine : (holderLine + " - " + shortCode);
            _lblQrPreviewInfo.ForeColor = Theme.Ink;
            _lblQrPreviewInfo.Text = string.Format("Chuyển khoản nhanh VietQR\r\n{0}\r\nSTK: {1}", bankLine, accVal);
        }

        private bool HasDraftKiotVietCredentials()
        {
            return _txtKvRetailer != null && _txtKvClientId != null && _txtKvSecret != null
                && !string.IsNullOrEmpty(_txtKvRetailer.Text.Trim())
                && !string.IsNullOrEmpty(_txtKvClientId.Text.Trim())
                && !string.IsNullOrEmpty(_txtKvSecret.Text.Trim());
        }

        private void UpdateQrPullButtonState()
        {
            if (_btnPullKvBank == null || _lblQrKvStatus == null) return;
            SalesChannelKind kind = GetSelectedChannelKind();
            bool hasKv = HasDraftKiotVietCredentials();
            bool allowPull = (kind == SalesChannelKind.KiotViet) || hasKv;
            _btnPullKvBank.Enabled = allowPull;
            if (_hasCustomQrKvStatus)
            {
                _lblQrKvStatus.Visible = !string.IsNullOrEmpty(_lblQrKvStatus.Text);
                return;
            }
            _lblQrKvStatus.Text = "";
            _lblQrKvStatus.Visible = false;
        }

        private void UpdateChannelUiState()
        {
            if (_panelChannelNoneInfo == null) return;
            SalesChannelKind kind = GetSelectedChannelKind();
            bool hasExternal = (kind != SalesChannelKind.None);

            Control detailStack = _channelFieldsHost != null ? _channelFieldsHost.Parent : null;
            Control detailCard = detailStack != null ? detailStack.Parent : null;

            bool frozen = Ui.BeginFreezeRedraw(_configScrollBody);
            try
            {
                if (_configScrollBody != null) _configScrollBody.SuspendLayout();
                if (_panelConfigChannel != null) _panelConfigChannel.SuspendLayout();
                if (detailCard != null) detailCard.SuspendLayout();
                if (detailStack != null) detailStack.SuspendLayout();
                if (_channelFieldsHost != null) _channelFieldsHost.SuspendLayout();
                try
                {
                    _panelChannelNoneInfo.Visible = (kind == SalesChannelKind.None);
                    _panelChannelKiotViet.Visible = (kind == SalesChannelKind.KiotViet);
                    _panelChannelNhanh.Visible = (kind == SalesChannelKind.NhanhVn);
                    _panelChannelHaravan.Visible = (kind == SalesChannelKind.Haravan);
                    if (_panelChannelSapo != null) _panelChannelSapo.Visible = (kind == SalesChannelKind.Sapo);

                    _configActionRow.Visible = hasExternal;
                    _btnChannelTest.Enabled = hasExternal;
                    _btnChannelSyncNow.Enabled = hasExternal;
                    _btnChannelClear.Enabled = hasExternal;

                    if (_lblChannelStatus != null)
                    {
                        if (!_hasCustomChannelStatus)
                        {
                            _lblChannelStatus.Text = "";
                            _lblChannelStatus.Visible = false;
                        }
                        else
                        {
                            _lblChannelStatus.Visible = !string.IsNullOrEmpty(_lblChannelStatus.Text);
                        }
                    }
                }
                finally
                {
                    if (_channelFieldsHost != null) _channelFieldsHost.ResumeLayout(false);
                    if (detailStack != null) detailStack.ResumeLayout(false);
                    if (detailCard != null) detailCard.ResumeLayout(false);
                    if (_panelConfigChannel != null) _panelConfigChannel.ResumeLayout(false);
                    if (_configScrollBody != null) _configScrollBody.ResumeLayout(false);
                }

                SyncConfigPanelLayout();
            }
            finally
            {
                Ui.EndFreezeRedraw(_configScrollBody, frozen);
            }
        }

        private void LoadConfigInputsFromSaved()
        {
            if (panelConfig == null || _panelConfigRfid == null) return;
            _configLoadingInputs = true;
            try
            {
                if (_txtCfgApiUrl != null) _txtCfgApiUrl.Text = ApiClient.Instance.BaseUrl ?? "";

                string curPort = RfidManager.Instance.PreferredPort ?? "AUTO";
                if (curPort.StartsWith("SCAN:", StringComparison.OrdinalIgnoreCase)) curPort = "AUTO";
                SelectComboValue(_cmbCfgReaderPort, curPort, 0);

                string curScannerPort = (RfidManager.Instance.ScannerPort ?? "AUTO").Trim().ToUpperInvariant();
                if (curScannerPort.StartsWith("SCAN:")) curScannerPort = curScannerPort.Substring(5);
                SelectComboValue(_cmbCfgScannerPort, curScannerPort, 0);

                int currentPower = RfidManager.Instance.GetHardwarePower();
                _sliderCfgPower.Value = Math.Max(5, Math.Min(30, currentPower));

                int currentRssi = RfidManager.Instance.RssiFilter;
                _sliderCfgRssi.Value = (currentRssi < 0 || currentRssi > 100) ? 0 : currentRssi;
                _cmbCfgReaderBeep.SelectedIndex = RfidManager.Instance.GetHardwareBeep() ? 0 : 1;

                var mgr = SalesChannelManager.Instance;
                SelectComboValue(_cmbChannelMode, SalesChannelManager.KindToCode(mgr.ActiveKind), 0);

                _txtKvRetailer.Text = KiotVietClient.Instance.Retailer ?? "";
                _txtKvClientId.Text = KiotVietClient.Instance.ClientId ?? "";
                _txtKvSecret.Text = KiotVietClient.Instance.ClientSecret ?? "";
                PopulateBranchSelect(_cmbKvBranch, null, KiotVietClient.Instance.BranchId, KiotVietClient.Instance.BranchName, "Tự động chọn chi nhánh đầu tiên");

                _txtNhAppId.Text = NhanhClient.Instance.AppId ?? "";
                _txtNhBusinessId.Text = NhanhClient.Instance.BusinessId ?? "";
                _txtNhAccessToken.Text = NhanhClient.Instance.AccessToken ?? "";
                PopulateBranchSelect(_cmbNhDepot, null, NhanhClient.Instance.DepotId, NhanhClient.Instance.DepotName, "Mặc định / Kho chính");

                _txtHrvDomain.Text = HaravanClient.Instance.ShopDomain ?? "";
                _txtHrvAccessToken.Text = HaravanClient.Instance.AccessToken ?? "";
                PopulateBranchSelect(_cmbHrvLocation, null, HaravanClient.Instance.LocationId, HaravanClient.Instance.LocationName, "Tự động chọn địa điểm đầu tiên");

                _txtSapoDomain.Text = SapoClient.Instance.ShopDomain ?? "";
                _txtSapoAccessToken.Text = SapoClient.Instance.AccessToken ?? "";
                PopulateBranchSelect(_cmbSapoLocation, null, SapoClient.Instance.LocationId, SapoClient.Instance.LocationName, "Tự động chọn chi nhánh đầu tiên");

                SelectComboValue(_cmbCfgBankBin, AppConfig.BankBin ?? "", 0);
                _txtCfgBankAccNo.Text = AppConfig.BankAccountNumber ?? "";
                _txtCfgBankAccName.Text = AppConfig.BankAccountName ?? "";
                _cmbCfgCustDispEnabled.SelectedIndex = AppConfig.CustomerDisplayActive ? 0 : 1;
                SelectComboValue(_cmbCfgCustDispScreen, AppConfig.CustomerDisplayDevice ?? "AUTO", 0);
                if (_txtCfgVatPercent != null)
                {
                    _txtCfgVatPercent.Text = AppConfig.VatRate.ToString("0.##", CultureInfo.InvariantCulture);
                }

                _hasCustomChannelStatus = false;
                _hasCustomQrKvStatus = false;
            }
            finally
            {
                _configLoadingInputs = false;
            }

            UpdateChannelUiState();
            UpdateQrPullButtonState();
            RefreshQrConfigPreview();
            RefreshConfigTombstoneLabel();
            TryRefreshLinkedChannelBranchesAsync(SalesChannelKind.KiotViet);
            TryRefreshLinkedChannelBranchesAsync(SalesChannelKind.NhanhVn);
            TryRefreshLinkedChannelBranchesAsync(SalesChannelKind.Haravan);
            TryRefreshLinkedChannelBranchesAsync(SalesChannelKind.Sapo);
        }

        private void RequireAppLicenseActivation(string reason)
        {
            if (IsDisposed || _licenseDialogOpen) return;
            _licenseDialogOpen = true;
            try
            {
                bool activated = LicenseActivationDialog.ShowActivation(reason, this);
                if (IsDisposed) return;
                if (activated)
                {
                    RefreshConfigLicenseSummary();
                    ApplyLicenseTierUi();
                    Notify("Đã cập nhật bản quyền ứng dụng mới (" + AppLicenseManager.Instance.GetPackageDisplayName() + ").");
                }
                else
                {
                    Close();
                }
            }
            finally
            {
                _licenseDialogOpen = false;
            }
        }

        private void HandleVerifyAppLicenseOnline()
        {
            if (_btnCfgVerifyLicense != null) _btnCfgVerifyLicense.Enabled = false;
            SafeThread.Run((state) =>
            {
                string msg;
                bool revoked;
                bool ok = AppLicenseManager.Instance.ReverifyOnline(out msg, out revoked);
                SafeInvoke(() =>
                {
                    if (_btnCfgVerifyLicense != null) _btnCfgVerifyLicense.Enabled = true;
                    RefreshConfigLicenseSummary();
                    if (ok) ApplyLicenseTierUi();
                    Notify(msg, !ok);
                    if (!ok && revoked)
                    {
                        RequireAppLicenseActivation(msg);
                    }
                });
            });
        }

        private void HandleManageAppLicense()
        {
            var confirm = MessageBox.Show(
                this,
                "Bạn muốn hủy kích hoạt bản quyền hiện tại trên máy tính này để nhập License Key mới?\r\nSlot máy sẽ được giải phóng trên máy chủ nếu có kết nối mạng.",
                "Đổi key / Hủy kích hoạt bản quyền",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;

            if (_btnCfgManageLicense != null) _btnCfgManageLicense.Enabled = false;
            SafeThread.Run((state) =>
            {
                string msg;
                AppLicenseManager.Instance.DeactivateOnline(out msg);
                SafeInvoke(() =>
                {
                    if (_btnCfgManageLicense != null) _btnCfgManageLicense.Enabled = true;
                    RefreshConfigLicenseSummary();
                    RequireAppLicenseActivation(msg);
                });
            });
        }

        private void CheckAppLicensePeriodic()
        {
            if (IsDisposed || !Visible || _licenseDialogOpen) return;
            SafeThread.Run((state) =>
            {
                string msg;
                bool revoked;
                bool ok = AppLicenseManager.Instance.ReverifyOnline(out msg, out revoked);
                if (!ok && revoked)
                {
                    SafeInvoke(() =>
                    {
                        if (IsDisposed || _licenseDialogOpen) return;
                        RefreshConfigLicenseSummary();
                        RequireAppLicenseActivation(msg);
                    });
                }
                else if (ok)
                {
                    SafeInvoke(() =>
                    {
                        RefreshConfigLicenseSummary();
                        ApplyLicenseTierUi();
                    });
                }
            });
        }

        private bool ApplyKiotBankRowToUi(Dictionary<string, object> row)
        {
            if (row == null) return false;
            string binVal = SafeString(row, "bin").Trim();
            string shortCode = SafeString(row, "shortCode").Trim();
            string bankCode = SafeString(row, "bankCode").Trim();
            string bankName = SafeString(row, "bankName").Trim();
            string accNo = SafeString(row, "accountNumber").Trim();
            string accName = VietQrBuilder.NormalizeAscii(SafeString(row, "accountName")).Trim().ToUpperInvariant();

            _txtCfgBankAccNo.Text = accNo;
            _txtCfgBankAccName.Text = accName;

            bool binFound = false;
            if (!string.IsNullOrEmpty(binVal))
            {
                for (int i = 0; i < _cmbCfgBankBin.Items.Count; i++)
                {
                    if (string.Equals(_cmbCfgBankBin.Items[i].Value, binVal, StringComparison.Ordinal))
                    {
                        _cmbCfgBankBin.SelectedIndex = i;
                        binFound = true;
                        break;
                    }
                }
            }
            if (!binFound) _cmbCfgBankBin.SelectedIndex = 0;
            RefreshQrConfigPreview();

            _hasCustomQrKvStatus = true;
            if (binFound)
            {
                _lblQrKvStatus.ForeColor = Theme.Success;
                _lblQrKvStatus.Text = string.Format("Đã lấy TK từ KiotViet: {0} · {1}. Bấm \"Lưu cấu hình\" để áp dụng.",
                    string.IsNullOrEmpty(shortCode) ? binVal : shortCode,
                    accNo);
            }
            else
            {
                string rawBank = !string.IsNullOrEmpty(bankCode) ? bankCode : (!string.IsNullOrEmpty(bankName) ? bankName : "không xác định");
                _lblQrKvStatus.ForeColor = Theme.Warn;
                _lblQrKvStatus.Text = string.Format("KiotViet trả về ngân hàng \"{0}\" chưa có mã BIN VietQR — đã điền STK, vui lòng chọn ngân hàng thủ công.", rawBank);
            }
            _lblQrKvStatus.Visible = true;
            SyncConfigPanelLayout();
            return binFound;
        }

        private void HandlePullBankFromKiotViet()
        {
            string retailer = _txtKvRetailer.Text.Trim();
            string clientId = _txtKvClientId.Text.Trim();
            string secret = _txtKvSecret.Text.Trim();
            if (string.IsNullOrEmpty(retailer) || string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(secret))
            {
                _hasCustomQrKvStatus = true;
                _lblQrKvStatus.ForeColor = Theme.Danger;
                _lblQrKvStatus.Text = "Chưa nhập Tên gian hàng, Client ID hoặc Mã bảo mật KiotViet ở tab Tích hợp bán hàng.";
                _lblQrKvStatus.Visible = true;
                SyncConfigPanelLayout();
                return;
            }

            long targetBranchId = 0;
            string branchName = "";
            if (_cmbKvBranch.SelectedItem != null)
            {
                long.TryParse(_cmbKvBranch.SelectedItem.Value, out targetBranchId);
                if (targetBranchId > 0) branchName = _cmbKvBranch.SelectedItem.Text;
            }

            var draftKv = new KiotVietClient
            {
                AuthBaseUrl = KiotVietClient.Instance.AuthBaseUrl,
                ApiBaseUrl = KiotVietClient.Instance.ApiBaseUrl
            };
            draftKv.ApplyConfig(true, retailer, clientId, secret, targetBranchId, branchName, true);

            _btnPullKvBank.Enabled = false;
            _hasCustomQrKvStatus = true;
            _lblQrKvStatus.ForeColor = Theme.Muted;
            _lblQrKvStatus.Text = "Đang lấy danh sách tài khoản ngân hàng từ KiotViet...";
            _lblQrKvStatus.Visible = true;
            SyncConfigPanelLayout();

            SafeThread.Run((state) =>
            {
                List<Dictionary<string, object>> accounts;
                string bankErr;
                bool ok = draftKv.GetBankAccounts(targetBranchId, out accounts, out bankErr);
                SafeInvoke(() =>
                {
                    if (IsDisposed || _btnPullKvBank == null) return;
                    UpdateQrPullButtonState();
                    if (!ok)
                    {
                        _hasCustomQrKvStatus = true;
                        _lblQrKvStatus.ForeColor = Theme.Danger;
                        _lblQrKvStatus.Text = !string.IsNullOrEmpty(bankErr) ? bankErr : "Không thể lấy tài khoản ngân hàng từ KiotViet.";
                        _lblQrKvStatus.Visible = true;
                        SyncConfigPanelLayout();
                        return;
                    }
                    if (accounts == null || accounts.Count == 0)
                    {
                        _hasCustomQrKvStatus = true;
                        _lblQrKvStatus.ForeColor = Theme.Warn;
                        _lblQrKvStatus.Text = "Gian hàng KiotViet chưa có tài khoản ngân hàng QR — giữ nguyên cấu hình thủ công.";
                        _lblQrKvStatus.Visible = true;
                        SyncConfigPanelLayout();
                        return;
                    }
                    if (accounts.Count == 1)
                    {
                        ApplyKiotBankRowToUi(accounts[0]);
                        return;
                    }
                    var picked = ShowKiotVietBankPicker(this, accounts);
                    if (picked != null)
                    {
                        ApplyKiotBankRowToUi(picked);
                    }
                    else
                    {
                        _hasCustomQrKvStatus = true;
                        _lblQrKvStatus.ForeColor = Theme.Muted;
                        _lblQrKvStatus.Text = string.Format(CultureInfo.InvariantCulture, "Tìm thấy {0} tài khoản trên KiotViet (đã hủy chọn).", accounts.Count);
                        _lblQrKvStatus.Visible = true;
                        SyncConfigPanelLayout();
                    }
                });
            });
        }

        private static void ReadSelectedBranch(SoftSelect combo, out long branchId, out string branchName)
        {
            branchId = 0;
            branchName = "";
            if (combo == null || combo.SelectedItem == null) return;
            if (long.TryParse(combo.SelectedItem.Value, out branchId) && branchId > 0)
            {
                branchName = combo.SelectedItem.Text ?? "";
            }
            else
            {
                branchId = 0;
                branchName = "";
            }
        }

        private bool ValidateChannelInputs(SalesChannelKind kind, out string errorMsg)
        {
            errorMsg = "";
            if (kind == SalesChannelKind.KiotViet)
            {
                if (string.IsNullOrEmpty(_txtKvRetailer.Text.Trim()) || string.IsNullOrEmpty(_txtKvClientId.Text.Trim()) || string.IsNullOrEmpty(_txtKvSecret.Text.Trim()))
                {
                    errorMsg = "Vui lòng nhập đủ Tên gian hàng, Client ID và Mã bảo mật KiotViet.";
                    return false;
                }
            }
            else if (kind == SalesChannelKind.NhanhVn)
            {
                if (string.IsNullOrEmpty(_txtNhAppId.Text.Trim()) || string.IsNullOrEmpty(_txtNhBusinessId.Text.Trim()) || string.IsNullOrEmpty(_txtNhAccessToken.Text.Trim()))
                {
                    errorMsg = "Vui lòng nhập đủ App ID, Business ID và Access Token Nhanh.vn v3.0.";
                    return false;
                }
            }
            else if (kind == SalesChannelKind.Haravan)
            {
                if (string.IsNullOrEmpty(_txtHrvAccessToken.Text.Trim()))
                {
                    errorMsg = "Vui lòng nhập Private App Access Token Haravan.";
                    return false;
                }
            }
            else if (kind == SalesChannelKind.Sapo)
            {
                if (string.IsNullOrEmpty(_txtSapoDomain.Text.Trim()) || string.IsNullOrEmpty(_txtSapoAccessToken.Text.Trim()))
                {
                    errorMsg = "Vui lòng nhập Tên miền cửa hàng và Access Token (hoặc API_Key:API_Secret) Sapo.";
                    return false;
                }
            }
            return true;
        }

        private ISalesChannelClient BuildTransientDraftClient(SalesChannelKind kind)
        {
            long branchId;
            string branchName;
            if (kind == SalesChannelKind.KiotViet)
            {
                ReadSelectedBranch(_cmbKvBranch, out branchId, out branchName);
                var c = new KiotVietClient
                {
                    AuthBaseUrl = KiotVietClient.Instance.AuthBaseUrl,
                    ApiBaseUrl = KiotVietClient.Instance.ApiBaseUrl
                };
                c.ApplyConfig(true, _txtKvRetailer.Text.Trim(), _txtKvClientId.Text.Trim(), _txtKvSecret.Text.Trim(), branchId, branchName, true);
                return c;
            }
            if (kind == SalesChannelKind.NhanhVn)
            {
                ReadSelectedBranch(_cmbNhDepot, out branchId, out branchName);
                var c = new NhanhClient
                {
                    ApiBaseUrl = NhanhClient.Instance.ApiBaseUrl
                };
                c.ApplyConfig(true, _txtNhAppId.Text.Trim(), _txtNhBusinessId.Text.Trim(), _txtNhAccessToken.Text.Trim(), branchId, branchName);
                return c;
            }
            if (kind == SalesChannelKind.Haravan)
            {
                ReadSelectedBranch(_cmbHrvLocation, out branchId, out branchName);
                var c = new HaravanClient
                {
                    ApiBaseUrl = HaravanClient.Instance.ApiBaseUrl
                };
                c.ApplyConfig(true, _txtHrvDomain.Text.Trim(), _txtHrvAccessToken.Text.Trim(), branchId, branchName);
                return c;
            }
            if (kind == SalesChannelKind.Sapo)
            {
                ReadSelectedBranch(_cmbSapoLocation, out branchId, out branchName);
                var c = new SapoClient();
                c.ApplyConfig(true, _txtSapoDomain.Text.Trim(), _txtSapoAccessToken.Text.Trim(), branchId, branchName);
                return c;
            }
            return null;
        }

        private void HandleTestSelectedChannel()
        {
            SalesChannelKind kind = GetSelectedChannelKind();
            if (kind == SalesChannelKind.None) return;

            string valErr;
            if (!ValidateChannelInputs(kind, out valErr))
            {
                _hasCustomChannelStatus = true;
                _lblChannelStatus.ForeColor = Theme.Danger;
                _lblChannelStatus.Text = valErr;
                _lblChannelStatus.Visible = true;
                SyncConfigPanelLayout();
                return;
            }

            ISalesChannelClient draftClient = BuildTransientDraftClient(kind);
            if (draftClient == null) return;

            long prevId = 0;
            string prevName = "";
            SoftSelect targetCombo = _cmbKvBranch;
            string zeroLabel = "Tự động chọn chi nhánh đầu tiên";
            if (kind == SalesChannelKind.NhanhVn)
            {
                targetCombo = _cmbNhDepot;
                zeroLabel = "Mặc định / Kho chính";
            }
            else if (kind == SalesChannelKind.Haravan)
            {
                targetCombo = _cmbHrvLocation;
                zeroLabel = "Tự động chọn địa điểm đầu tiên";
            }
            else if (kind == SalesChannelKind.Sapo)
            {
                targetCombo = _cmbSapoLocation;
                zeroLabel = "Tự động chọn chi nhánh đầu tiên";
            }
            ReadSelectedBranch(targetCombo, out prevId, out prevName);

            _btnChannelTest.Enabled = false;
            _btnChannelSyncNow.Enabled = false;
            _hasCustomChannelStatus = true;
            _lblChannelStatus.ForeColor = Theme.Muted;
            _lblChannelStatus.Text = "Đang kiểm tra kết nối " + draftClient.DisplayName + " (chỉ đọc thử danh sách kho/chi nhánh)...";
            _lblChannelStatus.Visible = true;
            SyncConfigPanelLayout();

            SafeThread.Run((state) =>
            {
                List<ChannelBranchOption> branches;
                string err;
                bool ok = draftClient.TestConnection(out branches, out err);
                SafeInvoke(() =>
                {
                    if (IsDisposed || _btnChannelTest == null) return;
                    bool ext = GetSelectedChannelKind() != SalesChannelKind.None;
                    _btnChannelTest.Enabled = ext;
                    _btnChannelSyncNow.Enabled = ext;
                    if (GetSelectedChannelKind() != kind) return;

                    _hasCustomChannelStatus = true;
                    if (!ok)
                    {
                        _lblChannelStatus.ForeColor = Theme.Danger;
                        _lblChannelStatus.Text = string.IsNullOrEmpty(err) ? "Kiểm tra kết nối thất bại." : err;
                        _lblChannelStatus.Visible = true;
                        SyncConfigPanelLayout();
                        return;
                    }

                    long nextId = prevId;
                    string nextName = prevName;
                    if (branches != null && branches.Count > 0)
                    {
                        bool matchedPrev = false;
                        if (prevId > 0)
                        {
                            for (int i = 0; i < branches.Count; i++)
                            {
                                if (branches[i].Id == prevId)
                                {
                                    matchedPrev = true;
                                    nextName = branches[i].Name;
                                    break;
                                }
                            }
                        }
                        if (!matchedPrev)
                        {
                            nextId = branches[0].Id;
                            nextName = branches[0].Name;
                        }
                    }

                    PopulateBranchSelect(targetCombo, branches, nextId, nextName, zeroLabel);
                    _lblChannelStatus.ForeColor = Theme.Success;
                    int branchCnt = branches != null ? branches.Count : 0;
                    _lblChannelStatus.Text = string.Format(
                        CultureInfo.InvariantCulture,
                        "Kết nối {0} hợp lệ ({1} kho/chi nhánh). Chưa thay đổi cấu hình đang lưu — bấm \"Lưu cấu hình\" để áp dụng.",
                        draftClient.DisplayName,
                        branchCnt);
                    _lblChannelStatus.Visible = true;
                    SyncConfigPanelLayout();
                });
            });
        }

        private void ApplyAllChannelDraftsToSingletons(SalesChannelKind activeKind)
        {
            long kvBranchId, nhDepotId, hrvLocId, sapoLocId;
            string kvBranchName, nhDepotName, hrvLocName, sapoLocName;
            ReadSelectedBranch(_cmbKvBranch, out kvBranchId, out kvBranchName);
            ReadSelectedBranch(_cmbNhDepot, out nhDepotId, out nhDepotName);
            ReadSelectedBranch(_cmbHrvLocation, out hrvLocId, out hrvLocName);
            ReadSelectedBranch(_cmbSapoLocation, out sapoLocId, out sapoLocName);

            KiotVietClient.Instance.ApplyConfig(
                activeKind == SalesChannelKind.KiotViet,
                _txtKvRetailer.Text.Trim(),
                _txtKvClientId.Text.Trim(),
                _txtKvSecret.Text.Trim(),
                kvBranchId,
                kvBranchName,
                activeKind == SalesChannelKind.KiotViet);

            NhanhClient.Instance.ApplyConfig(
                activeKind == SalesChannelKind.NhanhVn,
                _txtNhAppId.Text.Trim(),
                _txtNhBusinessId.Text.Trim(),
                _txtNhAccessToken.Text.Trim(),
                nhDepotId,
                nhDepotName);

            HaravanClient.Instance.ApplyConfig(
                activeKind == SalesChannelKind.Haravan,
                _txtHrvDomain.Text.Trim(),
                _txtHrvAccessToken.Text.Trim(),
                hrvLocId,
                hrvLocName);

            SapoClient.Instance.ApplyConfig(
                activeKind == SalesChannelKind.Sapo,
                _txtSapoDomain.Text.Trim(),
                _txtSapoAccessToken.Text.Trim(),
                sapoLocId,
                sapoLocName);

            SalesChannelManager.Instance.ActiveKind = activeKind;
            SalesChannelManager.Instance.AutoPullOrders = true;
        }

        private void HandleSyncSelectedChannelNow()
        {
            SalesChannelKind kind = GetSelectedChannelKind();
            if (kind == SalesChannelKind.None)
            {
                Notify("Hãy chọn một kênh bán hàng (KiotViet, Nhanh.vn, Haravan hoặc Sapo) trước khi đồng bộ.", true);
                return;
            }

            string valErr;
            if (!ValidateChannelInputs(kind, out valErr))
            {
                _hasCustomChannelStatus = true;
                _lblChannelStatus.ForeColor = Theme.Danger;
                _lblChannelStatus.Text = valErr;
                _lblChannelStatus.Visible = true;
                SyncConfigPanelLayout();
                Notify(valErr, true);
                return;
            }

            ApplyAllChannelDraftsToSingletons(kind);
            AppConfig.Save();

            ISalesChannelClient activeClient = SalesChannelManager.Instance.ActiveClient;
            if (activeClient == null) return;

            _btnChannelTest.Enabled = false;
            _btnChannelSyncNow.Enabled = false;
            _hasCustomChannelStatus = true;
            _lblChannelStatus.ForeColor = Theme.Muted;
            _lblChannelStatus.Text = "Đang đồng bộ 2 chiều với " + activeClient.DisplayName + "...";
            _lblChannelStatus.Visible = true;
            SyncConfigPanelLayout();

            SafeThread.Run((state) =>
            {
                ChannelSyncSummary summary;
                string syncErr;
                bool ok = activeClient.SyncTwoWay(out summary, out syncErr);
                SafeInvoke(() =>
                {
                    if (IsDisposed || _btnChannelSyncNow == null) return;
                    bool ext = GetSelectedChannelKind() != SalesChannelKind.None;
                    _btnChannelTest.Enabled = ext;
                    _btnChannelSyncNow.Enabled = ext;
                    _hasCustomChannelStatus = true;

                    RefreshConfigTombstoneLabel();
                    if (ok)
                    {
                        TryRefreshLinkedChannelBranchesAsync(kind);
                        LoadCatalogData();
                        LoadCustomersData();
                        LoadPosCustomers();
                        LoadAccountsData();
                        LoadInboundData();
                        LoadOutboundData();
                        LoadCouponsData();
                        LoadReportsData();
                        LoadSalesReportsData(false);
                        string msg = summary != null ? summary.FormatSummary() : "Đồng bộ thành công.";
                        _lblChannelStatus.ForeColor = Theme.Success;
                        _lblChannelStatus.Text = msg;
                        _lblChannelStatus.Visible = true;
                        SyncConfigPanelLayout();
                        Notify(msg);
                    }
                    else
                    {
                        _lblChannelStatus.ForeColor = Theme.Danger;
                        _lblChannelStatus.Text = string.IsNullOrEmpty(syncErr) ? "Đồng bộ thất bại." : syncErr;
                        _lblChannelStatus.Visible = true;
                        SyncConfigPanelLayout();
                        Notify(_lblChannelStatus.Text, true);
                    }
                });
            });
        }

        private void HandleClearSelectedChannel()
        {
            SalesChannelKind kind = GetSelectedChannelKind();
            if (kind == SalesChannelKind.None) return;

            _configLoadingInputs = true;
            try
            {
                if (kind == SalesChannelKind.KiotViet)
                {
                    KiotVietClient.Instance.ClearConfig();
                    _txtKvRetailer.Text = "";
                    _txtKvClientId.Text = "";
                    _txtKvSecret.Text = "";
                    PopulateBranchSelect(_cmbKvBranch, null, 0, "", "Tự động chọn chi nhánh đầu tiên");
                }
                else if (kind == SalesChannelKind.NhanhVn)
                {
                    NhanhClient.Instance.ClearConfig();
                    _txtNhAppId.Text = "";
                    _txtNhBusinessId.Text = "";
                    _txtNhAccessToken.Text = "";
                    PopulateBranchSelect(_cmbNhDepot, null, 0, "", "Mặc định / Kho chính");
                }
                else if (kind == SalesChannelKind.Haravan)
                {
                    HaravanClient.Instance.ClearConfig();
                    _txtHrvDomain.Text = "";
                    _txtHrvAccessToken.Text = "";
                    PopulateBranchSelect(_cmbHrvLocation, null, 0, "", "Tự động chọn địa điểm đầu tiên");
                }
                else if (kind == SalesChannelKind.Sapo)
                {
                    SapoClient.Instance.ClearConfig();
                    _txtSapoDomain.Text = "";
                    _txtSapoAccessToken.Text = "";
                    PopulateBranchSelect(_cmbSapoLocation, null, 0, "", "Tự động chọn chi nhánh đầu tiên");
                }

                SalesChannelManager.Instance.ActiveKind = SalesChannelKind.None;
                AppConfig.Save();
                SelectComboValue(_cmbChannelMode, "NONE", 0);
                _hasCustomChannelStatus = false;
                _lblChannelStatus.Text = "";
                _lblChannelStatus.Visible = false;
            }
            finally
            {
                _configLoadingInputs = false;
            }

            UpdateChannelUiState();
            UpdateQrPullButtonState();
            Notify("Đã xóa cấu hình kết nối " + SalesChannelManager.KindToCode(kind) + ".");
        }

        private void HandleResetExternalTombstones()
        {
            int cleared = SalesChannelManager.Instance.ClearDeletedExternalOrderCodes();
            AppConfig.Save();
            RefreshConfigTombstoneLabel();
            if (cleared > 0)
            {
                SalesChannelManager.Instance.PollBackgroundSync(true, ApiClient.Instance.IsLocalEndpoint());
                Notify("Đã xóa " + cleared.ToString(CultureInfo.InvariantCulture) + " đánh dấu bỏ qua và kích hoạt kéo lại đơn.");
            }
            else
            {
                Notify("Không có đơn kênh ngoài nào trong danh sách đã bỏ qua.");
            }
        }

        private void HandleSaveConfig()
        {
            SalesChannelKind chosenKind = GetSelectedChannelKind();
            string valErr;
            if (!ValidateChannelInputs(chosenKind, out valErr))
            {
                SelectConfigSubTab(1);
                _hasCustomChannelStatus = true;
                _lblChannelStatus.ForeColor = Theme.Danger;
                _lblChannelStatus.Text = valErr;
                _lblChannelStatus.Visible = true;
                SyncConfigPanelLayout();
                Notify(valErr, true);
                return;
            }

            if (_txtCfgApiUrl != null && _txtCfgApiUrl.Text.Trim().Length > 0)
            {
                ApiClient.Instance.BaseUrl = _txtCfgApiUrl.Text.Trim();
            }

            int pVal = _sliderCfgPower.Value;
            bool beepVal = _cmbCfgReaderBeep.SelectedItem != null && _cmbCfgReaderBeep.SelectedItem.Value == "1";
            string portVal = _cmbCfgReaderPort.SelectedItem != null ? _cmbCfgReaderPort.SelectedItem.Value : "AUTO";
            string scannerVal = _cmbCfgScannerPort.SelectedItem != null ? _cmbCfgScannerPort.SelectedItem.Value : "AUTO";
            int rssiVal = _sliderCfgRssi.Value <= 0 ? 0 : _sliderCfgRssi.Value;
            RfidManager.Instance.ApplyConfiguration(pVal, beepVal, portVal, rssiVal, scannerVal);

            ApplyAllChannelDraftsToSingletons(chosenKind);

            var supportedBanks = VietQrBuilder.GetSupportedBanks();
            string chosenBin = _cmbCfgBankBin.SelectedItem != null ? _cmbCfgBankBin.SelectedItem.Value : "";
            string chosenShort = "";
            for (int i = 0; i < supportedBanks.Count; i++)
            {
                if (supportedBanks[i].Bin == chosenBin)
                {
                    chosenShort = supportedBanks[i].ShortCode;
                    break;
                }
            }
            AppConfig.BankBin = chosenBin;
            AppConfig.BankShortCode = chosenShort;
            AppConfig.BankAccountNumber = _txtCfgBankAccNo.Text.Trim();
            AppConfig.BankAccountName = VietQrBuilder.NormalizeAscii(_txtCfgBankAccName.Text.Trim()).ToUpperInvariant();
            AppConfig.CustomerDisplayActive = (_cmbCfgCustDispEnabled.SelectedItem == null || _cmbCfgCustDispEnabled.SelectedItem.Value == "ON");
            AppConfig.CustomerDisplayDevice = _cmbCfgCustDispScreen.SelectedItem != null ? _cmbCfgCustDispScreen.SelectedItem.Value : "AUTO";

            decimal parsedVat = 0m;
            if (_txtCfgVatPercent != null)
            {
                string rawVat = _txtCfgVatPercent.Text.Trim().Replace(',', '.');
                if (!string.IsNullOrEmpty(rawVat))
                {
                    if (!decimal.TryParse(rawVat, NumberStyles.Any, CultureInfo.InvariantCulture, out parsedVat) || parsedVat < 0m || parsedVat > 100m)
                    {
                        SelectConfigSubTab(1);
                        Notify("Thuế suất VAT phải là số từ 0 đến 100 (%).", true);
                        _txtCfgVatPercent.Box.Focus();
                        return;
                    }
                }
            }
            AppConfig.VatRate = parsedVat;

            AppConfig.Save();
            UpdatePosSummaryNumbers();

            _hasCustomChannelStatus = false;
            UpdateChannelUiState();
            UpdateQrPullButtonState();
            RefreshConfigTombstoneLabel();
            TryRefreshLinkedChannelBranchesAsync(chosenKind);
            SyncCustomerDisplay();
            Notify("Đã lưu cấu hình hệ thống");
            SalesChannelManager.Instance.PollBackgroundSync(true, ApiClient.Instance.IsLocalEndpoint());
            PollServer();
        }

        private static string GenerateInboundReceiptCode()
        {
            return "PN-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
        }

        private void LoadInboundHistoryData()
        {
            SafeThread.Run((state) =>
            {
                var list = ApiClient.Instance.GetInboundReceipts();
                SafeInvoke(() =>
                {
                    _inboundReceipts = list ?? new List<Dictionary<string, object>>();
                    FilterInboundHistoryData();
                });
            });
        }

        private static List<Dictionary<string, object>> ExtractInboundReceiptLines(Dictionary<string, object> r)
        {
            var result = new List<Dictionary<string, object>>();
            if (r == null || !r.ContainsKey("items") || r["items"] == null) return result;
            if (r["items"] is List<Dictionary<string, object>>)
            {
                return (List<Dictionary<string, object>>)r["items"];
            }
            var arr = r["items"] as object[];
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    var d = arr[i] as Dictionary<string, object>;
                    if (d != null) result.Add(d);
                }
            }
            return result;
        }

        private void FilterInboundHistoryData()
        {
            if (gridInboundReceipts == null) return;
            string q = txtInboundHistorySearch != null ? txtInboundHistorySearch.Text.Trim().ToLower() : "";

            int totalLines = 0;
            int totalTags = 0;
            for (int i = 0; i < _inboundReceipts.Count; i++)
            {
                var r = _inboundReceipts[i];
                var lines = ExtractInboundReceiptLines(r);
                totalLines += Math.Max(SafeInt(r, "line_count", 0), lines.Count);
                totalTags += SafeInt(r, "total_items", 0);
            }
            if (statInboundHistory != null)
            {
                statInboundHistory.SetItems(
                    new StatItem("Tổng phiếu", _inboundReceipts.Count.ToString(CultureInfo.InvariantCulture), Theme.Ink),
                    new StatItem("Tổng dòng SP", totalLines.ToString(CultureInfo.InvariantCulture), Theme.Accent),
                    new StatItem("Tổng thẻ RFID", totalTags.ToString(CultureInfo.InvariantCulture), Theme.Success));
            }

            _inboundReceiptsPopulating = true;
            int selectRowIdx = 0;
            string firstMatchedId = null;

            Ui.BatchGridUpdate(gridInboundReceipts, () =>
            {
                gridInboundReceipts.Rows.Clear();
                for (int i = 0; i < _inboundReceipts.Count; i++)
                {
                    var r = _inboundReceipts[i];
                    string rid = SafeString(r, "id");
                    string code = SafeString(r, "code");
                    string sup = SafeString(r, "supplier_name");
                    string notes = SafeString(r, "notes");
                    var lines = ExtractInboundReceiptLines(r);

                    bool matched = q.Length == 0 ||
                        code.ToLower().Contains(q) ||
                        sup.ToLower().Contains(q) ||
                        notes.ToLower().Contains(q);
                    if (!matched)
                    {
                        for (int j = 0; j < lines.Count; j++)
                        {
                            string lSku = SafeString(lines[j], "sku").ToLower();
                            string lName = SafeString(lines[j], "name").ToLower();
                            if (lSku.Contains(q) || lName.Contains(q))
                            {
                                matched = true;
                                break;
                            }
                        }
                    }
                    if (!matched) continue;

                    int rowIdx = gridInboundReceipts.Rows.Add(
                        rid,
                        code,
                        FormatStocktakeTime(SafeString(r, "created_at")),
                        sup.Length > 0 ? sup : "-",
                        SafeInt(r, "total_items", 0),
                        notes);
                    gridInboundReceipts.Rows[rowIdx].Tag = r;
                    if (firstMatchedId == null) firstMatchedId = rid;
                    if (!string.IsNullOrEmpty(_selectedInboundReceiptId) && string.Equals(rid, _selectedInboundReceiptId, StringComparison.OrdinalIgnoreCase))
                    {
                        selectRowIdx = rowIdx;
                    }
                }
            });
            _inboundReceiptsPopulating = false;

            if (gridInboundReceipts.Rows.Count == 0)
            {
                _selectedInboundReceiptId = null;
                SelectInboundReceiptById(null);
                return;
            }
            if (selectRowIdx < 0 || selectRowIdx >= gridInboundReceipts.Rows.Count) selectRowIdx = 0;
            gridInboundReceipts.ClearSelection();
            gridInboundReceipts.Rows[selectRowIdx].Selected = true;
            var selCell0 = gridInboundReceipts.Rows[selectRowIdx].Cells[0].Value;
            SelectInboundReceiptById(selCell0 != null ? selCell0.ToString() : firstMatchedId);
        }

        private void HandlePreviewSelectedInboundReceipt()
        {
            var r = string.IsNullOrEmpty(_selectedInboundReceiptId) ? null : _inboundReceipts.Find(x => SafeString(x, "id") == _selectedInboundReceiptId);
            if (r == null && gridInboundReceipts != null && gridInboundReceipts.SelectedRows.Count > 0)
            {
                r = gridInboundReceipts.SelectedRows[0].Tag as Dictionary<string, object>;
            }
            if (r == null)
            {
                Notify("Chọn một phiếu nhập trong danh sách để xem trước.", true);
                return;
            }
            ShowInboundReceiptPreviewDialog(r);
        }

        private void SelectInboundReceiptById(string receiptId)
        {
            _selectedInboundReceiptId = receiptId;
            gridInboundReceiptItems.Rows.Clear();
            listInboundReceiptEpcs.Clear();
            var r = string.IsNullOrEmpty(receiptId) ? null : _inboundReceipts.Find(x => SafeString(x, "id") == receiptId);
            if (r == null)
            {
                lblInboundReceiptTitle.Text = "Chọn một phiếu nhập để xem chi tiết";
                lblInboundReceiptMeta.Text = "";
                return;
            }
            string sup = SafeString(r, "supplier_name");
            string notes = SafeString(r, "notes");
            lblInboundReceiptTitle.Text = "Phiếu " + SafeString(r, "code");
            lblInboundReceiptMeta.Text = FormatStocktakeTime(SafeString(r, "created_at"))
                + " · Tổng " + SafeInt(r, "total_items", 0) + " thẻ"
                + (sup.Length > 0 ? (" · NCC: " + sup) : "")
                + (notes.Length > 0 ? (" · " + notes) : "");

            object[] lines = r.ContainsKey("items") ? (r["items"] as object[]) : null;
            if (lines == null && r.ContainsKey("items") && r["items"] is List<Dictionary<string, object>>)
            {
                var typed = (List<Dictionary<string, object>>)r["items"];
                lines = new object[typed.Count];
                for (int i = 0; i < typed.Count; i++) lines[i] = typed[i];
            }
            if (lines != null)
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    var line = lines[i] as Dictionary<string, object>;
                    if (line == null) continue;
                    string binCode = SafeString(line, "bin_code");
                    int rowIdx = gridInboundReceiptItems.Rows.Add(
                        i + 1,
                        SafeString(line, "sku"),
                        SafeString(line, "name"),
                        binCode.Length > 0 ? binCode : "-",
                        SafeInt(line, "quantity", 0));
                    gridInboundReceiptItems.Rows[rowIdx].Tag = line;
                }
            }
            if (gridInboundReceiptItems.Rows.Count > 0)
            {
                gridInboundReceiptItems.ClearSelection();
                gridInboundReceiptItems.Rows[0].Selected = true;
                ShowInboundReceiptLineEpcs(gridInboundReceiptItems.Rows[0].Tag as Dictionary<string, object>);
            }
        }

        private void DeleteSelectedInboundReceipt()
        {
            if (string.IsNullOrEmpty(_selectedInboundReceiptId))
            {
                Notify("Chọn một phiếu nhập trong danh sách để xóa.", true);
                return;
            }
            var confirm = MessageBox.Show(
                "Bạn có chắc chắn muốn xóa phiếu nhập này khỏi lịch sử phiếu nhập?\n\nLưu ý: Tồn kho và thẻ RFID đã nhập vẫn được giữ nguyên trong kho.",
                "Xác nhận xóa phiếu nhập",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (confirm == DialogResult.Yes)
            {
                string err;
                if (ApiClient.Instance.DeleteInboundReceipt(_selectedInboundReceiptId, out err))
                {
                    Notify("Đã xóa phiếu nhập thành công.");
                    _selectedInboundReceiptId = null;
                    LoadInboundHistoryData();
                }
                else
                {
                    Notify(string.IsNullOrEmpty(err) ? "Không thể xóa phiếu nhập." : err, true);
                }
            }
        }

        private bool MatchAndSelectProduct(string raw)
        {
            var q = raw.Trim().ToLower();
            if (string.IsNullOrEmpty(q)) return false;
            for (int i = 0; i < _inboundItems.Count; i++)
            {
                var it = _inboundItems[i];
                var sku = SafeString(it, "sku").ToLower();
                var barcode = SafeString(it, "barcode").ToLower();
                if (sku == q || barcode == q || (q.Length >= 3 && sku == q))
                {
                    cmbInboundItem.SelectedIndex = i;
                    return true;
                }
            }
            return false;
        }

        private bool MatchAndSelectBin(string raw)
        {
            var q = raw.Trim().ToLower();
            if (string.IsNullOrEmpty(q)) return false;
            for (int i = 0; i < cmbInboundBin.Items.Count; i++)
            {
                var item = cmbInboundBin.Items[i];
                if (!string.IsNullOrEmpty(item.Value) && item.Text.Trim().ToLower() == q)
                {
                    cmbInboundBin.SelectedIndex = i;
                    return true;
                }
            }
            return false;
        }

        private void LoadInboundData(string selectSupplierCode = null, string selectBinCode = null)
        {
            SafeThread.Run((state) =>
            {
                var warehouses = ApiClient.Instance.GetWarehouses();
                var bins = ApiClient.Instance.GetBins();
                var items = ApiClient.Instance.GetItems();
                var suppliers = ApiClient.Instance.GetSuppliers();
                var receipts = ApiClient.Instance.GetInboundReceipts();
                if (warehouses != null && warehouses.Count > 0)
                {
                    _defaultWarehouseId = SafeString(warehouses[0], "id");
                }
                SafeInvoke(() =>
                {
                    if (receipts != null) _inboundReceipts = receipts;
                    _inboundUpdatingCombos = true;
                    try
                    {
                        string previousBinVal = cmbInboundBin.SelectedItem != null ? cmbInboundBin.SelectedItem.Value : "";
                        string previousItemVal = cmbInboundItem.SelectedItem != null ? cmbInboundItem.SelectedItem.Value : "";
                        string previousSupVal = cmbInboundSupplier.SelectedItem != null ? cmbInboundSupplier.SelectedItem.Value : "";

                        if (bins != null)
                        {
                            _inboundBins = bins;
                            cmbInboundBin.ClearItems();
                            cmbInboundBin.Items.Add(new ComboBoxItem("", "Không chọn ô kệ"));
                            int targetBinIndex = 0;
                            for (int i = 0; i < _inboundBins.Count; i++)
                            {
                                var b = _inboundBins[i];
                                string bid = SafeString(b, "id");
                                string bCode = SafeString(b, "code");
                                cmbInboundBin.Items.Add(new ComboBoxItem(bid, bCode));
                                if (!string.IsNullOrEmpty(selectBinCode) && string.Equals(bCode, selectBinCode, StringComparison.OrdinalIgnoreCase))
                                {
                                    targetBinIndex = i + 1;
                                }
                                else if (string.IsNullOrEmpty(selectBinCode) && !string.IsNullOrEmpty(previousBinVal) && bid == previousBinVal)
                                {
                                    targetBinIndex = i + 1;
                                }
                            }
                            if (cmbInboundBin.Items.Count > 0) cmbInboundBin.SelectedIndex = targetBinIndex;
                        }

                        if (items != null)
                        {
                            _inboundItems = items;
                            cmbInboundItem.ClearItems();
                            int targetItemIdx = 0;
                            for (int i = 0; i < _inboundItems.Count; i++)
                            {
                                var it = _inboundItems[i];
                                string iid = SafeString(it, "id");
                                cmbInboundItem.Items.Add(new ComboBoxItem(iid, SafeString(it, "sku") + "  ·  " + SafeString(it, "name")));
                                if (!string.IsNullOrEmpty(previousItemVal) && iid == previousItemVal)
                                {
                                    targetItemIdx = i;
                                }
                            }
                            if (cmbInboundItem.Items.Count > 0) cmbInboundItem.SelectedIndex = targetItemIdx;
                        }

                        if (suppliers != null)
                        {
                            _inboundSuppliers = suppliers;
                            cmbInboundSupplier.ClearItems();
                            cmbInboundSupplier.Items.Add(new ComboBoxItem("", "Không chọn nhà cung cấp"));
                            int targetSupplierIndex = 0;
                            for (int i = 0; i < _inboundSuppliers.Count; i++)
                            {
                                var s = _inboundSuppliers[i];
                                string sid = SafeString(s, "id");
                                string code = SafeString(s, "code");
                                string sname = SafeString(s, "name");
                                cmbInboundSupplier.Items.Add(new ComboBoxItem(sid, code + "  ·  " + sname));
                                if (!string.IsNullOrEmpty(selectSupplierCode) && string.Equals(code, selectSupplierCode, StringComparison.OrdinalIgnoreCase))
                                {
                                    targetSupplierIndex = i + 1;
                                }
                                else if (string.IsNullOrEmpty(selectSupplierCode) && !string.IsNullOrEmpty(previousSupVal) && sid == previousSupVal)
                                {
                                    targetSupplierIndex = i + 1;
                                }
                            }
                            if (cmbInboundSupplier.Items.Count > 0) cmbInboundSupplier.SelectedIndex = targetSupplierIndex;
                        }
                    }
                    finally
                    {
                        _inboundUpdatingCombos = false;
                    }
                });
            });
        }

        private string ResolveWarehouseIdForBin(string binId)
        {
            string whId = _defaultWarehouseId;
            if (!string.IsNullOrEmpty(binId) && _inboundBins != null)
            {
                for (int i = 0; i < _inboundBins.Count; i++)
                {
                    if (SafeString(_inboundBins[i], "id") == binId)
                    {
                        string bWh = SafeString(_inboundBins[i], "warehouse_id");
                        if (!string.IsNullOrEmpty(bWh)) return bWh;
                    }
                }
            }
            return whId;
        }

        private InboundDraftLine BuildLineFromCurrentCombos()
        {
            var selItem = cmbInboundItem != null ? cmbInboundItem.SelectedItem : null;
            if (selItem == null || string.IsNullOrEmpty(selItem.Value)) return null;
            var itemObj = _inboundItems.Find(x => SafeString(x, "id") == selItem.Value);
            string sku = itemObj != null ? SafeString(itemObj, "sku") : "";
            string itemLabel = itemObj != null ? SafeString(itemObj, "name", selItem.Text) : selItem.Text;

            var selBin = cmbInboundBin != null ? cmbInboundBin.SelectedItem : null;
            string binId = (selBin != null && !string.IsNullOrEmpty(selBin.Value)) ? selBin.Value : "";
            string binCode = !string.IsNullOrEmpty(binId) ? selBin.Text : "";

            return new InboundDraftLine
            {
                ItemId = selItem.Value,
                Sku = sku,
                ItemLabel = itemLabel,
                BinId = binId,
                BinCode = binCode,
                WarehouseId = ResolveWarehouseIdForBin(binId)
            };
        }

        private int FindDraftLineIndex(string itemId, string binId)
        {
            string normBin = binId ?? "";
            for (int i = 0; i < _inboundDraftLines.Count; i++)
            {
                var line = _inboundDraftLines[i];
                if (string.Equals(line.ItemId, itemId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(line.BinId ?? "", normBin, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        private void HandleInboundSelectionComboChanged()
        {
            if (_inboundUpdatingCombos) return;
            if (_inboundActiveLineIndex >= 0 && _inboundActiveLineIndex < _inboundDraftLines.Count)
            {
                var active = _inboundDraftLines[_inboundActiveLineIndex];
                if (active.Epcs.Count == 0)
                {
                    var probe = BuildLineFromCurrentCombos();
                    if (probe != null)
                    {
                        int dupIdx = FindDraftLineIndex(probe.ItemId, probe.BinId);
                        if (dupIdx < 0 || dupIdx == _inboundActiveLineIndex)
                        {
                            active.ItemId = probe.ItemId;
                            active.Sku = probe.Sku;
                            active.ItemLabel = probe.ItemLabel;
                            active.BinId = probe.BinId;
                            active.BinCode = probe.BinCode;
                            active.WarehouseId = probe.WarehouseId;
                            RefreshInboundDraftGrid();
                            RefreshInboundActiveLineView();
                        }
                    }
                }
            }
        }

        private void SyncInboundCombosToActiveLine()
        {
            if (_inboundActiveLineIndex < 0 || _inboundActiveLineIndex >= _inboundDraftLines.Count) return;
            var line = _inboundDraftLines[_inboundActiveLineIndex];
            _inboundUpdatingCombos = true;
            try
            {
                for (int i = 0; i < cmbInboundItem.Items.Count; i++)
                {
                    if (cmbInboundItem.Items[i].Value == line.ItemId)
                    {
                        cmbInboundItem.SelectedIndex = i;
                        break;
                    }
                }
                int binIdx = 0;
                for (int i = 0; i < cmbInboundBin.Items.Count; i++)
                {
                    if (string.Equals(cmbInboundBin.Items[i].Value ?? "", line.BinId ?? "", StringComparison.OrdinalIgnoreCase))
                    {
                        binIdx = i;
                        break;
                    }
                }
                if (cmbInboundBin.Items.Count > 0) cmbInboundBin.SelectedIndex = binIdx;
            }
            finally
            {
                _inboundUpdatingCombos = false;
            }
        }

        private int EnsureTargetInboundLine()
        {
            var probe = BuildLineFromCurrentCombos();
            if (probe == null) return -1;
            if (_inboundActiveLineIndex >= 0 && _inboundActiveLineIndex < _inboundDraftLines.Count)
            {
                var cur = _inboundDraftLines[_inboundActiveLineIndex];
                if (string.Equals(cur.ItemId, probe.ItemId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(cur.BinId ?? "", probe.BinId ?? "", StringComparison.OrdinalIgnoreCase))
                {
                    return _inboundActiveLineIndex;
                }
            }
            int existingIdx = FindDraftLineIndex(probe.ItemId, probe.BinId);
            if (existingIdx >= 0)
            {
                _inboundActiveLineIndex = existingIdx;
                return existingIdx;
            }
            _inboundDraftLines.Add(probe);
            _inboundActiveLineIndex = _inboundDraftLines.Count - 1;
            return _inboundActiveLineIndex;
        }

        private void HandleAddInboundLineClick()
        {
            var probe = BuildLineFromCurrentCombos();
            if (probe == null)
            {
                Notify("Vui lòng chọn sản phẩm cần thêm.", true);
                return;
            }
            int idx = FindDraftLineIndex(probe.ItemId, probe.BinId);
            if (idx >= 0)
            {
                _inboundActiveLineIndex = idx;
                RefreshInboundDraftGrid();
                RefreshInboundActiveLineView();
                Notify("Đã chọn lại dòng " + probe.Sku + " · Tiếp tục quét thẻ RFID.");
                return;
            }
            _inboundDraftLines.Add(probe);
            _inboundActiveLineIndex = _inboundDraftLines.Count - 1;
            RefreshInboundDraftGrid();
            RefreshInboundActiveLineView();
        }

        private void HandleRemoveInboundLine()
        {
            if (_inboundDraftLines.Count == 0)
            {
                Notify("Chưa có dòng sản phẩm nào để xóa.", true);
                return;
            }
            int idx = gridInboundLines.SelectedRows.Count > 0 ? gridInboundLines.SelectedRows[0].Index : _inboundActiveLineIndex;
            if (idx < 0 || idx >= _inboundDraftLines.Count) return;
            var line = _inboundDraftLines[idx];
            for (int i = 0; i < line.Epcs.Count; i++)
            {
                _inboundDraftEpcSet.Remove(line.Epcs[i]);
            }
            _inboundDraftLines.RemoveAt(idx);
            if (_inboundDraftLines.Count == 0) _inboundActiveLineIndex = -1;
            else _inboundActiveLineIndex = Math.Min(idx, _inboundDraftLines.Count - 1);
            RefreshInboundDraftGrid();
            SyncInboundCombosToActiveLine();
            RefreshInboundActiveLineView();
        }

        private void HandleClearActiveInboundLineEpcs()
        {
            if (_inboundActiveLineIndex < 0 || _inboundActiveLineIndex >= _inboundDraftLines.Count)
            {
                return;
            }
            var line = _inboundDraftLines[_inboundActiveLineIndex];
            for (int i = 0; i < line.Epcs.Count; i++)
            {
                _inboundDraftEpcSet.Remove(line.Epcs[i]);
            }
            line.Epcs.Clear();
            line.EpcQuantities.Clear();
            line.BulkEpcs.Clear();
            RefreshInboundDraftGrid();
            RefreshInboundActiveLineView();
        }

        private void ResetInboundDraft(bool regenerateCode)
        {
            if (_inboundRenderTimer != null) _inboundRenderTimer.Stop();
            _inboundDraftLines.Clear();
            _inboundDraftEpcSet.Clear();
            _inboundActiveLineIndex = -1;
            if (regenerateCode && txtInboundReceiptCode != null)
            {
                txtInboundReceiptCode.Text = GenerateInboundReceiptCode();
            }
            if (txtInboundNotes != null) txtInboundNotes.Text = "";
            RefreshInboundDraftGrid();
            RefreshInboundActiveLineView();
        }

        private void ScheduleInboundScanRender()
        {
            if (_inboundRenderTimer == null)
            {
                _inboundRenderTimer = new System.Windows.Forms.Timer { Interval = 100 };
                _inboundRenderTimer.Tick += (s, e) =>
                {
                    _inboundRenderTimer.Stop();
                    if (IsDisposed) return;
                    RefreshInboundDraftGrid();
                    RefreshInboundActiveLineView();
                };
            }
            if (!_inboundRenderTimer.Enabled)
            {
                _inboundRenderTimer.Start();
            }
        }

        private void ScheduleOutboundScanRender(string preferredGroupKey)
        {
            if (!string.IsNullOrEmpty(preferredGroupKey))
            {
                _pendingOutboundGroupKey = preferredGroupKey;
            }
            if (_outboundRenderTimer == null)
            {
                _outboundRenderTimer = new System.Windows.Forms.Timer { Interval = 100 };
                _outboundRenderTimer.Tick += (s, e) =>
                {
                    _outboundRenderTimer.Stop();
                    if (IsDisposed) return;
                    string key = _pendingOutboundGroupKey;
                    _pendingOutboundGroupKey = null;
                    RebuildOutboundGroupedView(key);
                    UpdateOutboundProgress();
                };
            }
            if (!_outboundRenderTimer.Enabled)
            {
                _outboundRenderTimer.Start();
            }
        }

        private void RefreshInboundDraftGrid()
        {
            if (gridInboundLines == null) return;
            _inboundUpdatingGrid = true;
            bool frozen = Ui.BeginFreezeRedraw(gridInboundLines);
            gridInboundLines.SuspendLayout();
            try
            {
                if (gridInboundLines.Rows.Count == _inboundDraftLines.Count)
                {
                    for (int i = 0; i < _inboundDraftLines.Count; i++)
                    {
                        var line = _inboundDraftLines[i];
                        var row = gridInboundLines.Rows[i];
                        row.Cells[0].Value = i + 1;
                        row.Cells[1].Value = line.Sku;
                        row.Cells[2].Value = line.ItemLabel;
                        row.Cells[3].Value = string.IsNullOrEmpty(line.BinCode) ? "-" : line.BinCode;
                        row.Cells[4].Value = line.GetTotalQuantity();
                    }
                }
                else
                {
                    gridInboundLines.Rows.Clear();
                    for (int i = 0; i < _inboundDraftLines.Count; i++)
                    {
                        var line = _inboundDraftLines[i];
                        gridInboundLines.Rows.Add(
                            i + 1,
                            line.Sku,
                            line.ItemLabel,
                            string.IsNullOrEmpty(line.BinCode) ? "-" : line.BinCode,
                            line.GetTotalQuantity());
                    }
                }
                if (_inboundActiveLineIndex >= 0 && _inboundActiveLineIndex < gridInboundLines.Rows.Count)
                {
                    if (gridInboundLines.SelectedRows.Count != 1 || gridInboundLines.SelectedRows[0].Index != _inboundActiveLineIndex)
                    {
                        gridInboundLines.ClearSelection();
                        gridInboundLines.Rows[_inboundActiveLineIndex].Selected = true;
                    }
                }
            }
            finally
            {
                gridInboundLines.ResumeLayout(false);
                Ui.EndFreezeRedraw(gridInboundLines, frozen);
                _inboundUpdatingGrid = false;
            }
        }

        private void RefreshInboundActiveLineView()
        {
            if (listInboundEpcs == null || lblInboundCount == null || lblInboundLineHint == null) return;
            int totalReceiptEpcs = _inboundDraftEpcSet.Count;
            if (_inboundActiveLineIndex < 0 || _inboundActiveLineIndex >= _inboundDraftLines.Count)
            {
                listInboundEpcs.Clear();
                lblInboundCount.Text = "Thẻ RFID dòng đang chọn · 0  (Tổng phiếu: " + totalReceiptEpcs + ")";
                lblInboundLineHint.Text = "";
                lblInboundLineHint.Visible = false;
                return;
            }
            var active = _inboundDraftLines[_inboundActiveLineIndex];
            var displayEpcs = new List<string>(active.Epcs.Count);
            for (int i = 0; i < active.Epcs.Count; i++)
            {
                string epc = active.Epcs[i];
                int q = active.GetEpcQty(epc);
                displayEpcs.Add(active.IsBulkEpc(epc) ? (epc + " (Thùng x" + q + ")") : epc);
            }
            listInboundEpcs.SetItems(displayEpcs);
            lblInboundCount.Text = "Thẻ RFID dòng đang chọn · " + active.Epcs.Count + " thẻ (" + active.GetTotalQuantity() + " SP)  (Tổng phiếu: " + totalReceiptEpcs + " thẻ)";
            lblInboundLineHint.Text = "Đang chọn: " + active.Sku + " · " + active.ItemLabel
                + (string.IsNullOrEmpty(active.BinCode) ? " · Không chọn ô kệ" : (" · Ô " + active.BinCode));
            lblInboundLineHint.Visible = true;
        }

        private void AddInboundEpcs(string raw)
        {
            if (string.IsNullOrEmpty(raw) || _inboundSubmitBusy) return;
            InboundDraftLine candidateLine = null;
            if (_inboundActiveLineIndex >= 0 && _inboundActiveLineIndex < _inboundDraftLines.Count)
            {
                candidateLine = _inboundDraftLines[_inboundActiveLineIndex];
            }
            else
            {
                candidateLine = BuildLineFromCurrentCombos();
            }
            if (candidateLine == null)
            {
                Notify("Vui lòng chọn sản phẩm trong danh mục trước khi quét thẻ.", true);
                return;
            }

            var tags = EpcParser.ExtractEpcs(raw);
            if (tags.Count == 0)
            {
                var fallback = raw.Trim().ToUpperInvariant();
                if (fallback.Length >= 8) tags.Add(fallback);
            }
            if (tags.Count == 0) return;

            DateTime nowUtc = DateTime.UtcNow;
            if (_recentlyCommittedInboundEpcs.Count > 0)
            {
                var expiredRecent = new List<string>();
                foreach (var kv in _recentlyCommittedInboundEpcs)
                {
                    if ((nowUtc - kv.Value).TotalSeconds > 5.0) expiredRecent.Add(kv.Key);
                }
                for (int i = 0; i < expiredRecent.Count; i++) _recentlyCommittedInboundEpcs.Remove(expiredRecent[i]);
            }

            var acceptedEpcs = new List<string>();
            var acceptedSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rejectedInStock = new List<string>();
            var rejectedOtherItem = new List<string>();
            for (int i = 0; i < tags.Count; i++)
            {
                var epc = tags[i];
                if (string.IsNullOrEmpty(epc)) continue;
                if (_inboundDraftEpcSet.Contains(epc) || acceptedSeen.Contains(epc)) continue;
                if (_recentlyCommittedInboundEpcs.ContainsKey(epc)) continue;
                var existingAny = _assetItems != null ? _assetItems.Find(a =>
                    SafeString(a, "rfid_epc").Equals(epc, StringComparison.OrdinalIgnoreCase)) : null;
                if (existingAny != null)
                {
                    string exItemId = SafeString(existingAny, "item_id").Trim();
                    string exSku = SafeString(existingAny, "sku").Trim();
                    bool diffById = !string.IsNullOrEmpty(exItemId) && !string.IsNullOrEmpty(candidateLine.ItemId)
                        && !exItemId.Equals(candidateLine.ItemId, StringComparison.OrdinalIgnoreCase);
                    bool diffBySku = string.IsNullOrEmpty(exItemId) && !string.IsNullOrEmpty(exSku) && !string.IsNullOrEmpty(candidateLine.Sku)
                        && !exSku.Equals(candidateLine.Sku, StringComparison.OrdinalIgnoreCase);
                    if (diffById || diffBySku)
                    {
                        if (!rejectedOtherItem.Contains(epc)) rejectedOtherItem.Add(epc);
                        continue;
                    }
                    if (SafeString(existingAny, "status").Equals("IN_STOCK", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!rejectedInStock.Contains(epc)) rejectedInStock.Add(epc);
                        continue;
                    }
                }
                acceptedSeen.Add(epc);
                acceptedEpcs.Add(epc);
            }

            if ((rejectedOtherItem.Count > 0 || rejectedInStock.Count > 0) && (DateTime.Now - _lastInboundRejectNotify).TotalMilliseconds >= 1800)
            {
                _lastInboundRejectNotify = DateTime.Now;
                if (rejectedOtherItem.Count > 0)
                {
                    string preview = string.Join(", ", rejectedOtherItem.GetRange(0, Math.Min(3, rejectedOtherItem.Count)).ToArray()) + (rejectedOtherItem.Count > 3 ? "..." : "");
                    Notify("Bỏ qua " + rejectedOtherItem.Count + " thẻ đã gắn với mặt hàng khác: " + preview, true);
                }
                else if (rejectedInStock.Count > 0)
                {
                    string preview = string.Join(", ", rejectedInStock.GetRange(0, Math.Min(3, rejectedInStock.Count)).ToArray()) + (rejectedInStock.Count > 3 ? "..." : "");
                    Notify("Bỏ qua " + rejectedInStock.Count + " thẻ đã có trong kho: " + preview, true);
                }
            }

            if (acceptedEpcs.Count == 0) return;

            int prevLineCount = _inboundDraftLines.Count;
            int targetIdx = EnsureTargetInboundLine();
            bool createdLine = _inboundDraftLines.Count != prevLineCount;
            if (targetIdx < 0 || targetIdx >= _inboundDraftLines.Count) return;

            var targetLine = _inboundDraftLines[targetIdx];
            int addedCount = 0;
            for (int i = 0; i < acceptedEpcs.Count; i++)
            {
                string epc = acceptedEpcs[i];
                if (_inboundDraftEpcSet.Add(epc))
                {
                    targetLine.Epcs.Insert(0, epc);
                    targetLine.EpcQuantities[epc] = 1;
                    addedCount++;
                }
            }

            if (addedCount > 0 || createdLine)
            {
                ScheduleInboundScanRender();
            }
        }

        private void AddInboundEpc(string raw)
        {
            AddInboundEpcs(raw);
        }

        private void HandleSubmitInbound()
        {
            if (_inboundSubmitBusy) return;
            var submitLines = new List<Dictionary<string, object>>();
            int totalEpcs = 0;
            int totalUnits = 0;
            for (int i = 0; i < _inboundDraftLines.Count; i++)
            {
                var line = _inboundDraftLines[i];
                if (line.Epcs.Count == 0) continue;
                totalEpcs += line.Epcs.Count;
                totalUnits += line.GetTotalQuantity();
                var epcItems = new List<Dictionary<string, object>>(line.Epcs.Count);
                for (int e = 0; e < line.Epcs.Count; e++)
                {
                    string epc = line.Epcs[e];
                    epcItems.Add(new Dictionary<string, object>
                    {
                        { "epc", epc },
                        { "quantity", line.GetEpcQty(epc) },
                        { "is_bulk", line.IsBulkEpc(epc) ? 1 : 0 }
                    });
                }
                submitLines.Add(new Dictionary<string, object>
                {
                    { "item_id", line.ItemId },
                    { "sku", line.Sku },
                    { "bin_id", line.BinId ?? "" },
                    { "bin_code", line.BinCode ?? "" },
                    { "warehouse_id", line.WarehouseId ?? _defaultWarehouseId ?? "" },
                    { "epcs", new List<string>(line.Epcs) },
                    { "epc_items", epcItems }
                });
            }

            if (submitLines.Count == 0 || totalEpcs == 0)
            {
                Notify("Quét ít nhất một thẻ RFID cho sản phẩm trước khi lưu phiếu nhập.", true);
                return;
            }

            string receiptCode = txtInboundReceiptCode != null ? txtInboundReceiptCode.Text.Trim().ToUpperInvariant() : "";
            if (string.IsNullOrEmpty(receiptCode)) receiptCode = GenerateInboundReceiptCode();
            string notes = txtInboundNotes != null ? txtInboundNotes.Text.Trim() : "";

            var selectedSupplier = cmbInboundSupplier.SelectedItem;
            string supplierId = (selectedSupplier != null && !string.IsNullOrEmpty(selectedSupplier.Value)) ? selectedSupplier.Value : "";
            string supplierName = "";
            if (!string.IsNullOrEmpty(supplierId))
            {
                var supObj = _inboundSuppliers.Find(x => SafeString(x, "id") == supplierId);
                supplierName = supObj != null ? SafeString(supObj, "name") : selectedSupplier.Text;
            }

            _inboundSubmitBusy = true;
            try
            {
                string savedCode;
                int totalSaved;
                string err;
                if (ApiClient.Instance.CreateInboundReceipt(receiptCode, supplierId, supplierName, notes, _defaultWarehouseId, submitLines, out savedCode, out totalSaved, out err))
                {
                    DateTime commitUtc = DateTime.UtcNow;
                    for (int i = 0; i < submitLines.Count; i++)
                    {
                        var sl = submitLines[i];
                        var lineEpcs = sl["epcs"] as List<string>;
                        if (lineEpcs != null && lineEpcs.Count > 0)
                        {
                            for (int e = 0; e < lineEpcs.Count; e++)
                            {
                                string epcKey = (lineEpcs[e] ?? "").Trim().ToUpperInvariant();
                                if (!string.IsNullOrEmpty(epcKey)) _recentlyCommittedInboundEpcs[epcKey] = commitUtc;
                            }
                            ApplyOptimisticAssetStatus(
                                lineEpcs,
                                "IN_STOCK",
                                SafeString(sl, "item_id"),
                                SafeString(sl, "sku"),
                                SafeString(sl, "bin_id"));
                        }
                    }
                    Notify("Đã lưu phiếu nhập " + (savedCode ?? receiptCode) + " · " + submitLines.Count + " dòng · " + (totalSaved > 0 ? totalSaved : totalEpcs) + " thẻ");
                    ResetInboundDraft(true);
                    LoadInboundData();
                    LoadCatalogData();
                }
                else
                {
                    Notify(string.IsNullOrEmpty(err) ? "Không thể lưu phiếu nhập. Kiểm tra kết nối máy chủ." : err, true);
                }
            }
            finally
            {
                _inboundSubmitBusy = false;
            }
        }

        private void LoadCustomersData()
        {
            SafeThread.Run((state) =>
            {
                var list = ApiClient.Instance.GetCustomers();
                SafeInvoke(() =>
                {
                    _customerItems = list ?? new List<Dictionary<string, object>>();
                    FilterCustomersData();
                });
            });
        }

        private void FilterCustomersData()
        {
            if (gridCustomers == null) return;
            string q = txtCustomersSearch != null ? txtCustomersSearch.Text.Trim().ToLower() : "";
            int withPhone = 0;

            Ui.BatchGridUpdate(gridCustomers, () =>
            {
                gridCustomers.Rows.Clear();
                for (int i = 0; i < _customerItems.Count; i++)
                {
                    var c = _customerItems[i];
                    string code = SafeString(c, "code");
                    string name = SafeString(c, "name");
                    string phone = SafeString(c, "phone");
                    string address = SafeString(c, "address");
                    string notes = SafeString(c, "notes");
                    if (!string.IsNullOrEmpty(phone)) withPhone++;

                    if (q.Length > 0 &&
                        !code.ToLower().Contains(q) &&
                        !name.ToLower().Contains(q) &&
                        !phone.ToLower().Contains(q) &&
                        !address.ToLower().Contains(q))
                    {
                        continue;
                    }

                    int rowIdx = gridCustomers.Rows.Add(
                        gridCustomers.Rows.Count + 1,
                        code,
                        name,
                        string.IsNullOrEmpty(phone) ? "-" : phone,
                        string.IsNullOrEmpty(address) ? "-" : address,
                        string.IsNullOrEmpty(notes) ? "-" : notes);
                    gridCustomers.Rows[rowIdx].Tag = c;
                }
            });

            if (statCustomers != null)
            {
                statCustomers.SetItems(
                    new StatItem("Tổng khách hàng", _customerItems.Count.ToString(CultureInfo.InvariantCulture), Theme.Ink),
                    new StatItem("Có số điện thoại", withPhone.ToString(CultureInfo.InvariantCulture), Theme.Accent));
            }
        }

        private Dictionary<string, object> GetSelectedCustomer()
        {
            if (gridCustomers == null || gridCustomers.SelectedRows.Count == 0) return null;
            var row = gridCustomers.SelectedRows[0];
            var cust = row.Tag as Dictionary<string, object>;
            if (cust != null) return cust;
            var codeCol = gridCustomers.Columns["code"];
            int codeIdx = codeCol != null ? codeCol.Index : 1;
            string code = row.Cells[codeIdx].Value != null ? row.Cells[codeIdx].Value.ToString() : "";
            return _customerItems.Find(x => SafeString(x, "code").Equals(code, StringComparison.OrdinalIgnoreCase));
        }

        private void HandleEditSelectedCustomer()
        {
            var cust = GetSelectedCustomer();
            if (cust == null)
            {
                Notify("Chọn một khách hàng trong danh sách để sửa.", true);
                return;
            }
            ShowCustomerDialog(cust);
        }

        private void HandleDeleteSelectedCustomer()
        {
            var cust = GetSelectedCustomer();
            if (cust == null)
            {
                Notify("Chọn một khách hàng trong danh sách để xóa.", true);
                return;
            }
            DeleteCustomer(cust);
        }

        private void DeleteCustomer(Dictionary<string, object> cust)
        {
            if (cust == null)
            {
                Notify("Không tìm thấy thông tin khách hàng.", true);
                return;
            }
            string id = SafeString(cust, "id");
            string code = SafeString(cust, "code");
            string name = SafeString(cust, "name");
            var confirm = MessageBox.Show(
                "Bạn có chắc chắn muốn xóa khách hàng sau?\n\n• Mã KH: " + code + "\n• Tên: " + name,
                "Xác nhận xóa khách hàng",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (confirm == DialogResult.Yes)
            {
                string err;
                if (ApiClient.Instance.DeleteCustomer(id, out err))
                {
                    Notify("Đã xóa khách hàng " + name);
                    LoadCustomersData();
                    LoadPosCustomers();
                }
                else
                {
                    Notify(string.IsNullOrEmpty(err) ? "Không thể xóa khách hàng." : err, true);
                }
            }
        }

        private void LoadCouponsData()
        {
            SafeThread.Run((state) =>
            {
                var coupons = ApiClient.Instance.GetCoupons();
                var items = ApiClient.Instance.GetItems();
                var receipts = ApiClient.Instance.GetInboundReceipts();
                var customers = ApiClient.Instance.GetCustomers();
                SafeInvoke(() =>
                {
                    _couponItems = coupons ?? new List<Dictionary<string, object>>();
                    if (items != null) _catalogItems = items;
                    if (receipts != null) _inboundReceipts = receipts;
                    if (customers != null) _customerItems = customers;
                    FilterCouponsData();
                });
            });
        }

        private static List<string> ParseJsonStringArray(Dictionary<string, object> dict, string key)
        {
            var res = new List<string>();
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return res;
            object raw = dict[key];
            object[] arr = raw as object[];
            if (arr == null && raw is string)
            {
                string s = ((string)raw).Trim();
                if (s.StartsWith("["))
                {
                    try
                    {
                        arr = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(s) as object[];
                    }
                    catch
                    {
                        arr = null;
                    }
                }
                else if (!string.IsNullOrEmpty(s))
                {
                    string[] parts = s.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < parts.Length; i++)
                    {
                        string p = parts[i].Trim();
                        if (!string.IsNullOrEmpty(p) && !res.Contains(p)) res.Add(p);
                    }
                    return res;
                }
            }
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    string p = Convert.ToString(arr[i] ?? "").Trim();
                    if (!string.IsNullOrEmpty(p) && !res.Contains(p)) res.Add(p);
                }
            }
            return res;
        }

        private void FilterCouponsData()
        {
            if (gridCoupons == null) return;
            gridCoupons.Rows.Clear();
            string q = txtCouponsSearch != null ? txtCouponsSearch.Text.Trim().ToLower() : "";
            int activeCount = 0;
            int expiredOrExhaustedCount = 0;

            for (int i = 0; i < _couponItems.Count; i++)
            {
                var cp = _couponItems[i];
                string code = SafeString(cp, "code");
                string dtype = SafeString(cp, "discount_type", "PERCENT").ToUpperInvariant();
                decimal dval = SafeDecimal(cp, "discount_value");
                decimal minOrder = SafeDecimal(cp, "min_order_amount");
                decimal maxDisc = SafeDecimal(cp, "max_discount_amount");
                string expStr = SafeString(cp, "expires_at").Trim();
                int usageLimit = SafeInt(cp, "usage_limit", 0);
                int usedCount = SafeInt(cp, "used_count", 0);
                int isActive = SafeInt(cp, "is_active", 1);
                string scope = SafeString(cp, "apply_scope", "ALL").ToUpperInvariant();

                DateTime expDate = DateTime.MinValue;
                bool hasExpiry = !string.IsNullOrEmpty(expStr) &&
                    (DateTime.TryParseExact(expStr, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out expDate) ||
                     DateTime.TryParse(expStr, CultureInfo.InvariantCulture, DateTimeStyles.None, out expDate));
                bool isExpired = hasExpiry && expDate.Date < DateTime.Today;
                bool isExhausted = usageLimit > 0 && usedCount >= usageLimit;

                string rawStatus;
                string statusText;
                if (isActive == 0)
                {
                    rawStatus = "PAUSED";
                    statusText = "Tạm tắt";
                }
                else if (isExpired)
                {
                    rawStatus = "EXPIRED";
                    statusText = "Hết hạn";
                    expiredOrExhaustedCount++;
                }
                else if (isExhausted)
                {
                    rawStatus = "EXHAUSTED";
                    statusText = "Hết lượt";
                    expiredOrExhaustedCount++;
                }
                else
                {
                    rawStatus = "ACTIVE";
                    statusText = "Đang bật";
                    activeCount++;
                }

                var targetCustomers = ParseJsonStringArray(cp, "target_customers");
                var custSearchTerms = new List<string>();
                var custNames = new List<string>();
                for (int ci = 0; ci < targetCustomers.Count; ci++)
                {
                    string cid = targetCustomers[ci];
                    var cm = _customerItems.Find(x =>
                        SafeString(x, "id").Equals(cid, StringComparison.OrdinalIgnoreCase) ||
                        SafeString(x, "code").Equals(cid, StringComparison.OrdinalIgnoreCase));
                    string cname = cm != null ? SafeString(cm, "name", cid) : cid;
                    string ccode = cm != null ? SafeString(cm, "code") : "";
                    custNames.Add(cname);
                    custSearchTerms.Add(cname);
                    if (!string.IsNullOrEmpty(ccode)) custSearchTerms.Add(ccode);
                }

                var scopeSkus = ParseJsonStringArray(cp, "target_skus");
                var scopeReceipts = ParseJsonStringArray(cp, "target_receipts");
                if (q.Length > 0 && !code.ToLower().Contains(q) &&
                    !string.Join(" ", custSearchTerms.ToArray()).ToLower().Contains(q) &&
                    !string.Join(" ", scopeSkus.ToArray()).ToLower().Contains(q) &&
                    !string.Join(" ", scopeReceipts.ToArray()).ToLower().Contains(q))
                {
                    continue;
                }

                string discountDisplay = dtype == "PERCENT"
                    ? (dval.ToString("0.##", CultureInfo.InvariantCulture) + "%" + (maxDisc > 0m ? (" (Tối đa " + Ui.Money(maxDisc) + ")") : ""))
                    : Ui.Money(dval);
                string minOrderDisplay = minOrder > 0m ? Ui.Money(minOrder) : "Không";
                string usageDisplay = usageLimit > 0 ? (usedCount + " / " + usageLimit) : (usedCount + " / ∞");
                string expiryDisplay = hasExpiry ? expDate.ToString("dd/MM/yyyy") : "Không giới hạn";

                string scopeDisplay = "Toàn bộ đơn hàng";
                if (scope == "ITEMS")
                {
                    scopeDisplay = "Sản phẩm (" + scopeSkus.Count + ")" + (scopeSkus.Count > 0 ? (": " + string.Join(", ", scopeSkus.ToArray())) : "");
                }
                else if (scope == "RECEIPTS")
                {
                    scopeDisplay = "Phiếu nhập (" + scopeReceipts.Count + ")" + (scopeReceipts.Count > 0 ? (": " + string.Join(", ", scopeReceipts.ToArray())) : "");
                    if (scopeSkus.Count > 0)
                    {
                        scopeDisplay = scopeDisplay + " · SP trong phiếu (" + scopeSkus.Count + "): " + string.Join(", ", scopeSkus.ToArray());
                    }
                }
                if (custNames.Count > 0)
                {
                    string custSummary = "Khách hàng (" + custNames.Count + "): " + string.Join(", ", custNames.ToArray());
                    scopeDisplay = scopeDisplay + " · " + custSummary;
                }

                int rowIdx = gridCoupons.Rows.Add(
                    gridCoupons.Rows.Count + 1,
                    code,
                    discountDisplay,
                    minOrderDisplay,
                    scopeDisplay,
                    usageDisplay,
                    expiryDisplay,
                    statusText,
                    rawStatus);
                gridCoupons.Rows[rowIdx].Tag = cp;
            }

            if (statCoupons != null)
            {
                statCoupons.SetItems(
                    new StatItem("Tổng mã", _couponItems.Count.ToString(CultureInfo.InvariantCulture), Theme.Ink),
                    new StatItem("Đang hoạt động", activeCount.ToString(CultureInfo.InvariantCulture), Theme.Success),
                    new StatItem("Hết hạn / Hết lượt", expiredOrExhaustedCount.ToString(CultureInfo.InvariantCulture), expiredOrExhaustedCount > 0 ? Theme.Danger : Theme.Muted));
            }
        }

        private Dictionary<string, object> GetSelectedCoupon()
        {
            if (gridCoupons == null || gridCoupons.SelectedRows.Count == 0) return null;
            var row = gridCoupons.SelectedRows[0];
            var cp = row.Tag as Dictionary<string, object>;
            if (cp != null) return cp;
            var codeCol = gridCoupons.Columns["code"];
            int codeIdx = codeCol != null ? codeCol.Index : 1;
            string code = row.Cells[codeIdx].Value != null ? row.Cells[codeIdx].Value.ToString() : "";
            return _couponItems.Find(x => SafeString(x, "code").Equals(code, StringComparison.OrdinalIgnoreCase));
        }

        private void HandleEditSelectedCoupon()
        {
            var cp = GetSelectedCoupon();
            if (cp == null)
            {
                Notify("Chọn một mã coupon trong danh sách để sửa.", true);
                return;
            }
            ShowCouponDialog(cp);
        }

        private void HandleDeleteSelectedCoupon()
        {
            var cp = GetSelectedCoupon();
            if (cp == null)
            {
                Notify("Chọn một mã coupon trong danh sách để xóa.", true);
                return;
            }
            DeleteCoupon(cp);
        }

        private void DeleteCoupon(Dictionary<string, object> cp)
        {
            if (cp == null)
            {
                Notify("Không tìm thấy thông tin coupon.", true);
                return;
            }
            string id = SafeString(cp, "id");
            string code = SafeString(cp, "code");
            var confirm = MessageBox.Show(
                "Bạn có chắc chắn muốn xóa mã coupon " + code + "?",
                "Xác nhận xóa coupon",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (confirm == DialogResult.Yes)
            {
                string err;
                if (ApiClient.Instance.DeleteCoupon(id, out err))
                {
                    Notify("Đã xóa coupon " + code);
                    LoadCouponsData();
                }
                else
                {
                    Notify(string.IsNullOrEmpty(err) ? "Không thể xóa coupon." : err, true);
                }
            }
        }

        private void LoadOutboundHistoryData()
        {
            SafeThread.Run((state) =>
            {
                var gdns = ApiClient.Instance.GetGdns();
                var items = _catalogItems.Count == 0 ? ApiClient.Instance.GetItems() : null;
                SafeInvoke(() =>
                {
                    _gdnList = gdns ?? new List<Dictionary<string, object>>();
                    if (items != null && items.Count > 0) _catalogItems = items;
                    FilterOutboundHistoryData();
                });
            });
        }

        private static string GetGdnCustomerDisplay(Dictionary<string, object> gdn)
        {
            if (gdn == null) return "Điều chuyển nội bộ";
            string customer = SafeString(gdn, "customer_name").Trim();
            if (customer.Length == 0) customer = SafeString(gdn, "customer").Trim();
            return customer.Length > 0 ? customer : "Điều chuyển nội bộ";
        }

        private int GetGdnPickedTotal(Dictionary<string, object> gdn, out int requiredTotal)
        {
            requiredTotal = 0;
            int pickedTotal = 0;
            bool isCompleted = SafeString(gdn, "status").Equals("COMPLETED", StringComparison.OrdinalIgnoreCase);
            var lines = ParseGdnItems(gdn);
            for (int i = 0; i < lines.Count; i++)
            {
                int req = Math.Max(0, SafeInt(lines[i], "quantity", 0));
                int picked = Math.Max(0, SafeInt(lines[i], "picked_quantity", 0));
                if (isCompleted && picked <= 0 && req > 0) picked = req;
                requiredTotal += req;
                pickedTotal += picked;
            }
            return pickedTotal;
        }

        private void FilterOutboundHistoryData()
        {
            if (gridOutboundHistory == null) return;
            string q = txtOutboundHistorySearch != null ? txtOutboundHistorySearch.Text.Trim().ToLower() : "";

            int completedCount = 0;
            int totalDispatchedQty = 0;
            for (int i = 0; i < _gdnList.Count; i++)
            {
                var g = _gdnList[i];
                bool isComp = SafeString(g, "status").Equals("COMPLETED", StringComparison.OrdinalIgnoreCase);
                if (isComp) completedCount++;
                int dummyReq;
                totalDispatchedQty += GetGdnPickedTotal(g, out dummyReq);
            }
            if (statOutboundHistory != null)
            {
                statOutboundHistory.SetItems(
                    new StatItem("Tổng phiếu", _gdnList.Count.ToString(CultureInfo.InvariantCulture), Theme.Ink),
                    new StatItem("Đã xuất kho", completedCount.ToString(CultureInfo.InvariantCulture), Theme.Success),
                    new StatItem("Tổng SL đã xuất", totalDispatchedQty.ToString(CultureInfo.InvariantCulture), Theme.Accent));
            }

            _outboundHistoryPopulating = true;
            gridOutboundHistory.Rows.Clear();
            int selectRowIdx = 0;
            string firstMatchedId = null;

            for (int i = 0; i < _gdnList.Count; i++)
            {
                var g = _gdnList[i];
                string gid = SafeString(g, "id");
                string code = SafeString(g, "code");
                string customer = GetGdnCustomerDisplay(g);
                string reason = SafeString(g, "reason");
                if (reason.Length == 0) reason = "Xuất điều chuyển";
                string statusRaw = SafeString(g, "status", "PENDING");
                bool isCompleted = statusRaw.Equals("COMPLETED", StringComparison.OrdinalIgnoreCase);
                bool isVerify = string.Equals(GetGdnDeliveryMode(g), "VERIFY", StringComparison.OrdinalIgnoreCase);
                var lines = ParseGdnItems(g);

                bool matched = q.Length == 0
                    || code.ToLower().Contains(q)
                    || customer.ToLower().Contains(q)
                    || reason.ToLower().Contains(q);
                if (!matched)
                {
                    for (int j = 0; j < lines.Count; j++)
                    {
                        string lSku = SafeString(lines[j], "sku").ToLower();
                        string lName = SafeString(lines[j], "name").ToLower();
                        if (lSku.Contains(q) || lName.Contains(q))
                        {
                            matched = true;
                            break;
                        }
                    }
                }
                if (!matched) continue;

                int reqTotal;
                int pickedTotal = GetGdnPickedTotal(g, out reqTotal);
                string qtyText;
                if (isCompleted)
                {
                    qtyText = pickedTotal.ToString(CultureInfo.InvariantCulture);
                }
                else if (isVerify)
                {
                    qtyText = pickedTotal.ToString(CultureInfo.InvariantCulture) + "/" + reqTotal.ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    qtyText = pickedTotal.ToString(CultureInfo.InvariantCulture);
                }

                int rowIdx = gridOutboundHistory.Rows.Add(
                    gid,
                    code,
                    FormatStocktakeTime(SafeString(g, "created_at")),
                    customer,
                    qtyText,
                    StatusText(statusRaw));
                gridOutboundHistory.Rows[rowIdx].Tag = g;
                if (firstMatchedId == null) firstMatchedId = gid;
                if (!string.IsNullOrEmpty(_selectedOutboundHistoryId) && string.Equals(gid, _selectedOutboundHistoryId, StringComparison.OrdinalIgnoreCase))
                {
                    selectRowIdx = rowIdx;
                }
            }
            _outboundHistoryPopulating = false;

            if (gridOutboundHistory.Rows.Count == 0)
            {
                _selectedOutboundHistoryId = null;
                SelectOutboundHistoryById(null);
                return;
            }
            if (selectRowIdx < 0 || selectRowIdx >= gridOutboundHistory.Rows.Count) selectRowIdx = 0;
            gridOutboundHistory.ClearSelection();
            gridOutboundHistory.Rows[selectRowIdx].Selected = true;
            var selCell0 = gridOutboundHistory.Rows[selectRowIdx].Cells[0].Value;
            SelectOutboundHistoryById(selCell0 != null ? selCell0.ToString() : firstMatchedId);
        }

        private Dictionary<string, object> GetSelectedOutboundHistoryGdn()
        {
            var g = string.IsNullOrEmpty(_selectedOutboundHistoryId)
                ? null
                : _gdnList.Find(x => SafeString(x, "id") == _selectedOutboundHistoryId);
            if (g == null && gridOutboundHistory != null && gridOutboundHistory.SelectedRows.Count > 0)
            {
                g = gridOutboundHistory.SelectedRows[0].Tag as Dictionary<string, object>;
            }
            return g;
        }

        private List<OutboundExportLine> BuildOutboundExportLines(Dictionary<string, object> gdn, out bool isVerify)
        {
            var result = new List<OutboundExportLine>();
            isVerify = false;
            if (gdn == null) return result;
            string mode = GetGdnDeliveryMode(gdn);
            isVerify = string.Equals(mode, "VERIFY", StringComparison.OrdinalIgnoreCase);
            bool isCompleted = SafeString(gdn, "status").Equals("COMPLETED", StringComparison.OrdinalIgnoreCase);
            var lines = ParseGdnItems(gdn);

            for (int i = 0; i < lines.Count; i++)
            {
                var ln = lines[i];
                string itemId = SafeString(ln, "item_id");
                string sku = SafeString(ln, "sku");
                string name = SafeString(ln, "name");
                string unit = SafeString(ln, "unit");

                if (string.IsNullOrEmpty(sku) || string.IsNullOrEmpty(name) || string.IsNullOrEmpty(unit))
                {
                    var cat = _catalogItems.Find(c => (!string.IsNullOrEmpty(itemId) && SafeString(c, "id") == itemId)
                        || (!string.IsNullOrEmpty(sku) && SafeString(c, "sku").Equals(sku, StringComparison.OrdinalIgnoreCase)));
                    if (cat != null)
                    {
                        if (string.IsNullOrEmpty(sku)) sku = SafeString(cat, "sku");
                        if (string.IsNullOrEmpty(name)) name = SafeString(cat, "name");
                        if (string.IsNullOrEmpty(unit)) unit = SafeString(cat, "unit");
                    }
                }
                if (string.IsNullOrEmpty(sku)) sku = "-";
                if (string.IsNullOrEmpty(name)) name = sku;
                if (string.IsNullOrEmpty(unit)) unit = "Cái";

                int reqQty = Math.Max(0, SafeInt(ln, "quantity", 0));
                int pickedQty = Math.Max(0, SafeInt(ln, "picked_quantity", 0));
                if (isCompleted && pickedQty <= 0 && reqQty > 0) pickedQty = reqQty;

                string lineStatus;
                if (isCompleted)
                {
                    lineStatus = "Đã xuất kho";
                }
                else if (isVerify)
                {
                    if (reqQty > 0 && pickedQty >= reqQty) lineStatus = "Đủ số lượng";
                    else if (pickedQty > 0) lineStatus = "Đang soạn";
                    else lineStatus = "Chờ quét";
                }
                else
                {
                    lineStatus = pickedQty > 0 ? "Đang soạn" : "Chờ quét";
                }

                var expLine = new OutboundExportLine
                {
                    Sku = sku,
                    Name = name,
                    Unit = unit,
                    RequiredQty = isVerify ? reqQty : 0,
                    PickedQty = pickedQty,
                    StatusText = lineStatus
                };
                expLine.Epcs.AddRange(ExtractOutboundLineEpcs(ln));
                result.Add(expLine);
            }
            return result;
        }

        private void SelectOutboundHistoryById(string gdnId)
        {
            _selectedOutboundHistoryId = gdnId;
            gridOutboundHistoryItems.Rows.Clear();
            listOutboundHistoryEpcs.Clear();

            var g = string.IsNullOrEmpty(gdnId) ? null : _gdnList.Find(x => SafeString(x, "id") == gdnId);
            if (g == null)
            {
                lblOutboundHistoryTitle.Text = "Chọn một phiếu xuất để xem chi tiết";
                lblOutboundHistoryMeta.Text = "";
                return;
            }

            string code = SafeString(g, "code", "-");
            string mode = GetGdnDeliveryMode(g);
            string customer = GetGdnCustomerDisplay(g);
            string reason = SafeString(g, "reason");
            if (reason.Length == 0) reason = "Xuất điều chuyển";
            string statusText = StatusText(SafeString(g, "status", "PENDING"));
            lblOutboundHistoryTitle.Text = "Phiếu " + code + " · " + DeliveryModeText(mode);
            lblOutboundHistoryMeta.Text = FormatStocktakeTime(SafeString(g, "created_at"))
                + " · Đơn vị nhận: " + customer
                + " · Lý do: " + reason
                + " · " + statusText;

            bool isVerify;
            var exportLines = BuildOutboundExportLines(g, out isVerify);
            var rawLines = ParseGdnItems(g);

            for (int i = 0; i < exportLines.Count; i++)
            {
                var el = exportLines[i];
                string reqDisplay = isVerify ? el.RequiredQty.ToString(CultureInfo.InvariantCulture) : "-";
                int rowIdx = gridOutboundHistoryItems.Rows.Add(
                    i + 1,
                    el.Sku,
                    el.Name,
                    el.Unit,
                    reqDisplay,
                    el.PickedQty);
                if (i < rawLines.Count)
                {
                    gridOutboundHistoryItems.Rows[rowIdx].Tag = rawLines[i];
                }
            }

            if (gridOutboundHistoryItems.Rows.Count > 0)
            {
                gridOutboundHistoryItems.ClearSelection();
                gridOutboundHistoryItems.Rows[0].Selected = true;
                ShowOutboundHistoryLineEpcs(gridOutboundHistoryItems.Rows[0].Tag as Dictionary<string, object>);
            }
        }

        private static List<string> ExtractOutboundLineEpcs(Dictionary<string, object> line)
        {
            var epcs = new List<string>();
            if (line == null) return epcs;
            string epcsJson = SafeString(line, "epcs_json", "[]");
            if (string.IsNullOrEmpty(epcsJson) || epcsJson == "[]") return epcs;
            try
            {
                var arr = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(epcsJson) as object[];
                if (arr != null)
                {
                    for (int i = 0; i < arr.Length; i++)
                    {
                        string val = Convert.ToString(arr[i] ?? "").Trim().ToUpperInvariant();
                        if (!string.IsNullOrEmpty(val) && !epcs.Contains(val)) epcs.Add(val);
                    }
                }
            }
            catch
            {
            }
            return epcs;
        }

        private string ResolveGdnCode(string gdnId)
        {
            if (string.IsNullOrEmpty(gdnId)) return "";
            if (_currentGdn != null && string.Equals(SafeString(_currentGdn, "id"), gdnId, StringComparison.Ordinal))
            {
                return SafeString(_currentGdn, "code");
            }
            var found = _gdnList.Find(g => string.Equals(SafeString(g, "id"), gdnId, StringComparison.Ordinal));
            return SafeString(found, "code");
        }

        private bool DeleteGdnRecord(string gdnId, string gdnCode)
        {
            if (string.IsNullOrEmpty(gdnId)) return false;
            string codeToTrack = string.IsNullOrEmpty(gdnCode) ? ResolveGdnCode(gdnId) : gdnCode;
            if (!ApiClient.Instance.DeleteGdn(gdnId)) return false;
            if (SalesChannelManager.IsExternalOrderCode(codeToTrack))
            {
                SalesChannelManager.Instance.MarkExternalOrderDeleted(codeToTrack);
                AppConfig.Save();
                RefreshConfigTombstoneLabel();
            }
            return true;
        }

        private void DeleteSelectedOutboundHistory()
        {
            if (string.IsNullOrEmpty(_selectedOutboundHistoryId))
            {
                Notify("Chọn một phiếu xuất trong danh sách để xóa.", true);
                return;
            }
            var confirm = MessageBox.Show(
                "Bạn có chắc chắn muốn xóa phiếu xuất điều chuyển này khỏi hệ thống?",
                "Xác nhận xóa phiếu điều chuyển",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (confirm == DialogResult.Yes)
            {
                string deletedId = _selectedOutboundHistoryId;
                var selectedObj = GetSelectedOutboundHistoryGdn();
                string deletedCode = SafeString(selectedObj, "code");
                if (DeleteGdnRecord(deletedId, deletedCode))
                {
                    Notify("Đã xóa phiếu điều chuyển thành công.");
                    _selectedOutboundHistoryId = null;
                    if (_selectedGdnId == deletedId)
                    {
                        _selectedGdnId = null;
                        _currentGdn = null;
                        _expectedOutboundItems.Clear();
                        ClearOutboundScans();
                    }
                    LoadOutboundHistoryData();
                }
                else
                {
                    Notify("Không thể xóa phiếu điều chuyển. Kiểm tra kết nối máy chủ.", true);
                }
            }
        }

        private static string SanitizeExcelFileNamePart(string raw)
        {
            string s = (raw ?? "").Trim();
            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < invalid.Length; i++)
            {
                s = s.Replace(invalid[i], '_');
            }
            s = s.Replace(' ', '_');
            return string.IsNullOrEmpty(s) ? "phieu_xuat" : s;
        }

        private void HandleExportSelectedOutboundExcel()
        {
            var gdn = GetSelectedOutboundHistoryGdn();
            if (gdn == null)
            {
                Notify("Chọn một phiếu xuất trong danh sách để xuất Excel.", true);
                return;
            }

            string code = SafeString(gdn, "code", "-");
            string createdTime = FormatStocktakeTime(SafeString(gdn, "created_at"));
            string mode = GetGdnDeliveryMode(gdn);
            bool isVerify;
            var exportLines = BuildOutboundExportLines(gdn, out isVerify);
            string modeText = DeliveryModeText(mode);
            string customer = GetGdnCustomerDisplay(gdn);
            string reason = SafeString(gdn, "reason");
            if (reason.Length == 0) reason = "Xuất điều chuyển";
            string statusText = StatusText(SafeString(gdn, "status", "PENDING"));

            using (var sfd = new SaveFileDialog())
            {
                sfd.Title = "Xuất chi tiết phiếu xuất ra Excel";
                sfd.Filter = "Excel Workbook (*.xlsx)|*.xlsx";
                sfd.DefaultExt = "xlsx";
                sfd.AddExtension = true;
                sfd.FileName = "PhieuXuat_" + SanitizeExcelFileNamePart(code) + ".xlsx";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        ExcelExporter.ExportOutboundGdn(
                            sfd.FileName,
                            code,
                            createdTime,
                            modeText,
                            customer,
                            reason,
                            statusText,
                            isVerify,
                            exportLines);
                        Notify("Đã xuất Excel phiếu " + code + ": " + Path.GetFileName(sfd.FileName));
                    }
                    catch (Exception ex)
                    {
                        Notify("Không thể xuất file Excel: " + ex.Message, true);
                    }
                }
            }
        }

        private string GetGdnDeliveryMode(Dictionary<string, object> gdn)
        {
            if (gdn == null) return "COUNT";
            string mode = SafeString(gdn, "delivery_mode").Trim().ToUpperInvariant();
            if (mode == "VERIFY" || mode == "COUNT") return mode;
            return ParseGdnItems(gdn).Count > 0 ? "VERIFY" : "COUNT";
        }

        private static string DeliveryModeText(string mode)
        {
            return string.Equals(mode, "VERIFY", StringComparison.OrdinalIgnoreCase)
                ? "Theo danh sách"
                : "Xuất tự do";
        }

        private static string GetOutboundGroupKey(string itemId, string sku, string fallbackEpc)
        {
            if (!string.IsNullOrEmpty(itemId)) return "ITEM:" + itemId;
            if (!string.IsNullOrEmpty(sku)) return "SKU:" + sku.Trim().ToUpperInvariant();
            return "EPC:" + (fallbackEpc ?? "").Trim().ToUpperInvariant();
        }

        private List<OutboundGroupRow> BuildOutboundGroups()
        {
            var groups = new Dictionary<string, OutboundGroupRow>(StringComparer.OrdinalIgnoreCase);
            var list = new List<OutboundGroupRow>();
            bool isVerify = string.Equals(GetGdnDeliveryMode(_currentGdn), "VERIFY", StringComparison.OrdinalIgnoreCase);

            if (isVerify)
            {
                for (int i = 0; i < _expectedOutboundItems.Count; i++)
                {
                    var ei = _expectedOutboundItems[i];
                    string eId = SafeString(ei, "item_id");
                    string eSku = SafeString(ei, "sku");
                    string eName = SafeString(ei, "name");
                    if (string.IsNullOrEmpty(eSku) || string.IsNullOrEmpty(eName))
                    {
                        var cat = _catalogItems.Find(c => (!string.IsNullOrEmpty(eId) && SafeString(c, "id") == eId)
                            || (!string.IsNullOrEmpty(eSku) && SafeString(c, "sku").Equals(eSku, StringComparison.OrdinalIgnoreCase)));
                        if (cat != null)
                        {
                            if (string.IsNullOrEmpty(eSku)) eSku = SafeString(cat, "sku");
                            if (string.IsNullOrEmpty(eName)) eName = SafeString(cat, "name");
                        }
                    }
                    string gKey = GetOutboundGroupKey(eId, eSku, "");
                    int expQty = Math.Max(1, SafeInt(ei, "quantity", 1));
                    if (groups.ContainsKey(gKey))
                    {
                        groups[gKey].ExpectedQty += expQty;
                    }
                    else
                    {
                        var row = new OutboundGroupRow
                        {
                            GroupKey = gKey,
                            ItemId = eId,
                            Sku = string.IsNullOrEmpty(eSku) ? "-" : eSku,
                            Name = string.IsNullOrEmpty(eName) ? (string.IsNullOrEmpty(eSku) ? "Sản phẩm" : eSku) : eName,
                            ExpectedQty = expQty,
                            IsExpected = true,
                            IsUnknown = false
                        };
                        groups[gKey] = row;
                        list.Add(row);
                    }
                }
            }

            for (int i = 0; i < _outboundScannedItems.Count; i++)
            {
                var entry = _outboundScannedItems[i];
                string gKey = SafeString(entry, "group_key");
                string epc = SafeString(entry, "epc");
                bool isUnk = entry.ContainsKey("is_unknown") && entry["is_unknown"] is bool && (bool)entry["is_unknown"];
                if (!groups.ContainsKey(gKey))
                {
                    string sku = SafeString(entry, "sku");
                    string name = SafeString(entry, "name");
                    var row = new OutboundGroupRow
                    {
                        GroupKey = gKey,
                        ItemId = SafeString(entry, "item_id"),
                        Sku = isUnk ? "-" : (string.IsNullOrEmpty(sku) ? "-" : sku),
                        Name = isUnk ? "Thẻ chưa có trong kho" : (string.IsNullOrEmpty(name) ? (string.IsNullOrEmpty(sku) ? epc : sku) : name),
                        ExpectedQty = 0,
                        IsExpected = false,
                        IsUnknown = isUnk
                    };
                    groups[gKey] = row;
                    list.Add(row);
                }
                groups[gKey].Epcs.Add(epc);
                groups[gKey].ScannedQty += Math.Max(1, SafeInt(entry, "quantity", 1));
            }

            return list;
        }

        private void LoadOutboundData()
        {
            SafeThread.Run((state) =>
            {
                var gdns = ApiClient.Instance.GetGdns();
                var assets = ApiClient.Instance.GetAssets();
                var customers = ApiClient.Instance.GetCustomers();
                var items = ApiClient.Instance.GetItems();
                SafeInvoke(() =>
                {
                    string prevSelectedId = _selectedGdnId;
                    _gdnList = gdns ?? new List<Dictionary<string, object>>();
                    if (assets != null && assets.Count > 0) _assetItems = assets;
                    if (customers != null) _customerItems = customers;
                    if (items != null && items.Count > 0) _catalogItems = items;

                    int reselectIdx = -1;
                    _outboundPopulating = true;
                    try
                    {
                        Ui.BatchGridUpdate(gridOutbound, () =>
                        {
                            gridOutbound.Rows.Clear();
                            foreach (var g in _gdnList)
                            {
                                var gid = SafeString(g, "id");
                                var customer = SafeString(g, "customer_name");
                                if (customer.Length == 0) customer = SafeString(g, "customer");
                                if (customer.Length == 0) customer = "Điều chuyển nội bộ";
                                var reason = SafeString(g, "reason");
                                if (reason.Length == 0) reason = "Xuất điều chuyển";
                                var modeText = DeliveryModeText(GetGdnDeliveryMode(g));
                                int rIdx = gridOutbound.Rows.Add(gid, SafeString(g, "code"), modeText, customer, reason, StatusText(SafeString(g, "status", "PENDING")));
                                if (!string.IsNullOrEmpty(prevSelectedId) && gid == prevSelectedId) reselectIdx = rIdx;
                            }
                            if (reselectIdx >= 0 && reselectIdx < gridOutbound.Rows.Count)
                            {
                                gridOutbound.ClearSelection();
                                gridOutbound.Rows[reselectIdx].Selected = true;
                                _selectedGdnId = prevSelectedId;
                            }
                            else if (gridOutbound.Rows.Count > 0)
                            {
                                gridOutbound.ClearSelection();
                                gridOutbound.Rows[0].Selected = true;
                                var cellId = gridOutbound.Rows[0].Cells["id"].Value;
                                _selectedGdnId = cellId != null ? cellId.ToString() : null;
                            }
                            else
                            {
                                _selectedGdnId = null;
                            }
                        });
                    }
                    finally
                    {
                        _outboundPopulating = false;
                    }

                    SelectGdnById(_selectedGdnId);
                });
            });
        }

        private List<Dictionary<string, object>> ParseGdnItems(Dictionary<string, object> gdn)
        {
            var result = new List<Dictionary<string, object>>();
            if (gdn == null) return result;

            if (gdn.ContainsKey("items") && gdn["items"] is object[])
            {
                var arr = (object[])gdn["items"];
                for (int i = 0; i < arr.Length; i++)
                {
                    var d = arr[i] as Dictionary<string, object>;
                    if (d != null) result.Add(d);
                }
                if (result.Count > 0) return result;
            }

            var jsonStr = SafeString(gdn, "items_json");
            if (!string.IsNullOrEmpty(jsonStr) && jsonStr != "[]")
            {
                try
                {
                    var parsed = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(jsonStr) as object[];
                    if (parsed != null)
                    {
                        for (int i = 0; i < parsed.Length; i++)
                        {
                            var d = parsed[i] as Dictionary<string, object>;
                            if (d != null) result.Add(d);
                        }
                    }
                }
                catch
                {
                }
            }
            return result;
        }

        private void SelectGdnById(string gdnId)
        {
            _selectedGdnId = gdnId;
            _currentGdn = _gdnList.Find(g => SafeString(g, "id") == gdnId);
            _expectedOutboundItems = ParseGdnItems(_currentGdn);
            _scannedOutboundSet.Clear();
            _outboundScannedItems.Clear();

            string mode = GetGdnDeliveryMode(_currentGdn);
            bool isVerify = (mode == "VERIFY");
            ConfigureOutboundScanColumns(mode);

            if (_currentGdn != null)
            {
                var code = SafeString(_currentGdn, "code");
                var reason = SafeString(_currentGdn, "reason");
                if (reason.Length == 0) reason = "Xuất điều chuyển";
                bool isCompleted = SafeString(_currentGdn, "status").Equals("COMPLETED", StringComparison.OrdinalIgnoreCase);
                lblOutboundStatus.Text = "Phiếu " + code + (reason.Length > 0 ? " · " + reason : "");

                if (isCompleted)
                {
                    var targetTexts = new List<string>();
                    for (int i = 0; i < _expectedOutboundItems.Count; i++)
                    {
                        var it = _expectedOutboundItems[i];
                        var sku = SafeString(it, "sku", "-");
                        var name = SafeString(it, "name", sku);
                        int qty = Math.Max(0, SafeInt(it, "quantity", 0));
                        int picked = SafeInt(it, "picked_quantity", qty);
                        if (picked <= 0 && qty > 0) picked = qty;
                        string gKey = GetOutboundGroupKey(SafeString(it, "item_id"), sku, "");
                        targetTexts.Add((sku != "-" ? (sku + " · ") : "") + name + " (" + (isVerify ? (picked + "/" + qty) : picked.ToString(CultureInfo.InvariantCulture)) + ")");
                        string qtyDisplay = isVerify
                            ? (picked.ToString(CultureInfo.InvariantCulture) + " / " + qty.ToString(CultureInfo.InvariantCulture))
                            : picked.ToString(CultureInfo.InvariantCulture);
                        gridOutboundScan.Rows.Add(i + 1, sku, name, qtyDisplay, "✔ Đã xuất kho", "MATCH", gKey);
                    }
                    lblOutboundTarget.Text = targetTexts.Count > 0
                        ? ("Đã xuất: " + string.Join("; ", targetTexts.ToArray()))
                        : ("Đã xuất " + _expectedOutboundItems.Count + " mặt hàng.");
                }
                else if (isVerify)
                {
                    var targetTexts = new List<string>();
                    for (int i = 0; i < _expectedOutboundItems.Count; i++)
                    {
                        var it = _expectedOutboundItems[i];
                        var sku = SafeString(it, "sku");
                        var name = SafeString(it, "name");
                        int qty = Math.Max(1, SafeInt(it, "quantity", 1));
                        targetTexts.Add((string.IsNullOrEmpty(sku) ? "" : (sku + " · ")) + name + " (" + qty + ")");
                    }
                    lblOutboundTarget.Text = "Cần xuất: " + string.Join("; ", targetTexts.ToArray());
                    RebuildOutboundGroupedView(null);
                }
                else
                {
                    lblOutboundTarget.Text = "Quét thẻ RFID để ghi nhận sản phẩm xuất kho.";
                    RebuildOutboundGroupedView(null);
                }
            }
            else
            {
                lblOutboundStatus.Text = "Chọn một phiếu điều chuyển để kiểm hàng";
                lblOutboundTarget.Text = "Chưa chọn phiếu điều chuyển";
            }
            UpdateOutboundProgress();
        }

        private void ClearOutboundScans()
        {
            if (_outboundRenderTimer != null) _outboundRenderTimer.Stop();
            _pendingOutboundGroupKey = null;
            _scannedOutboundSet.Clear();
            _outboundScannedItems.Clear();
            if (_currentGdn != null && SafeString(_currentGdn, "status").Equals("COMPLETED", StringComparison.OrdinalIgnoreCase))
            {
                UpdateOutboundProgress();
                return;
            }
            RebuildOutboundGroupedView(null);
            UpdateOutboundProgress();
        }

        private void RebuildOutboundGroupedView(string preferredGroupKey)
        {
            string prevGroupKey = null;
            if (preferredGroupKey == null && gridOutboundScan.SelectedRows.Count > 0 && gridOutboundScan.Columns.Contains("group_key"))
            {
                var val = gridOutboundScan.SelectedRows[0].Cells["group_key"].Value;
                if (val != null) prevGroupKey = val.ToString();
            }
            string targetKey = preferredGroupKey ?? prevGroupKey;

            string mode = GetGdnDeliveryMode(_currentGdn);
            bool isVerify = (mode == "VERIFY");
            if (!string.Equals(gridOutboundScan.Tag as string, isVerify ? "VERIFY" : "COUNT", StringComparison.OrdinalIgnoreCase))
            {
                ConfigureOutboundScanColumns(mode);
            }

            var groups = BuildOutboundGroups();
            int selectRowIdx = -1;
            bool frozen = Ui.BeginFreezeRedraw(gridOutboundScan);
            gridOutboundScan.SuspendLayout();
            try
            {
                gridOutboundScan.Rows.Clear();
            for (int i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                int scanned = g.ScannedQty;
                string rawResult;
                string matchDisplay;
                string qtyDisplay;

                if (g.IsUnknown)
                {
                    rawResult = "UNKNOWN";
                    qtyDisplay = scanned.ToString(CultureInfo.InvariantCulture);
                    matchDisplay = "⚠ Chưa có trong kho";
                }
                else if (isVerify)
                {
                    if (!g.IsExpected)
                    {
                        rawResult = "WRONG";
                        qtyDisplay = scanned.ToString(CultureInfo.InvariantCulture);
                        matchDisplay = "✖ Hàng khác";
                    }
                    else if (scanned == 0)
                    {
                        rawResult = "PENDING";
                        qtyDisplay = "0 / " + g.ExpectedQty.ToString(CultureInfo.InvariantCulture);
                        matchDisplay = "Chờ quét";
                    }
                    else if (scanned < g.ExpectedQty)
                    {
                        rawResult = "SHORT";
                        qtyDisplay = scanned.ToString(CultureInfo.InvariantCulture) + " / " + g.ExpectedQty.ToString(CultureInfo.InvariantCulture);
                        matchDisplay = "Thiếu " + (g.ExpectedQty - scanned);
                    }
                    else if (scanned == g.ExpectedQty)
                    {
                        rawResult = "MATCH";
                        qtyDisplay = scanned.ToString(CultureInfo.InvariantCulture) + " / " + g.ExpectedQty.ToString(CultureInfo.InvariantCulture);
                        matchDisplay = "✔ Đủ";
                    }
                    else
                    {
                        rawResult = "EXCESS";
                        qtyDisplay = scanned.ToString(CultureInfo.InvariantCulture) + " / " + g.ExpectedQty.ToString(CultureInfo.InvariantCulture);
                        matchDisplay = "⚠ Thừa " + (scanned - g.ExpectedQty);
                    }
                }
                else
                {
                    rawResult = "MATCH";
                    qtyDisplay = scanned.ToString(CultureInfo.InvariantCulture);
                    matchDisplay = "✔ Hợp lệ";
                }

                int rowIdx = gridOutboundScan.Rows.Add(i + 1, g.Sku, g.Name, qtyDisplay, matchDisplay, rawResult, g.GroupKey);

                if (!string.IsNullOrEmpty(targetKey) && string.Equals(g.GroupKey, targetKey, StringComparison.OrdinalIgnoreCase))
                {
                    selectRowIdx = rowIdx;
                }
            }

                if (gridOutboundScan.Rows.Count > 0)
                {
                    gridOutboundScan.ClearSelection();
                    int idx = (selectRowIdx >= 0 && selectRowIdx < gridOutboundScan.Rows.Count) ? selectRowIdx : 0;
                    gridOutboundScan.Rows[idx].Selected = true;
                }
            }
            finally
            {
                gridOutboundScan.ResumeLayout(false);
                Ui.EndFreezeRedraw(gridOutboundScan, frozen);
            }
        }

        private string GetSelectedOutboundGroupKey(out string rowLabel)
        {
            rowLabel = "";
            if (gridOutboundScan.SelectedRows.Count == 0 || !gridOutboundScan.Columns.Contains("group_key")) return null;
            var row = gridOutboundScan.SelectedRows[0];
            var gkVal = row.Cells["group_key"].Value;
            string groupKey = gkVal != null ? gkVal.ToString() : null;
            string skuVal = gridOutboundScan.Columns.Contains("sku") ? Convert.ToString(row.Cells["sku"].Value ?? "") : "";
            string nameVal = gridOutboundScan.Columns.Contains("name") ? Convert.ToString(row.Cells["name"].Value ?? "") : "";
            rowLabel = (!string.IsNullOrEmpty(skuVal) && skuVal != "-") ? (skuVal + " · " + nameVal) : nameVal;
            return groupKey;
        }

        private int GetSelectedOutboundGroupScannedCount()
        {
            string rowLabel;
            string groupKey = GetSelectedOutboundGroupKey(out rowLabel);
            if (string.IsNullOrEmpty(groupKey)) return 0;
            int count = 0;
            for (int i = 0; i < _outboundScannedItems.Count; i++)
            {
                if (string.Equals(SafeString(_outboundScannedItems[i], "group_key"), groupKey, StringComparison.OrdinalIgnoreCase))
                {
                    count++;
                }
            }
            return count;
        }

        private void RemoveLastOutboundEpcOfSelectedGroup()
        {
            if (_currentGdn == null || SafeString(_currentGdn, "status").Equals("COMPLETED", StringComparison.OrdinalIgnoreCase)) return;
            string rowLabel;
            string groupKey = GetSelectedOutboundGroupKey(out rowLabel);
            if (string.IsNullOrEmpty(groupKey)) return;
            for (int i = _outboundScannedItems.Count - 1; i >= 0; i--)
            {
                if (string.Equals(SafeString(_outboundScannedItems[i], "group_key"), groupKey, StringComparison.OrdinalIgnoreCase))
                {
                    string epc = SafeString(_outboundScannedItems[i], "epc");
                    _scannedOutboundSet.Remove(epc);
                    _outboundScannedItems.RemoveAt(i);
                    break;
                }
            }
            RebuildOutboundGroupedView(groupKey);
            UpdateOutboundProgress();
        }

        private void EditSelectedOutboundGroupQty()
        {
            if (_currentGdn == null || SafeString(_currentGdn, "status").Equals("COMPLETED", StringComparison.OrdinalIgnoreCase)) return;
            if (gridOutboundScan.SelectedRows.Count == 0 || !gridOutboundScan.Columns.Contains("group_key")) return;
            var gkVal = gridOutboundScan.SelectedRows[0].Cells["group_key"].Value;
            if (gkVal == null) return;
            string groupKey = gkVal.ToString();

            var bulkEntries = new List<Dictionary<string, object>>();
            for (int i = 0; i < _outboundScannedItems.Count; i++)
            {
                var ent = _outboundScannedItems[i];
                if (string.Equals(SafeString(ent, "group_key"), groupKey, StringComparison.OrdinalIgnoreCase) && SafeInt(ent, "is_bulk", 0) == 1)
                {
                    bulkEntries.Add(ent);
                }
            }
            if (bulkEntries.Count == 0)
            {
                Notify("Dòng này chỉ có thẻ lẻ (mỗi thẻ 1 sản phẩm).", true);
                return;
            }

            var target = bulkEntries[bulkEntries.Count - 1];
            string epc = SafeString(target, "epc");
            int avail = Math.Max(1, SafeInt(target, "avail_qty", 1));
            int curQty = Math.Max(1, SafeInt(target, "quantity", avail));

            using (var dlg = new Form())
            {
                dlg.Text = "Chỉnh số lượng xuất - " + epc;
                dlg.Size = new Size(340, 175);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;

                var lbl = new Label { Text = "Mã EPC: " + epc + " (Tồn trong thùng: " + avail + ")", Left = 16, Top = 16, Width = 290, Font = Theme.Small };
                var num = new NumericUpDown { Left = 16, Top = 46, Width = 290, Minimum = 1, Maximum = avail, Value = Math.Min(avail, curQty), Font = Theme.Body };
                var btnOk = new SoftButton("Xác nhận", ButtonKind.Primary, "check") { Left = 186, Top = 90, Width = 120 };
                btnOk.Click += (s2, e2) => { dlg.DialogResult = DialogResult.OK; dlg.Close(); };
                dlg.Controls.Add(lbl);
                dlg.Controls.Add(num);
                dlg.Controls.Add(btnOk);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    target["quantity"] = (int)num.Value;
                    RebuildOutboundGroupedView(groupKey);
                    UpdateOutboundProgress();
                }
            }
        }

        private void RemoveSelectedOutboundGroupRow()
        {
            if (_currentGdn == null || SafeString(_currentGdn, "status").Equals("COMPLETED", StringComparison.OrdinalIgnoreCase)) return;
            if (gridOutboundScan.SelectedRows.Count == 0 || !gridOutboundScan.Columns.Contains("group_key")) return;
            var gkVal = gridOutboundScan.SelectedRows[0].Cells["group_key"].Value;
            if (gkVal == null) return;
            string groupKey = gkVal.ToString();

            for (int i = _outboundScannedItems.Count - 1; i >= 0; i--)
            {
                if (string.Equals(SafeString(_outboundScannedItems[i], "group_key"), groupKey, StringComparison.OrdinalIgnoreCase))
                {
                    string epc = SafeString(_outboundScannedItems[i], "epc");
                    _scannedOutboundSet.Remove(epc);
                    _outboundScannedItems.RemoveAt(i);
                }
            }
            RebuildOutboundGroupedView(groupKey);
            UpdateOutboundProgress();
        }

        private void UpdateOutboundProgress()
        {
            if (string.IsNullOrEmpty(_selectedGdnId) || _currentGdn == null)
            {
                if (panelOutboundBottomRow != null) panelOutboundBottomRow.Visible = false;
                lblOutboundStatus.Text = "Chọn một phiếu điều chuyển để kiểm hàng";
                lblOutboundTarget.Text = "Chưa chọn phiếu điều chuyển";
                lblOutboundProgress.Text = "Chọn phiếu điều chuyển từ danh sách bên trái để bắt đầu quét thẻ.";
                lblOutboundProgress.ForeColor = Theme.Muted;
                return;
            }

            if (SafeString(_currentGdn, "status").Equals("COMPLETED", StringComparison.OrdinalIgnoreCase))
            {
                if (panelOutboundBottomRow != null) panelOutboundBottomRow.Visible = false;
                lblOutboundProgress.Text = "✔ Đã hoàn tất xuất kho.";
                lblOutboundProgress.ForeColor = Theme.Success;
                return;
            }

            if (panelOutboundBottomRow != null) panelOutboundBottomRow.Visible = true;

            bool isVerify = string.Equals(GetGdnDeliveryMode(_currentGdn), "VERIFY", StringComparison.OrdinalIgnoreCase);
            var groups = BuildOutboundGroups();

            if (!isVerify)
            {
                int validCount = 0;
                int unknownCount = 0;
                int productRows = 0;
                for (int i = 0; i < groups.Count; i++)
                {
                    if (groups[i].IsUnknown)
                    {
                        unknownCount += groups[i].Epcs.Count;
                    }
                    else
                    {
                        productRows++;
                        validCount += groups[i].ScannedQty;
                    }
                }
                if (_outboundScannedItems.Count == 0)
                {
                    lblOutboundProgress.Text = "Chưa quét thẻ nào · Đưa thẻ RFID vào vùng đọc để hiển thị sản phẩm và số lượng.";
                    lblOutboundProgress.ForeColor = Theme.Muted;
                }
                else if (unknownCount > 0)
                {
                    lblOutboundProgress.Text = "Chú ý: Có " + unknownCount + " thẻ chưa có trong kho · Hợp lệ xuất: " + validCount + " sản phẩm (" + productRows + " mặt hàng).";
                    lblOutboundProgress.ForeColor = Theme.Warn;
                }
                else
                {
                    lblOutboundProgress.Text = "✔ Đã quét " + validCount + " sản phẩm (" + productRows + " mặt hàng), sẵn sàng xuất kho.";
                    lblOutboundProgress.ForeColor = Theme.Success;
                }
                return;
            }

            int totalRequired = 0;
            int matchedCap = 0;
            int totalExpectedScanned = 0;
            int excessCount = 0;
            int wrongCount = 0;
            int unknownVerifyCount = 0;
            for (int i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                if (g.IsUnknown)
                {
                    unknownVerifyCount += g.Epcs.Count;
                }
                else if (g.IsExpected)
                {
                    totalRequired += g.ExpectedQty;
                    totalExpectedScanned += g.ScannedQty;
                    matchedCap += Math.Min(g.ScannedQty, g.ExpectedQty);
                    if (g.ScannedQty > g.ExpectedQty) excessCount += (g.ScannedQty - g.ExpectedQty);
                }
                else
                {
                    wrongCount += g.Epcs.Count;
                }
            }

            if (_outboundScannedItems.Count == 0)
            {
                lblOutboundProgress.Text = "Chờ quét đối chiếu: 0/" + totalRequired + " sản phẩm.";
                lblOutboundProgress.ForeColor = Theme.Muted;
            }
            else if (wrongCount > 0)
            {
                lblOutboundProgress.Text = "CẢNH BÁO: Phát hiện " + wrongCount + " thẻ HÀNG KHÁC (sai sản phẩm)! Đúng: " + matchedCap + "/" + totalRequired;
                lblOutboundProgress.ForeColor = Theme.Danger;
            }
            else if (excessCount > 0)
            {
                lblOutboundProgress.Text = "⚠ QUÉT THỪA: " + totalExpectedScanned + "/" + totalRequired + " sản phẩm (Thừa " + excessCount + " vượt SL phiếu)! Vui lòng xóa bớt.";
                lblOutboundProgress.ForeColor = Theme.Danger;
            }
            else if (unknownVerifyCount > 0)
            {
                lblOutboundProgress.Text = "Chú ý: Có " + unknownVerifyCount + " thẻ chưa có trong kho. Đúng: " + matchedCap + "/" + totalRequired;
                lblOutboundProgress.ForeColor = Theme.Warn;
            }
            else if (matchedCap == totalRequired && totalRequired > 0)
            {
                lblOutboundProgress.Text = "✔ Đã quét đủ " + matchedCap + "/" + totalRequired + " sản phẩm khớp 100% phiếu. Sẵn sàng xuất kho.";
                lblOutboundProgress.ForeColor = Theme.Success;
            }
            else
            {
                lblOutboundProgress.Text = "Đang đối chiếu: " + matchedCap + "/" + totalRequired + " sản phẩm (Còn thiếu " + Math.Max(0, totalRequired - matchedCap) + ").";
                lblOutboundProgress.ForeColor = Theme.Ink;
            }
        }

        private void ProcessOutboundTag(string rawTag)
        {
            if (string.IsNullOrEmpty(_selectedGdnId) || _currentGdn == null)
            {
                return;
            }

            if (SafeString(_currentGdn, "status").Equals("COMPLETED", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string tag = rawTag != null ? rawTag.Trim().ToUpperInvariant() : "";
            if (string.IsNullOrEmpty(tag)) return;

            if (_scannedOutboundSet.Contains(tag)) return;

            var asset = _assetItems.Find(a => SafeString(a, "rfid_epc").Equals(tag, StringComparison.OrdinalIgnoreCase));
            if (asset != null)
            {
                string assetStatus = SafeString(asset, "status").ToUpperInvariant();
                if (assetStatus != "IN_STOCK")
                {
                    if ((DateTime.Now - _lastOutboundRejectNotify).TotalSeconds >= 2.5)
                    {
                        _lastOutboundRejectNotify = DateTime.Now;
                        Notify("Thẻ " + tag + " đã xuất kho hoặc đã bán, không còn trong tồn kho.", true);
                    }
                    return;
                }
            }
            else if (tag.Length >= 16)
            {
                return;
            }

            int assetAvailQty = asset != null ? Math.Max(1, SafeInt(asset, "quantity", 1)) : 1;
            bool assetIsBulk = asset != null && SafeInt(asset, "is_bulk", 0) == 1;
            int scanQty = assetIsBulk ? assetAvailQty : 1;
            string tagItemId = asset != null ? SafeString(asset, "item_id") : "";
            string tagSku = asset != null ? SafeString(asset, "sku") : "";
            string tagName = asset != null ? SafeString(asset, "name") : "";

            if (string.IsNullOrEmpty(tagName) || string.IsNullOrEmpty(tagSku) || string.IsNullOrEmpty(tagItemId))
            {
                var cat = _catalogItems.Find(c => (!string.IsNullOrEmpty(tagItemId) && SafeString(c, "id") == tagItemId)
                    || (!string.IsNullOrEmpty(tagSku) && SafeString(c, "sku").Equals(tagSku, StringComparison.OrdinalIgnoreCase))
                    || SafeString(c, "sku").Equals(tag, StringComparison.OrdinalIgnoreCase)
                    || SafeString(c, "barcode").Equals(tag, StringComparison.OrdinalIgnoreCase));
                if (cat != null)
                {
                    if (string.IsNullOrEmpty(tagItemId)) tagItemId = SafeString(cat, "id");
                    if (string.IsNullOrEmpty(tagSku)) tagSku = SafeString(cat, "sku");
                    if (string.IsNullOrEmpty(tagName)) tagName = SafeString(cat, "name");
                }
            }

            bool isVerify = string.Equals(GetGdnDeliveryMode(_currentGdn), "VERIFY", StringComparison.OrdinalIgnoreCase);
            bool isKnownProduct = (!string.IsNullOrEmpty(tagName) || asset != null || !string.IsNullOrEmpty(tagSku));

            string groupKey;
            bool isUnknown = false;
            string alertType = "MATCH";
            string displayProd = !string.IsNullOrEmpty(tagName)
                ? ((string.IsNullOrEmpty(tagSku) ? "" : (tagSku + " · ")) + tagName)
                : (!string.IsNullOrEmpty(tagSku) ? tagSku : "Không xác định");

            if (!isVerify)
            {
                if (isKnownProduct)
                {
                    groupKey = GetOutboundGroupKey(tagItemId, tagSku, tag);
                }
                else
                {
                    groupKey = "UNKNOWN_GROUP";
                    isUnknown = true;
                    alertType = "UNKNOWN";
                }
            }
            else
            {
                var expected = _expectedOutboundItems.Find(ei =>
                    (!string.IsNullOrEmpty(tagItemId) && SafeString(ei, "item_id") == tagItemId)
                    || (!string.IsNullOrEmpty(tagSku) && SafeString(ei, "sku").Equals(tagSku, StringComparison.OrdinalIgnoreCase)));

                if (expected != null)
                {
                    string expId = SafeString(expected, "item_id");
                    string expSku = SafeString(expected, "sku");
                    string expName = SafeString(expected, "name");
                    if (string.IsNullOrEmpty(tagItemId)) tagItemId = expId;
                    if (string.IsNullOrEmpty(tagSku)) tagSku = expSku;
                    if (string.IsNullOrEmpty(tagName)) tagName = expName;
                    groupKey = GetOutboundGroupKey(expId, expSku, tag);
                    int prevInGroup = 0;
                    for (int i = 0; i < _outboundScannedItems.Count; i++)
                    {
                        if (string.Equals(SafeString(_outboundScannedItems[i], "group_key"), groupKey, StringComparison.OrdinalIgnoreCase))
                        {
                            prevInGroup += Math.Max(1, SafeInt(_outboundScannedItems[i], "quantity", 1));
                        }
                    }
                    int maxAllowed = 0;
                    for (int i = 0; i < _expectedOutboundItems.Count; i++)
                    {
                        var ei = _expectedOutboundItems[i];
                        string rowKey = GetOutboundGroupKey(SafeString(ei, "item_id"), SafeString(ei, "sku"), "");
                        if (string.Equals(rowKey, groupKey, StringComparison.OrdinalIgnoreCase))
                        {
                            maxAllowed += Math.Max(1, SafeInt(ei, "quantity", 1));
                        }
                    }
                    if (maxAllowed <= 0) maxAllowed = 1;
                    if (assetIsBulk && prevInGroup < maxAllowed)
                    {
                        scanQty = Math.Min(assetAvailQty, maxAllowed - prevInGroup);
                    }
                    if (prevInGroup + scanQty > maxAllowed) alertType = "EXCESS";
                }
                else if (isKnownProduct)
                {
                    groupKey = "WRONG:" + GetOutboundGroupKey(tagItemId, tagSku, tag);
                    alertType = "WRONG";
                }
                else
                {
                    groupKey = "UNKNOWN_GROUP";
                    isUnknown = true;
                    alertType = "UNKNOWN";
                }
            }

            _scannedOutboundSet.Add(tag);
            _outboundScannedItems.Add(new Dictionary<string, object>
            {
                { "epc", tag },
                { "item_id", tagItemId },
                { "sku", tagSku },
                { "name", tagName },
                { "group_key", groupKey },
                { "quantity", scanQty },
                { "is_bulk", assetIsBulk ? 1 : 0 },
                { "avail_qty", assetAvailQty },
                { "is_unknown", isUnknown }
            });

            ScheduleOutboundScanRender(groupKey);

            if ((alertType == "WRONG" || alertType == "EXCESS") && (DateTime.Now - _lastOutboundAlertNotify).TotalMilliseconds >= 1200)
            {
                _lastOutboundAlertNotify = DateTime.Now;
                if (alertType == "WRONG")
                {
                    Notify("Cảnh báo: Thẻ " + tag + " là hàng khác (" + displayProd + ") không thuộc phiếu xuất!", true);
                }
                else if (alertType == "EXCESS")
                {
                    Notify("Cảnh báo quét thừa: Sản phẩm " + displayProd + " đã vượt quá số lượng trên phiếu xuất!", true);
                }
            }
        }

        private string ValidateOutboundDispatch(out List<string> validEpcs, out string blockTitle)
        {
            validEpcs = new List<string>();
            blockTitle = "Không thể xuất điều chuyển";
            if (_currentGdn == null) return "Chọn một phiếu điều chuyển trước.";

            bool isVerify = string.Equals(GetGdnDeliveryMode(_currentGdn), "VERIFY", StringComparison.OrdinalIgnoreCase);
            var groups = BuildOutboundGroups();

            int wrongCount = 0;
            int excessCount = 0;
            int unknownCount = 0;
            var missingDetails = new List<string>();
            var excessDetails = new List<string>();

            for (int i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                if (g.IsUnknown)
                {
                    unknownCount += g.Epcs.Count;
                    continue;
                }
                if (isVerify && !g.IsExpected)
                {
                    wrongCount += g.Epcs.Count;
                    continue;
                }

                for (int e = 0; e < g.Epcs.Count; e++)
                {
                    if (!validEpcs.Contains(g.Epcs[e])) validEpcs.Add(g.Epcs[e]);
                }

                if (isVerify && g.IsExpected)
                {
                    string lbl = (!string.IsNullOrEmpty(g.Sku) && g.Sku != "-") ? g.Sku : g.Name;
                    if (g.ScannedQty < g.ExpectedQty)
                    {
                        missingDetails.Add(lbl + " (thiếu " + (g.ExpectedQty - g.ScannedQty) + ", mới " + g.ScannedQty + "/" + g.ExpectedQty + ")");
                    }
                    else if (g.ScannedQty > g.ExpectedQty)
                    {
                        int over = g.ScannedQty - g.ExpectedQty;
                        excessCount += over;
                        excessDetails.Add(lbl + " (thừa " + over + ")");
                    }
                }
            }

            if (wrongCount > 0)
            {
                blockTitle = "Cảnh báo sai sản phẩm";
                return "Phát hiện " + wrongCount + " thẻ HÀNG KHÁC không thuộc phiếu điều chuyển này!\n\nVui lòng xóa các sản phẩm sai khỏi danh sách trước khi xác nhận xuất kho.";
            }

            if (excessCount > 0)
            {
                blockTitle = "Cảnh báo quét thừa số lượng";
                return "Phát hiện quét thừa " + excessCount + " thẻ vượt quá số lượng yêu cầu: " + string.Join(", ", excessDetails.ToArray()) + "\n\nVui lòng chuột phải hoặc nhấn đúp vào dòng sản phẩm để xóa bớt thẻ thừa trước khi xác nhận.";
            }

            if (unknownCount > 0)
            {
                blockTitle = "Thẻ chưa có trong kho";
                return "Phát hiện " + unknownCount + " thẻ chưa có dữ liệu trong kho.\n\nVui lòng xóa các thẻ chưa xác định khỏi danh sách trước khi xác nhận xuất kho.";
            }

            if (isVerify && missingDetails.Count > 0)
            {
                blockTitle = "Chưa đủ số lượng";
                return "Vui lòng quét đủ số lượng theo phiếu trước khi xác nhận xuất kho.\n\nSản phẩm chưa đủ: " + string.Join(", ", missingDetails.ToArray());
            }

            if (validEpcs.Count == 0)
            {
                blockTitle = "Chưa có thẻ hợp lệ";
                return "Chưa quét thẻ RFID hợp lệ nào cho phiếu điều chuyển này.";
            }

            return null;
        }

        private void HandleConfirmDispatch()
        {
            if (string.IsNullOrEmpty(_selectedGdnId) || _currentGdn == null)
            {
                Notify("Chọn một phiếu điều chuyển trước.", true);
                return;
            }

            if (SafeString(_currentGdn, "status").Equals("COMPLETED", StringComparison.OrdinalIgnoreCase))
            {
                Notify("Phiếu điều chuyển này đã hoàn tất xuất kho.", true);
                return;
            }

            List<string> validEpcs;
            string blockTitle;
            string blockMsg = ValidateOutboundDispatch(out validEpcs, out blockTitle);
            if (!string.IsNullOrEmpty(blockMsg))
            {
                MessageBox.Show(blockMsg, blockTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var scannedItemsPayload = new List<Dictionary<string, object>>();
            int totalDispatchedUnits = 0;
            for (int v = 0; v < validEpcs.Count; v++)
            {
                string epc = validEpcs[v];
                var found = _outboundScannedItems.Find(x => SafeString(x, "epc").Equals(epc, StringComparison.OrdinalIgnoreCase));
                int q = found != null ? Math.Max(1, SafeInt(found, "quantity", 1)) : 1;
                totalDispatchedUnits += q;
                scannedItemsPayload.Add(new Dictionary<string, object>
                {
                    { "epc", epc },
                    { "quantity", q }
                });
            }

            string apiErr;
            if (ApiClient.Instance.DispatchGdn(_selectedGdnId, validEpcs, scannedItemsPayload, out apiErr))
            {
                _currentGdn["status"] = "COMPLETED";
                Notify("Đã xuất điều chuyển thành công " + totalDispatchedUnits + " sản phẩm (" + validEpcs.Count + " thẻ).");
                ClearOutboundScans();
                LoadOutboundData();
                LoadCatalogData();
                LoadReportsData();
            }
            else
            {
                Notify(string.IsNullOrEmpty(apiErr) ? "Không thể xác nhận xuất điều chuyển. Kiểm tra kết nối máy chủ." : apiErr, true);
            }
        }

        private void HandleDeleteSelectedGdn()
        {
            if (string.IsNullOrEmpty(_selectedGdnId))
            {
                Notify("Chọn một phiếu điều chuyển trong danh sách để xóa.", true);
                return;
            }

            var confirm = MessageBox.Show(
                "Bạn có chắc chắn muốn xóa phiếu điều chuyển này khỏi hệ thống?",
                "Xác nhận xóa phiếu điều chuyển",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (confirm == DialogResult.Yes)
            {
                string deletedId = _selectedGdnId;
                string deletedCode = ResolveGdnCode(deletedId);
                if (DeleteGdnRecord(deletedId, deletedCode))
                {
                    Notify("Đã xóa phiếu điều chuyển thành công");
                    _selectedGdnId = null;
                    _currentGdn = null;
                    _expectedOutboundItems.Clear();
                    ClearOutboundScans();
                    LoadOutboundData();
                }
                else
                {
                    Notify("Không thể xóa phiếu điều chuyển. Kiểm tra kết nối máy chủ.", true);
                }
            }
        }

        private void SetStocktakeStats(int sheets, int scanned, int matched, int missing, int misplaced, int unknown)
        {
            statStocktake.SetItems(
                new StatItem("Số phiếu", sheets.ToString(), Theme.Ink),
                new StatItem("Tổng thẻ đã quét", scanned.ToString(), Theme.Ink),
                new StatItem("Khớp", matched.ToString(), Theme.Success),
                new StatItem("Thiếu (Chưa quét)", missing.ToString(), missing > 0 ? Theme.Danger : Theme.Ink),
                new StatItem("Lệch ô kệ", misplaced.ToString(), misplaced > 0 ? Theme.Warn : Theme.Ink),
                new StatItem("Chưa đăng ký", unknown.ToString(), unknown > 0 ? Theme.Danger : Theme.Ink));
        }

        private static string FormatStocktakeTime(string iso)
        {
            DateTime parsed;
            if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
            {
                return parsed.ToString("dd/MM/yyyy HH:mm");
            }
            return iso;
        }

        private static string StocktakeResultText(string status)
        {
            switch (status)
            {
                case "MATCH":
                    return "Khớp";
                case "MISSING":
                    return "Thiếu (Chưa quét)";
                case "MISPLACED":
                    return "Lệch ô kệ";
                default:
                    return "Chưa đăng ký";
            }
        }

        private static string StocktakeSheetSummaryText(int missing, int misplaced, int unknown, out string tone)
        {
            if (missing == 0 && misplaced == 0 && unknown == 0)
            {
                tone = "OK";
                return "Khớp đủ";
            }
            var parts = new List<string>();
            if (missing > 0) parts.Add("Thiếu " + missing);
            if (misplaced > 0) parts.Add("Lệch " + misplaced);
            if (unknown > 0) parts.Add("Chưa ĐK " + unknown);
            tone = (missing > 0 || unknown > 0) ? "ERR" : "WARN";
            return string.Join(" · ", parts.ToArray());
        }

        private void LoadStocktakeData()
        {
            SafeThread.Run((state) =>
            {
                var list = ApiClient.Instance.GetStocktakes() ?? new List<Dictionary<string, object>>();
                SafeInvoke(() =>
                {
                    _stocktakePopulating = true;
                    int selectIndex = 0;
                    int sumScanned = 0;
                    int sumMatched = 0;
                    int sumMissing = 0;
                    int sumMisplaced = 0;
                    int sumUnknown = 0;
                    Ui.BatchGridUpdate(gridStocktake, () =>
                    {
                        gridStocktake.Rows.Clear();
                        for (int i = 0; i < list.Count; i++)
                        {
                            var st = list[i];
                            var id = SafeString(st, "id");
                            var bin = SafeString(st, "bin_code");
                            int total = SafeInt(st, "total_scanned");
                            int matched = SafeInt(st, "matched");
                            int missing = SafeInt(st, "missing");
                            int expected = SafeInt(st, "expected_stock", matched + missing);
                            int misplaced = SafeInt(st, "misplaced");
                            int unknown = SafeInt(st, "unknown");
                            sumScanned += total;
                            sumMatched += matched;
                            sumMissing += missing;
                            sumMisplaced += misplaced;
                            sumUnknown += unknown;
                            string tone;
                            string statusSummary = StocktakeSheetSummaryText(missing, misplaced, unknown, out tone);
                            string qtyDisplay = expected > 0 ? (matched + " / " + expected) : total.ToString();
                            gridStocktake.Rows.Add(id, SafeString(st, "code"), FormatStocktakeTime(SafeString(st, "created_at")), bin.Length == 0 ? "Tất cả" : bin, qtyDisplay, statusSummary, tone);
                            if (id == _selectedStocktakeId) selectIndex = i;
                        }
                    });
                    _stocktakePopulating = false;
                    SetStocktakeStats(list.Count, sumScanned, sumMatched, sumMissing, sumMisplaced, sumUnknown);
                    if (list.Count == 0)
                    {
                        _selectedStocktakeId = null;
                        ShowStocktakeDetail(null);
                        return;
                    }
                    gridStocktake.ClearSelection();
                    gridStocktake.Rows[selectIndex].Selected = true;
                    SelectStocktakeById(SafeString(list[selectIndex], "id"));
                });
            });
        }

        private void HandleDeleteSelectedStocktake()
        {
            if (string.IsNullOrEmpty(_selectedStocktakeId))
            {
                Notify("Chọn một phiếu kiểm kê trong danh sách để xóa.", true);
                return;
            }

            var confirm = MessageBox.Show(
                "Bạn có chắc chắn muốn xóa phiếu kiểm kê này khỏi hệ thống?",
                "Xác nhận xóa phiếu kiểm kê",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (confirm == DialogResult.Yes)
            {
                if (ApiClient.Instance.DeleteStocktake(_selectedStocktakeId))
                {
                    Notify("Đã xóa phiếu kiểm kê thành công.");
                    _selectedStocktakeId = null;
                    LoadStocktakeData();
                }
                else
                {
                    Notify("Không thể xóa phiếu kiểm kê. Kiểm tra kết nối máy chủ.", true);
                }
            }
        }

        private void SelectStocktakeById(string id)
        {
            _selectedStocktakeId = id;
            if (string.IsNullOrEmpty(id)) return;
            SafeThread.Run((state) =>
            {
                var detail = ApiClient.Instance.GetStocktake(id);
                SafeInvoke(() =>
                {
                    if (id != _selectedStocktakeId) return;
                    ShowStocktakeDetail(detail);
                });
            });
        }

        private bool IsAdmin()
        {
            return string.Equals(SafeString(_currentAccount, "role"), "ADMIN", StringComparison.OrdinalIgnoreCase);
        }

        private void UpdatePosSellerLabel()
        {
            if (lblPosSeller == null) return;
            string fullName = SafeString(_currentAccount, "full_name", SafeString(_currentAccount, "username"));
            lblPosSeller.Text = string.IsNullOrEmpty(fullName) ? "-" : fullName;
        }

        private void SetCurrentAccount(Dictionary<string, object> account)
        {
            _currentAccount = account;
            string fullName = SafeString(account, "full_name", SafeString(account, "username", "Chưa đăng nhập"));
            string role = SafeString(account, "role", "").ToUpperInvariant();
            string roleLabel = role == "ADMIN" ? "Quản trị viên (Admin)" : (role == "STAFF" ? "Nhân viên bán hàng" : "Phiên bán hàng");
            if (lblSidebarAccountName != null) lblSidebarAccountName.Text = string.IsNullOrEmpty(fullName) ? "Chưa đăng nhập" : fullName;
            if (lblSidebarAccountRole != null) lblSidebarAccountRole.Text = roleLabel;
            bool adminOnly = IsAdmin();
            if (navAccounts != null) navAccounts.Visible = adminOnly;
            if (navReports != null) navReports.Visible = adminOnly;
            if (navSalesReports != null) navSalesReports.Visible = adminOnly;
            if (configHost != null) configHost.Visible = adminOnly;
            Control navHost = navAccounts != null ? navAccounts.Parent : (navReports != null ? navReports.Parent : (navSalesReports != null ? navSalesReports.Parent : null));
            if (navHost != null) navHost.PerformLayout();
            UpdatePosSellerLabel();
        }

        private void HandleLogout()
        {
            if (_configRfidTimer != null) _configRfidTimer.Stop();
            _posCart.Clear();
            _posScannedEpcs.Clear();
            ClearPosCoupon(true);
            if (cmbPosCustomer != null && cmbPosCustomer.Items.Count > 0) cmbPosCustomer.SelectedIndex = 0;
            UpdatePosDisplay(false);

            _returnCart.Clear();
            _returnScannedEpcs.Clear();
            UpdateReturnDisplay();

            SetCurrentAccount(null);
            SwitchTab(AppLicenseManager.Instance.GetDefaultTab());
            if (_customerDisplay != null) _customerDisplay.HideDisplay();
            Hide();

            Dictionary<string, object> nextAcc;
            if (!ShowAuthDialog(out nextAcc) || nextAcc == null)
            {
                Close();
                return;
            }

            SetCurrentAccount(nextAcc);
            ApplyLicenseTierUi();
            SwitchTab(AppLicenseManager.Instance.GetDefaultTab());
            LoadInboundData();
            LoadOutboundData();
            Show();
            WindowState = FormWindowState.Maximized;
            Activate();
            SyncCustomerDisplay();
            Notify("Đã đăng nhập: " + SafeString(nextAcc, "full_name", SafeString(nextAcc, "username")));
        }

        public static bool AuthenticateStartup(out Dictionary<string, object> account)
        {
            return ShowAuthDialog(out account);
        }

        private void LoadAccountsData()
        {
            SafeThread.Run((state) =>
            {
                var list = ApiClient.Instance.GetAccounts();
                SafeInvoke(() =>
                {
                    _accountItems = list ?? new List<Dictionary<string, object>>();
                    FilterAccountsData();
                });
            });
        }

        private void FilterAccountsData()
        {
            if (gridAccounts == null) return;
            gridAccounts.Rows.Clear();
            string q = txtAccountsSearch != null ? txtAccountsSearch.Text.Trim().ToLower() : "";
            int activeCount = 0;
            decimal totalRevenue = 0m;

            for (int i = 0; i < _accountItems.Count; i++)
            {
                var acc = _accountItems[i];
                string username = SafeString(acc, "username");
                string fullName = SafeString(acc, "full_name");
                string role = SafeString(acc, "role", "STAFF").ToUpperInvariant();
                int isActive = SafeInt(acc, "is_active", 1);
                int orders = SafeInt(acc, "order_count", 0);
                int itemsSold = SafeInt(acc, "total_items", 0);
                decimal rev = SafeDecimal(acc, "total_revenue");

                if (isActive == 1) activeCount++;
                totalRevenue += rev;

                if (q.Length > 0 && !username.ToLower().Contains(q) && !fullName.ToLower().Contains(q))
                {
                    continue;
                }

                string roleText = role == "ADMIN" ? "Quản trị (Admin)" : "Nhân viên (Staff)";
                string statusText = isActive == 1 ? "Hoạt động" : "Tạm khóa";
                int rowIdx = gridAccounts.Rows.Add(
                    gridAccounts.Rows.Count + 1,
                    username,
                    fullName,
                    roleText,
                    statusText,
                    orders,
                    itemsSold,
                    Ui.Money(rev),
                    isActive == 1 ? "1" : "0");
                gridAccounts.Rows[rowIdx].Tag = acc;
            }

            if (statAccounts != null)
            {
                statAccounts.SetItems(
                    new StatItem("Tổng tài khoản", _accountItems.Count.ToString(CultureInfo.InvariantCulture), Theme.Ink),
                    new StatItem("Đang hoạt động", activeCount.ToString(CultureInfo.InvariantCulture), Theme.Success),
                    new StatItem("Tổng doanh thu", Ui.Money(totalRevenue), Theme.Accent));
            }
        }

        private Dictionary<string, object> GetSelectedAccount()
        {
            if (gridAccounts == null || gridAccounts.SelectedRows.Count == 0) return null;
            var row = gridAccounts.SelectedRows[0];
            var acc = row.Tag as Dictionary<string, object>;
            if (acc != null) return acc;
            var uCol = gridAccounts.Columns["username"];
            int uIdx = uCol != null ? uCol.Index : 1;
            string uname = row.Cells[uIdx].Value != null ? row.Cells[uIdx].Value.ToString() : "";
            return _accountItems.Find(x => SafeString(x, "username").Equals(uname, StringComparison.OrdinalIgnoreCase));
        }

        private void HandleEditSelectedAccount()
        {
            var acc = GetSelectedAccount();
            if (acc == null)
            {
                Notify("Chọn một tài khoản trong danh sách để sửa.", true);
                return;
            }
            ShowAccountDialog(acc);
        }

        private void HandleDeleteSelectedAccount()
        {
            var acc = GetSelectedAccount();
            if (acc == null)
            {
                Notify("Chọn một tài khoản trong danh sách để xóa.", true);
                return;
            }
            DeleteAccount(acc);
        }

        private void DeleteAccount(Dictionary<string, object> acc)
        {
            if (acc == null)
            {
                Notify("Không tìm thấy thông tin tài khoản.", true);
                return;
            }
            string id = SafeString(acc, "id");
            string uname = SafeString(acc, "username");
            string fullName = SafeString(acc, "full_name");
            if (string.Equals(id, SafeString(_currentAccount, "id"), StringComparison.OrdinalIgnoreCase))
            {
                Notify("Không thể xóa tài khoản đang đăng nhập.", true);
                return;
            }
            var confirm = MessageBox.Show(
                "Bạn có chắc chắn muốn xóa tài khoản " + uname + " (" + fullName + ")?\n\nLịch sử đơn hàng cũ của tài khoản này vẫn được giữ lại trong báo cáo.",
                "Xác nhận xóa tài khoản",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (confirm == DialogResult.Yes)
            {
                string err;
                if (ApiClient.Instance.DeleteAccount(id, out err))
                {
                    Notify("Đã xóa tài khoản " + uname);
                    LoadAccountsData();
                    if (navSalesReports != null && navSalesReports.Active) LoadSalesReportsData();
                }
                else
                {
                    Notify(string.IsNullOrEmpty(err) ? "Không thể xóa tài khoản." : err, true);
                }
            }
        }

        private void SetInvViewMode(string mode)
        {
            _invViewMode = mode;
            bool isChart = (mode == "chart");
            btnInvModeChart.Kind = isChart ? ButtonKind.Primary : ButtonKind.Secondary;
            btnInvModeTable.Kind = isChart ? ButtonKind.Secondary : ButtonKind.Primary;

            bool frozen = Ui.BeginFreezeRedraw(scrollReports);
            try
            {
                if (scrollReports != null)
                {
                    scrollReports.SuspendLayout();
                    scrollReports.AutoScrollPosition = new Point(0, 0);
                }
                try
                {
                    if (isChart)
                    {
                        tableInvHeader.Visible = false;
                        tableInvContainer.Visible = false;
                        panelInvChartView.Visible = true;
                    }
                    else
                    {
                        panelInvChartView.Visible = false;
                        tableInvHeader.Visible = true;
                        tableInvContainer.Visible = true;
                        tableInvContainer.Height = 560;
                    }
                }
                finally
                {
                    if (scrollReports != null)
                    {
                        scrollReports.ResumeLayout(true);
                        scrollReports.PerformLayout();
                    }
                }
            }
            finally
            {
                Ui.EndFreezeRedraw(scrollReports, frozen);
            }
        }

        private void SetInvRackFilter(string rack)
        {
            _invFilterRack = rack;
            ApplyInvFilter();
        }

        private void SetInvStatusFilter(string status)
        {
            _invFilterStatus = status;
            btnInvStatusAll.Kind = status == "all" ? ButtonKind.Primary : ButtonKind.Secondary;
            btnInvStatusInStock.Kind = status == "instock" ? ButtonKind.Primary : ButtonKind.Secondary;
            btnInvStatusOutStock.Kind = status == "out" ? ButtonKind.Primary : ButtonKind.Secondary;
            ApplyInvFilter();
        }

        private void HandleExportInventoryReportMisa()
        {
            if (gridReportsBalances == null || gridReportsBalances.Rows.Count == 0)
            {
                Notify("Chưa có dữ liệu tồn kho để xuất báo cáo Excel.", true);
                return;
            }

            var itemUnitMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var itemPriceMap = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            if (_allItems != null)
            {
                for (int i = 0; i < _allItems.Count; i++)
                {
                    var it = _allItems[i];
                    string sku = SafeString(it, "sku").Trim();
                    if (string.IsNullOrEmpty(sku)) continue;
                    string unit = SafeString(it, "unit", "Cái").Trim();
                    if (string.IsNullOrEmpty(unit)) unit = "Cái";
                    itemUnitMap[sku] = unit;
                    double costP = 0.0;
                    double retailP = 0.0;
                    double.TryParse(SafeString(it, "cost_price", "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out costP);
                    double.TryParse(SafeString(it, "retail_price", "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out retailP);
                    itemPriceMap[sku] = costP > 0 ? costP : retailP;
                }
            }

            var exportLines = new List<InventoryReportExportLine>();
            for (int r = 0; r < gridReportsBalances.Rows.Count; r++)
            {
                var row = gridReportsBalances.Rows[r];
                string sku = Convert.ToString(row.Cells["sku"].Value ?? "").Trim();
                string name = Convert.ToString(row.Cells["name"].Value ?? "").Trim();
                string bin = Convert.ToString(row.Cells["bin"].Value ?? "").Trim();
                int bookQty = 0;
                int actualQty = 0;
                int diffQty = 0;
                int.TryParse(Convert.ToString(row.Cells["book_qty"].Value ?? "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out bookQty);
                int.TryParse(Convert.ToString(row.Cells["actual_qty"].Value ?? "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out actualQty);
                int.TryParse(Convert.ToString(row.Cells["diff"].Value ?? "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out diffQty);

                string unit = itemUnitMap.ContainsKey(sku) ? itemUnitMap[sku] : "Cái";
                double unitPrice = itemPriceMap.ContainsKey(sku) ? itemPriceMap[sku] : 0.0;

                exportLines.Add(new InventoryReportExportLine
                {
                    BinCode = string.IsNullOrEmpty(bin) ? "CHƯA GÁN" : bin,
                    Sku = sku,
                    Name = name,
                    Unit = unit,
                    BookQty = bookQty,
                    ActualQty = actualQty,
                    DiffQty = diffQty,
                    UnitPrice = unitPrice,
                    TotalValue = bookQty * unitPrice
                });
            }

            string statusLabel = _invFilterStatus == "instock" ? "Còn hàng" : (_invFilterStatus == "out" ? "Hết hàng" : "Tất cả sản phẩm");
            string rackLabel = (_invFilterRack == "all" || string.IsNullOrEmpty(_invFilterRack)) ? "Tất cả khu vực" : _invFilterRack;
            string filterText = statusLabel + " · " + rackLabel;

            using (var sfd = new SaveFileDialog())
            {
                sfd.Title = "Xuất báo cáo tồn kho ra Excel";
                sfd.Filter = "Excel Workbook (*.xlsx)|*.xlsx";
                sfd.DefaultExt = "xlsx";
                sfd.FileName = "BaoCaoTonKho_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".xlsx";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        ExcelExporter.ExportInventoryReportMisa(
                            sfd.FileName,
                            DateTime.Now.ToString("dd/MM/yyyy HH:mm"),
                            filterText,
                            exportLines);
                        Notify("Đã xuất báo cáo tồn kho: " + Path.GetFileName(sfd.FileName));
                    }
                    catch (Exception ex)
                    {
                        Notify("Không thể xuất file Excel: " + ex.Message, true);
                    }
                }
            }
        }

        private void LoadReportsData()
        {
            SafeThread.Run((state) =>
            {
                var balances = ApiClient.Instance.GetBalances();
                var items = ApiClient.Instance.GetItems();
                SafeInvoke(() =>
                {
                    _allBalances = balances;
                    _allItems = items;
                    ApplyInvFilter();
                });
            });
        }

        private void ApplyInvFilter()
        {
            gridReportsBalances.Rows.Clear();
            int totalStock = 0;
            int totalActualStock = 0;
            double totalRetailValue = 0.0;
            var binMap = new Dictionary<string, int>();
            var skuStockMap = new Dictionary<string, int>();
            var skuActualMap = new Dictionary<string, int>();
            var skuNameMap = new Dictionary<string, string>();
            var rackMap = new Dictionary<string, int>();
            var rackActualMap = new Dictionary<string, int>();

            var itemPriceMap = new Dictionary<string, double>();
            for (int j = 0; j < _allItems.Count; j++)
            {
                var it = _allItems[j];
                string sku = SafeString(it, "sku");
                if (sku.Length > 0)
                {
                    double price = 0.0;
                    double.TryParse(SafeString(it, "retail_price", "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out price);
                    itemPriceMap[sku] = price;
                }
            }

            var filteredBalances = new List<Dictionary<string, object>>();
            var fullSkuStockMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _allBalances.Count; i++)
            {
                var b = _allBalances[i];
                string bSku = SafeString(b, "sku");
                int qty = SafeInt(b, "quantity", 0);
                if (!string.IsNullOrEmpty(bSku))
                {
                    if (!fullSkuStockMap.ContainsKey(bSku)) fullSkuStockMap[bSku] = 0;
                    fullSkuStockMap[bSku] += qty;
                }

                string bin = SafeString(b, "bin_code");
                if (bin.Length == 0) bin = "CHƯA GÁN";

                if (_invFilterRack != "all")
                {
                    if (!bin.StartsWith(_invFilterRack, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                }

                if (_invFilterStatus == "instock" && qty <= 0) continue;
                if (_invFilterStatus == "out" && qty > 0) continue;

                filteredBalances.Add(b);
            }

            for (int i = 0; i < filteredBalances.Count; i++)
            {
                var b = filteredBalances[i];
                int qty = SafeInt(b, "quantity", 0);
                int actualQty = SafeInt(b, "actual_quantity", qty);
                int hasSt = SafeInt(b, "has_stocktake", 0);
                int diff = actualQty - qty;

                totalStock += qty;
                totalActualStock += actualQty;

                var name = SafeString(b, "name");
                if (name.Length == 0) name = SafeString(b, "item_name");
                string sku = SafeString(b, "sku");
                string bin = SafeString(b, "bin_code");
                if (bin.Length == 0) bin = "CHƯA GÁN";

                if (!binMap.ContainsKey(bin)) binMap[bin] = 0;
                binMap[bin] += qty;

                if (!skuStockMap.ContainsKey(sku)) skuStockMap[sku] = 0;
                skuStockMap[sku] += qty;
                if (!skuActualMap.ContainsKey(sku)) skuActualMap[sku] = 0;
                skuActualMap[sku] += actualQty;
                skuNameMap[sku] = name;

                string rack = bin;
                int lastDash = bin.LastIndexOf('-');
                if (lastDash > 0) rack = bin.Substring(0, lastDash);
                if (!rackMap.ContainsKey(rack)) rackMap[rack] = 0;
                rackMap[rack] += qty;
                if (!rackActualMap.ContainsKey(rack)) rackActualMap[rack] = 0;
                rackActualMap[rack] += actualQty;

                double price = 0.0;
                itemPriceMap.TryGetValue(sku, out price);
                totalRetailValue += (price * qty);

                gridReportsBalances.Rows.Add(i + 1, sku, name, bin, qty, actualQty, diff.ToString(CultureInfo.InvariantCulture));
            }

            var productItems = new List<ChartItem>();
            var sortedProducts = new List<KeyValuePair<string, int>>(skuStockMap);
            sortedProducts.Sort((x, y) => y.Value.CompareTo(x.Value));
            int maxTop = Math.Min(6, sortedProducts.Count);
            for (int k = 0; k < maxTop; k++)
            {
                var kv = sortedProducts[k];
                string pName = skuNameMap.ContainsKey(kv.Key) ? skuNameMap[kv.Key] : kv.Key;
                int actVal = skuActualMap.ContainsKey(kv.Key) ? skuActualMap[kv.Key] : kv.Value;
                string extraStr;
                if (actVal < kv.Value)
                {
                    extraStr = string.Format("Thực tế: {0} (Thiếu {1})", actVal, kv.Value - actVal);
                }
                else
                {
                    extraStr = string.Format("Thực tế: {0}", actVal);
                }
                productItems.Add(new ChartItem(pName, kv.Value, actVal < kv.Value ? ChartPalette.Rose : ChartPalette.Get(k), kv.Key, extraStr));
            }
            chartTopProducts.SetData(productItems);

            UpdateTrendChartData();

            int inStockCount = 0;
            int outCount = 0;
            var outItems = new List<string>();

            for (int j = 0; j < _allItems.Count; j++)
            {
                var it = _allItems[j];
                string sku = SafeString(it, "sku");
                string name = SafeString(it, "name");
                int stock = 0;
                if (skuStockMap.ContainsKey(sku)) stock = skuStockMap[sku];
                else if (_invFilterStatus == "out" && fullSkuStockMap.ContainsKey(sku)) stock = fullSkuStockMap[sku];
                else int.TryParse(SafeString(it, "total_stock", "0"), out stock);

                if (stock > 0) inStockCount++;
                else
                {
                    outCount++;
                    outItems.Add(string.Format("{0} - {1}", sku, name));
                    if ((_invFilterStatus == "all" || _invFilterStatus == "out") && _invFilterRack == "all")
                    {
                        gridReportsBalances.Rows.Add(gridReportsBalances.Rows.Count + 1, sku, name, "Hết hàng", 0, 0, "0");
                    }
                }
            }
            cardStockHealth.SetData(inStockCount, outCount, outItems);

            int totalDiff = totalActualStock - totalStock;
            tileTotalStock.UpdateData(totalStock.ToString(CultureInfo.InvariantCulture), "");

            if (totalDiff < 0)
            {
                tileTotalValue.AccentColor = ChartPalette.Rose;
                tileTotalValue.UpdateData(totalActualStock.ToString(CultureInfo.InvariantCulture), "");
            }
            else
            {
                tileTotalValue.AccentColor = ChartPalette.Emerald;
                tileTotalValue.UpdateData(totalActualStock.ToString(CultureInfo.InvariantCulture), "");
            }

            tileActiveSkus.UpdateData(string.Format("{0} / {1}", (_allItems.Count - outCount), _allItems.Count), "");
            tileOccupiedBins.UpdateData(binMap.Count.ToString() + " ô cất", "");

            tableInvHeader.Text = string.Format(
                "BẢNG SỐ LIỆU TỒN KHO CHI TIẾT TỪNG Ô · {0} DÒNG · SỔ SÁCH: {1:N0} · THỰC TẾ: {2:N0}",
                gridReportsBalances.Rows.Count,
                totalStock,
                totalActualStock);
        }

        private void SetSalesViewMode(string mode)
        {
            _salesViewMode = mode;
            bool isChart = (mode == "chart");
            btnModeChart.Kind = isChart ? ButtonKind.Primary : ButtonKind.Secondary;
            btnModeTable.Kind = isChart ? ButtonKind.Secondary : ButtonKind.Primary;

            bool frozen = Ui.BeginFreezeRedraw(scrollSalesReports);
            try
            {
                if (scrollSalesReports != null)
                {
                    scrollSalesReports.SuspendLayout();
                    scrollSalesReports.AutoScrollPosition = new Point(0, 0);
                }
                try
                {
                    if (isChart)
                    {
                        tableHeader.Visible = false;
                        tableContainer.Visible = false;
                        panelChartView.Visible = true;
                        if (panelBottomChartView != null) panelBottomChartView.Visible = true;
                    }
                    else
                    {
                        panelChartView.Visible = false;
                        if (panelBottomChartView != null) panelBottomChartView.Visible = false;
                        tableHeader.Visible = true;
                        tableContainer.Visible = true;
                        tableContainer.Height = 520;
                    }
                }
                finally
                {
                    if (scrollSalesReports != null)
                    {
                        scrollSalesReports.ResumeLayout(true);
                        scrollSalesReports.PerformLayout();
                    }
                }
            }
            finally
            {
                Ui.EndFreezeRedraw(scrollSalesReports, frozen);
            }
        }

        private void SetSalesFilter(string mode)
        {
            _salesFilterMode = mode;
            btnFilterAll.Kind = (mode == "all") ? ButtonKind.Primary : ButtonKind.Secondary;
            btnFilterDay.Kind = (mode == "day") ? ButtonKind.Primary : ButtonKind.Secondary;
            btnFilterYesterday.Kind = (mode == "yesterday") ? ButtonKind.Primary : ButtonKind.Secondary;
            btnFilter7Days.Kind = (mode == "7days") ? ButtonKind.Primary : ButtonKind.Secondary;
            btnFilterMonth.Kind = (mode == "month") ? ButtonKind.Primary : ButtonKind.Secondary;
            btnFilterYear.Kind = (mode == "year") ? ButtonKind.Primary : ButtonKind.Secondary;
            btnApplyRange.Kind = (mode == "custom") ? ButtonKind.Primary : ButtonKind.Secondary;

            if (cmbSalesChartPeriod != null && !_salesPeriodSyncing)
            {
                _salesPeriodSyncing = true;
                try
                {
                    for (int i = 0; i < cmbSalesChartPeriod.Items.Count; i++)
                    {
                        if (string.Equals(cmbSalesChartPeriod.Items[i].Value, mode, StringComparison.OrdinalIgnoreCase))
                        {
                            cmbSalesChartPeriod.SelectedIndex = i;
                            break;
                        }
                    }
                }
                finally
                {
                    _salesPeriodSyncing = false;
                }
            }

            if (mode == "yesterday" || mode == "year" || mode == "custom")
            {
                if (_moreSalesFilterControls != null && _moreSalesFilterControls.Length > 0 && !_moreSalesFilterControls[0].Visible)
                {
                    for (int i = 0; i < _moreSalesFilterControls.Length; i++)
                    {
                        _moreSalesFilterControls[i].Visible = true;
                    }
                    if (btnToggleFilterMore != null) btnToggleFilterMore.Text = "Rút gọn ▴";
                }
            }

            ApplySalesFilter();
        }

        private static bool TryParseSalesDateTime(string raw, out DateTime dt)
        {
            if (!string.IsNullOrEmpty(raw))
            {
                if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) return true;
                if (DateTime.TryParse(raw, out dt)) return true;
            }
            dt = DateTime.MinValue;
            return false;
        }

        private static string FormatRelativeTimeVn(DateTime dt, DateTime now)
        {
            if (dt == DateTime.MinValue) return "Gần đây";
            TimeSpan diff = now - dt;
            if (diff.TotalMinutes < 1.0) return "Vừa xong";
            if (diff.TotalMinutes < 60.0) return string.Format("{0} phút trước", Math.Max(1, (int)diff.TotalMinutes));
            if (diff.TotalHours < 24.0) return string.Format("{0} giờ trước", Math.Max(1, (int)diff.TotalHours));
            if (diff.TotalDays < 30.0) return string.Format("{0} ngày trước", Math.Max(1, (int)diff.TotalDays));
            return dt.ToString("dd/MM/yyyy HH:mm");
        }

        private void HandlePreviewSelectedSalesOrder()
        {
            if (_salesViewMode != "table")
            {
                SetSalesViewMode("table");
            }
            if (gridSalesOrders == null || gridSalesOrders.SelectedRows.Count == 0)
            {
                Notify("Chọn một đơn hàng trong bảng để xem hoặc in hóa đơn.", true);
                return;
            }
            var ord = gridSalesOrders.SelectedRows[0].Tag as Dictionary<string, object>;
            if (ord == null)
            {
                string code = Convert.ToString(gridSalesOrders.SelectedRows[0].Cells[1].Value ?? "");
                ord = _allSalesOrders.Find(o => SafeString(o, "code").Equals(code, StringComparison.OrdinalIgnoreCase));
            }
            if (ord == null)
            {
                Notify("Không tìm thấy dữ liệu đơn hàng.", true);
                return;
            }
            ShowSalesBillPreviewDialog(ord, false);
        }

        private int _salesChannelPulling;
        private DateTime _lastSalesChannelPullUtc = DateTime.MinValue;

        private void PullSalesChannelInBackground(bool force)
        {
            var activeCh = SalesChannelManager.Instance.ActiveClient;
            if (activeCh == null || !activeCh.IsConfigured) return;
            if (!force && (DateTime.UtcNow - _lastSalesChannelPullUtc).TotalSeconds < 60) return;
            if (Interlocked.CompareExchange(ref _salesChannelPulling, 1, 0) != 0) return;
            SafeThread.Run((state) =>
            {
                bool pulled = false;
                try
                {
                    int pulledStaff, pulledInv, pulledRet;
                    string pullErr;
                    activeCh.PullStaffAccounts(out pulledStaff, out pullErr);
                    pulled = activeCh.PullSalesReports(out pulledInv, out pulledRet, out pullErr);
                }
                catch { }
                finally
                {
                    _lastSalesChannelPullUtc = DateTime.UtcNow;
                    Interlocked.Exchange(ref _salesChannelPulling, 0);
                }
                if (pulled)
                {
                    SafeInvoke(() =>
                    {
                        if (IsDisposed || navSalesReports == null || !navSalesReports.Active) return;
                        LoadSalesReportsData();
                    });
                }
            });
        }

        private void LoadSalesReportsData(bool forcePull = false)
        {
            PullSalesChannelInBackground(forcePull);
            SafeThread.Run((state) =>
            {
                var orders = ApiClient.Instance.GetSalesOrders();
                var returns = ApiClient.Instance.GetSalesReturns();
                var receipts = ApiClient.Instance.GetInboundReceipts();
                var accounts = ApiClient.Instance.GetAccounts();
                SafeInvoke(() =>
                {
                    _allSalesOrders = orders ?? new List<Dictionary<string, object>>();
                    _allSalesReturns = returns ?? new List<Dictionary<string, object>>();
                    _salesRecentReceipts = receipts ?? new List<Dictionary<string, object>>();
                    _salesAccountsCache = accounts ?? new List<Dictionary<string, object>>();
                    if (cmbSalesAccountFilter != null)
                    {
                        string prevVal = cmbSalesAccountFilter.SelectedItem != null ? cmbSalesAccountFilter.SelectedItem.Value : "ALL";
                        _salesAccountPopulating = true;
                        try
                        {
                            cmbSalesAccountFilter.ClearItems();
                            cmbSalesAccountFilter.Items.Add(new ComboBoxItem("ALL", "Tất cả nhân viên"));
                            int selIdx = 0;
                            var seenAcc = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            if (accounts != null)
                            {
                                for (int i = 0; i < accounts.Count; i++)
                                {
                                    string aid = SafeString(accounts[i], "id");
                                    string uname = SafeString(accounts[i], "username");
                                    string fname = SafeString(accounts[i], "full_name", uname);
                                    if (string.IsNullOrEmpty(aid) || !seenAcc.Add(aid)) continue;
                                    string disp = string.IsNullOrEmpty(uname) ? fname : (fname + " (" + uname + ")");
                                    cmbSalesAccountFilter.Items.Add(new ComboBoxItem(aid, disp));
                                    if (string.Equals(aid, prevVal, StringComparison.OrdinalIgnoreCase))
                                    {
                                        selIdx = cmbSalesAccountFilter.Items.Count - 1;
                                    }
                                }
                            }
                            cmbSalesAccountFilter.SelectedIndex = selIdx;
                        }
                        finally
                        {
                            _salesAccountPopulating = false;
                        }
                    }
                    ApplySalesFilter();
                });
            });
        }

        private void ApplySalesFilter()
        {
            gridSalesOrders.Rows.Clear();
            if (gridSalesByAccount != null) gridSalesByAccount.Rows.Clear();
            var filteredOrders = new List<Dictionary<string, object>>();
            var filteredReturns = new List<Dictionary<string, object>>();
            DateTime now = DateTime.Now;
            DateTime today = now.Date;
            DateTime yesterday = today.AddDays(-1);
            DateTime past7Days = today.AddDays(-6);
            DateTime fromDate = dtpSalesFrom.Value.Date;
            DateTime toDate = dtpSalesTo.Value.Date.AddDays(1).AddTicks(-1);
            string selectedAccountId = (cmbSalesAccountFilter != null && cmbSalesAccountFilter.SelectedItem != null)
                ? cmbSalesAccountFilter.SelectedItem.Value
                : "ALL";
            bool filterByAccount = !string.IsNullOrEmpty(selectedAccountId) && !string.Equals(selectedAccountId, "ALL", StringComparison.OrdinalIgnoreCase);

            double todayGrossRevenue = 0.0;
            int todayOrderCount = 0;
            double todayReturnAmount = 0.0;
            int todayReturnCount = 0;
            double curMonthSamePeriodNet = 0.0;
            double prevMonthSamePeriodNet = 0.0;
            DateTime prevMonthRef = now.AddMonths(-1);
            int maxDayOfPeriod = now.Day;

            for (int i = 0; i < _allSalesOrders.Count; i++)
            {
                var ord = _allSalesOrders[i];
                if (filterByAccount)
                {
                    string ordAccId = SafeString(ord, "account_id");
                    if (!string.Equals(ordAccId, selectedAccountId, StringComparison.OrdinalIgnoreCase)) continue;
                }

                DateTime dt;
                TryParseSalesDateTime(SafeString(ord, "created_at"), out dt);
                double ordAmt = 0.0;
                double.TryParse(SafeString(ord, "total_amount", "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out ordAmt);

                if (dt.Date == today)
                {
                    todayGrossRevenue += ordAmt;
                    todayOrderCount++;
                }
                if (dt.Year == now.Year && dt.Month == now.Month && dt.Day <= maxDayOfPeriod)
                {
                    curMonthSamePeriodNet += ordAmt;
                }
                else if (dt.Year == prevMonthRef.Year && dt.Month == prevMonthRef.Month && dt.Day <= maxDayOfPeriod)
                {
                    prevMonthSamePeriodNet += ordAmt;
                }

                bool match = false;
                if (_salesFilterMode == "day") match = (dt.Date == today);
                else if (_salesFilterMode == "yesterday") match = (dt.Date == yesterday);
                else if (_salesFilterMode == "7days") match = (dt.Date >= past7Days && dt.Date <= today);
                else if (_salesFilterMode == "month") match = (dt.Year == now.Year && dt.Month == now.Month);
                else if (_salesFilterMode == "year") match = (dt.Year == now.Year);
                else if (_salesFilterMode == "custom") match = (dt >= fromDate && dt <= toDate);
                else match = true;

                if (match)
                {
                    filteredOrders.Add(ord);
                }
            }

            if (_allSalesReturns != null)
            {
                for (int i = 0; i < _allSalesReturns.Count; i++)
                {
                    var ret = _allSalesReturns[i];
                    if (filterByAccount)
                    {
                        string retAccId = SafeString(ret, "account_id");
                        if (!string.Equals(retAccId, selectedAccountId, StringComparison.OrdinalIgnoreCase)) continue;
                    }
                    DateTime rdt;
                    TryParseSalesDateTime(SafeString(ret, "created_at"), out rdt);
                    double retAmt = 0.0;
                    double.TryParse(SafeString(ret, "total_amount", "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out retAmt);

                    if (rdt.Date == today)
                    {
                        todayReturnAmount += retAmt;
                        todayReturnCount++;
                    }
                    if (rdt.Year == now.Year && rdt.Month == now.Month && rdt.Day <= maxDayOfPeriod)
                    {
                        curMonthSamePeriodNet -= retAmt;
                    }
                    else if (rdt.Year == prevMonthRef.Year && rdt.Month == prevMonthRef.Month && rdt.Day <= maxDayOfPeriod)
                    {
                        prevMonthSamePeriodNet -= retAmt;
                    }

                    bool match = false;
                    if (_salesFilterMode == "day") match = (rdt.Date == today);
                    else if (_salesFilterMode == "yesterday") match = (rdt.Date == yesterday);
                    else if (_salesFilterMode == "7days") match = (rdt.Date >= past7Days && rdt.Date <= today);
                    else if (_salesFilterMode == "month") match = (rdt.Year == now.Year && rdt.Month == now.Month);
                    else if (_salesFilterMode == "year") match = (rdt.Year == now.Year);
                    else if (_salesFilterMode == "custom") match = (rdt >= fromDate && rdt <= toDate);
                    else match = true;

                    if (match)
                    {
                        filteredReturns.Add(ret);
                    }
                }
            }

            if (cardTodaySalesOverview != null)
            {
                double comparePct = 0.0;
                if (Math.Abs(prevMonthSamePeriodNet) > 0.01)
                {
                    comparePct = ((curMonthSamePeriodNet - prevMonthSamePeriodNet) / Math.Abs(prevMonthSamePeriodNet)) * 100.0;
                }
                else if (curMonthSamePeriodNet > 0.01)
                {
                    comparePct = 100.0;
                }
                cardTodaySalesOverview.SetData(todayGrossRevenue, todayOrderCount, todayReturnAmount, todayReturnCount, comparePct, "So với cùng kỳ tháng trước");
            }

            double totalRevenue = 0.0;
            double totalFilteredReturns = 0.0;
            for (int r = 0; r < filteredReturns.Count; r++)
            {
                double ra = 0.0;
                double.TryParse(SafeString(filteredReturns[r], "total_amount", "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out ra);
                totalFilteredReturns += ra;
            }

            int totalItemsCount = 0;
            var dayBucketMap = new SortedDictionary<DateTime, double>();
            var hourBucketMap = new Dictionary<int, double>();
            var weekdayBucketMap = new Dictionary<int, double>();
            for (int w = 0; w < 7; w++) weekdayBucketMap[w] = 0.0;

            var productQtyMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var productRevMap = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var productNameMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var customerRevMap = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var customerLabelMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var accountRevenueMap = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var accountLabelMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var accountOrderCountMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var accountItemsCountMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var accountDiscountMap = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var accountUsernameMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var accountRoleMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var accountIdMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            for (int a = 0; a < _salesAccountsCache.Count; a++)
            {
                var acc = _salesAccountsCache[a];
                string aid = SafeString(acc, "id");
                if (string.IsNullOrEmpty(aid)) continue;
                if (filterByAccount && !string.Equals(aid, selectedAccountId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                string k = "ID:" + aid;
                if (accountRevenueMap.ContainsKey(k)) continue;
                string uname = SafeString(acc, "username");
                string fname = SafeString(acc, "full_name", uname);
                string roleRaw = SafeString(acc, "role", "STAFF").ToUpperInvariant();
                accountIdMap[k] = aid;
                accountUsernameMap[k] = string.IsNullOrEmpty(uname) ? "-" : uname;
                accountLabelMap[k] = string.IsNullOrEmpty(fname) ? accountUsernameMap[k] : fname;
                accountRoleMap[k] = roleRaw == "ADMIN" ? "Quản trị (Admin)" : "Nhân viên (Staff)";
                accountRevenueMap[k] = 0.0;
                accountOrderCountMap[k] = 0;
                accountItemsCountMap[k] = 0;
                accountDiscountMap[k] = 0.0;
            }
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();

            for (int i = 0; i < filteredOrders.Count; i++)
            {
                var ord = filteredOrders[i];
                double amount = 0.0;
                double.TryParse(SafeString(ord, "total_amount", "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out amount);
                int items = 0;
                int.TryParse(SafeString(ord, "total_items", "0"), out items);

                totalRevenue += amount;
                totalItemsCount += items;

                string accId = SafeString(ord, "account_id");
                string sellerRaw = SafeString(ord, "salesperson_name").Trim();
                string sellerGridDisplay = string.IsNullOrEmpty(sellerRaw) ? "-" : sellerRaw;
                if (!string.IsNullOrEmpty(accId) || !string.IsNullOrEmpty(sellerRaw))
                {
                    string sellerChartLabel = !string.IsNullOrEmpty(sellerRaw) ? sellerRaw : (accountLabelMap.ContainsKey("ID:" + accId) ? accountLabelMap["ID:" + accId] : "Nhân viên");
                    string accKey = !string.IsNullOrEmpty(accId) ? ("ID:" + accId) : ("NAME:" + sellerChartLabel);
                    double ordDiscountAmt = 0.0;
                    double.TryParse(SafeString(ord, "discount_amount", "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out ordDiscountAmt);
                    if (!accountRevenueMap.ContainsKey(accKey))
                    {
                        accountRevenueMap[accKey] = 0.0;
                        accountOrderCountMap[accKey] = 0;
                        accountItemsCountMap[accKey] = 0;
                        accountDiscountMap[accKey] = 0.0;
                        accountIdMap[accKey] = accId;
                        accountUsernameMap[accKey] = "-";
                        accountRoleMap[accKey] = string.IsNullOrEmpty(accId) ? "Kênh ngoài" : "Đã xóa";
                        accountLabelMap[accKey] = sellerChartLabel;
                    }
                    accountRevenueMap[accKey] += amount;
                    accountOrderCountMap[accKey] += 1;
                    accountItemsCountMap[accKey] += items;
                    accountDiscountMap[accKey] += ordDiscountAmt;
                }

                string payMethod = SafeString(ord, "payment_method", "CASH");
                if (payMethod.ToUpperInvariant() == "CASH") payMethod = "Tiền mặt";
                else if (payMethod.ToUpperInvariant() == "TRANSFER" || payMethod.ToUpperInvariant() == "BANK") payMethod = "Chuyển khoản";

                DateTime dt;
                TryParseSalesDateTime(SafeString(ord, "created_at"), out dt);
                if (dt != DateTime.MinValue)
                {
                    DateTime dKey = dt.Date;
                    if (!dayBucketMap.ContainsKey(dKey)) dayBucketMap[dKey] = 0.0;
                    dayBucketMap[dKey] += amount;

                    int hr = dt.Hour;
                    if (!hourBucketMap.ContainsKey(hr)) hourBucketMap[hr] = 0.0;
                    hourBucketMap[hr] += amount;

                    int wdIdx = ((int)dt.DayOfWeek + 6) % 7;
                    weekdayBucketMap[wdIdx] += amount;
                }

                string code = SafeString(ord, "code");
                string custName = SafeString(ord, "customer_name", "Khách lẻ").Trim();
                if (string.IsNullOrEmpty(custName)) custName = "Khách lẻ";
                if (!customerRevMap.ContainsKey(custName))
                {
                    customerRevMap[custName] = 0.0;
                    customerLabelMap[custName] = custName;
                }
                customerRevMap[custName] += amount;

                string couponCode = SafeString(ord, "coupon_code");
                double discountAmt = 0.0;
                double.TryParse(SafeString(ord, "discount_amount", "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out discountAmt);
                string couponDisplay = "-";
                if (!string.IsNullOrEmpty(couponCode))
                {
                    couponDisplay = discountAmt > 0
                        ? string.Format("{0} (-{1:N0} đ)", couponCode, discountAmt)
                        : couponCode;
                }
                else if (discountAmt > 0)
                {
                    couponDisplay = string.Format("-{0:N0} đ", discountAmt);
                }

                string itemsJson = SafeString(ord, "items_json", "[]");
                if (!string.IsNullOrEmpty(itemsJson) && itemsJson != "[]")
                {
                    try
                    {
                        var rawList = serializer.DeserializeObject(itemsJson) as object[];
                        if (rawList != null && rawList.Length > 0)
                        {
                            double explicitLineSum = 0.0;
                            int totalLineQty = 0;
                            for (int j = 0; j < rawList.Length; j++)
                            {
                                var itemDict = rawList[j] as Dictionary<string, object>;
                                if (itemDict == null) continue;
                                int q = 1;
                                int.TryParse(SafeString(itemDict, "quantity", "1"), out q);
                                if (q <= 0) q = 1;
                                totalLineQty += q;
                                double unitPrice = 0.0;
                                if (!double.TryParse(SafeString(itemDict, "price", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out unitPrice))
                                {
                                    double.TryParse(SafeString(itemDict, "retail_price", "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out unitPrice);
                                }
                                explicitLineSum += unitPrice * q;
                            }

                            for (int j = 0; j < rawList.Length; j++)
                            {
                                var itemDict = rawList[j] as Dictionary<string, object>;
                                if (itemDict != null)
                                {
                                    string sku = SafeString(itemDict, "sku");
                                    string pName = SafeString(itemDict, "name");
                                    if (string.IsNullOrEmpty(sku)) sku = !string.IsNullOrEmpty(pName) ? pName : "SP";
                                    if (string.IsNullOrEmpty(pName)) pName = sku;
                                    int q = 1;
                                    int.TryParse(SafeString(itemDict, "quantity", "1"), out q);
                                    if (q <= 0) q = 1;

                                    double unitPrice = 0.0;
                                    if (!double.TryParse(SafeString(itemDict, "price", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out unitPrice))
                                    {
                                        double.TryParse(SafeString(itemDict, "retail_price", "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out unitPrice);
                                    }
                                    double lineRev = unitPrice * q;
                                    if (explicitLineSum <= 0.01 && totalLineQty > 0 && amount > 0)
                                    {
                                        lineRev = amount * ((double)q / totalLineQty);
                                    }

                                    if (!productQtyMap.ContainsKey(sku)) productQtyMap[sku] = 0;
                                    if (!productRevMap.ContainsKey(sku)) productRevMap[sku] = 0.0;
                                    productQtyMap[sku] += q;
                                    productRevMap[sku] += lineRev;
                                    productNameMap[sku] = pName;
                                }
                            }
                        }
                    }
                    catch { }
                }

                int rowIdx = gridSalesOrders.Rows.Add(
                    i + 1,
                    code,
                    custName,
                    sellerGridDisplay,
                    dt != DateTime.MinValue ? dt.ToString("dd/MM/yyyy HH:mm") : createdAtFallback(ord),
                    items,
                    couponDisplay,
                    payMethod,
                    string.Format("{0:N0} đ", amount)
                );
                gridSalesOrders.Rows[rowIdx].Tag = ord;
            }

            int totalOrdersCount = filteredOrders.Count;
            double netPeriodRevenue = Math.Max(0.0, totalRevenue - totalFilteredReturns);
            double aov = totalOrdersCount > 0 ? (totalRevenue / totalOrdersCount) : 0.0;

            tileSalesRevenue.UpdateData(string.Format("{0:N0} đ", totalRevenue), "");
            tileSalesOrders.UpdateData(string.Format("{0} đơn", totalOrdersCount), "");
            tileSalesItems.UpdateData(totalItemsCount.ToString(CultureInfo.InvariantCulture), "");
            tileSalesAov.UpdateData(string.Format("{0:N0} đ", aov), "");

            if (badgeSalesNetTotal != null)
            {
                badgeSalesNetTotal.SetAmountText(string.Format(CultureInfo.GetCultureInfo("vi-VN"), "{0:N0}", netPeriodRevenue > 0 ? netPeriodRevenue : totalRevenue));
            }

            if (tableHeader != null)
            {
                tableHeader.Text = string.Format("DANH SÁCH ĐƠN HÀNG CHI TIẾT · {0} ĐƠN · {1:N0} Đ", totalOrdersCount, totalRevenue);
            }

            Color kiotBlue = Color.FromArgb(0, 102, 255);
            var timelineItems = new List<ChartItem>();
            if (string.Equals(_salesTrendGroupMode, "hour", StringComparison.OrdinalIgnoreCase))
            {
                int minH = 8;
                int maxH = 21;
                foreach (var hk in hourBucketMap.Keys)
                {
                    if (hk < minH) minH = hk;
                    if (hk > maxH) maxH = hk;
                }
                for (int h = minH; h <= maxH; h++)
                {
                    double hv = hourBucketMap.ContainsKey(h) ? hourBucketMap[h] : 0.0;
                    timelineItems.Add(new ChartItem(string.Format("{0:D2}:00", h), hv, kiotBlue));
                }
            }
            else if (string.Equals(_salesTrendGroupMode, "weekday", StringComparison.OrdinalIgnoreCase))
            {
                string[] wdNames = new string[] { "T2", "T3", "T4", "T5", "T6", "T7", "CN" };
                for (int w = 0; w < 7; w++)
                {
                    timelineItems.Add(new ChartItem(wdNames[w], weekdayBucketMap[w], kiotBlue));
                }
            }
            else
            {
                var dayEntries = new List<KeyValuePair<DateTime, double>>(dayBucketMap);
                int startIdx = Math.Max(0, dayEntries.Count - 31);
                bool sameMonth = true;
                int refMonth = dayEntries.Count > 0 ? dayEntries[startIdx].Key.Month : -1;
                int refYear = dayEntries.Count > 0 ? dayEntries[startIdx].Key.Year : -1;
                for (int k = startIdx; k < dayEntries.Count; k++)
                {
                    if (dayEntries[k].Key.Month != refMonth || dayEntries[k].Key.Year != refYear)
                    {
                        sameMonth = false;
                        break;
                    }
                }
                for (int k = startIdx; k < dayEntries.Count; k++)
                {
                    var kv = dayEntries[k];
                    string dLabel = sameMonth ? kv.Key.ToString("dd") : kv.Key.ToString("dd/MM");
                    timelineItems.Add(new ChartItem(dLabel, kv.Value, kiotBlue));
                }
            }
            chartSalesTrend.SetData(timelineItems);

            var productItems = new List<ChartItem>();
            if (string.Equals(_salesTopProductMetric, "qty", StringComparison.OrdinalIgnoreCase))
            {
                var sortedProducts = new List<KeyValuePair<string, int>>(productQtyMap);
                sortedProducts.Sort((x, y) => y.Value.CompareTo(x.Value));
                int maxTop = Math.Min(10, sortedProducts.Count);
                for (int k = 0; k < maxTop; k++)
                {
                    var kv = sortedProducts[k];
                    string pName = productNameMap.ContainsKey(kv.Key) ? productNameMap[kv.Key] : kv.Key;
                    productItems.Add(new ChartItem(pName, kv.Value, kiotBlue, kv.Key));
                }
            }
            else
            {
                var sortedProductsRev = new List<KeyValuePair<string, double>>(productRevMap);
                sortedProductsRev.Sort((x, y) => y.Value.CompareTo(x.Value));
                int maxTop = Math.Min(10, sortedProductsRev.Count);
                for (int k = 0; k < maxTop; k++)
                {
                    var kv = sortedProductsRev[k];
                    string pName = productNameMap.ContainsKey(kv.Key) ? productNameMap[kv.Key] : kv.Key;
                    productItems.Add(new ChartItem(pName, kv.Value, kiotBlue, kv.Key));
                }
            }
            chartSalesTopProducts.SetData(productItems);

            if (chartSalesTopCustomers != null)
            {
                var sortedCusts = new List<KeyValuePair<string, double>>(customerRevMap);
                sortedCusts.Sort((x, y) => y.Value.CompareTo(x.Value));
                var custItems = new List<ChartItem>();
                int maxCust = Math.Min(10, sortedCusts.Count);
                for (int k = 0; k < maxCust; k++)
                {
                    var kv = sortedCusts[k];
                    if (kv.Value <= 0) continue;
                    string cLabel = customerLabelMap.ContainsKey(kv.Key) ? customerLabelMap[kv.Key] : kv.Key;
                    custItems.Add(new ChartItem(cLabel, kv.Value, kiotBlue));
                }
                chartSalesTopCustomers.SetData(custItems);
            }

            if (cardSalesRecentActivity != null)
            {
                var activities = new List<RecentActivityEntry>();
                var vi = CultureInfo.GetCultureInfo("vi-VN");
                for (int i = 0; i < _allSalesOrders.Count; i++)
                {
                    var ord = _allSalesOrders[i];
                    DateTime dt;
                    TryParseSalesDateTime(SafeString(ord, "created_at"), out dt);
                    double amt = 0.0;
                    double.TryParse(SafeString(ord, "total_amount", "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out amt);
                    string actor = SafeString(ord, "salesperson_name").Trim();
                    if (string.IsNullOrEmpty(actor)) actor = SafeString(ord, "customer_name", "Cửa hàng").Trim();
                    if (string.IsNullOrEmpty(actor)) actor = "Thu ngân";
                    activities.Add(new RecentActivityEntry
                    {
                        ActorName = actor,
                        ActionVerb = "bán đơn hàng",
                        ValueSuffix = string.Format(vi, "với giá trị {0:N0}", amt),
                        RelativeTime = FormatRelativeTimeVn(dt, now),
                        Kind = "sale",
                        Timestamp = dt
                    });
                }
                if (_allSalesReturns != null)
                {
                    for (int i = 0; i < _allSalesReturns.Count; i++)
                    {
                        var ret = _allSalesReturns[i];
                        DateTime dt;
                        TryParseSalesDateTime(SafeString(ret, "created_at"), out dt);
                        double amt = 0.0;
                        double.TryParse(SafeString(ret, "total_amount", "0"), NumberStyles.Any, CultureInfo.InvariantCulture, out amt);
                        string actor = SafeString(ret, "salesperson_name").Trim();
                        if (string.IsNullOrEmpty(actor)) actor = "Thu ngân";
                        activities.Add(new RecentActivityEntry
                        {
                            ActorName = actor,
                            ActionVerb = "nhận trả hàng",
                            ValueSuffix = string.Format(vi, "với giá trị {0:N0}", amt),
                            RelativeTime = FormatRelativeTimeVn(dt, now),
                            Kind = "return",
                            Timestamp = dt
                        });
                    }
                }
                if (_salesRecentReceipts != null)
                {
                    for (int i = 0; i < _salesRecentReceipts.Count; i++)
                    {
                        var rec = _salesRecentReceipts[i];
                        DateTime dt;
                        TryParseSalesDateTime(SafeString(rec, "created_at"), out dt);
                        string supplier = SafeString(rec, "supplier_name", SafeString(rec, "supplier", "Kho chính")).Trim();
                        if (string.IsNullOrEmpty(supplier)) supplier = "Kho chính";
                        int totalTags = 0;
                        int.TryParse(SafeString(rec, "total_items", SafeString(rec, "total_tags", "0")), out totalTags);
                        activities.Add(new RecentActivityEntry
                        {
                            ActorName = supplier,
                            ActionVerb = "nhập hàng",
                            ValueSuffix = totalTags > 0 ? string.Format("({0} SP)", totalTags) : "với giá trị 0",
                            RelativeTime = FormatRelativeTimeVn(dt, now),
                            Kind = "inbound",
                            Timestamp = dt
                        });
                    }
                }
                activities.Sort((a, b) => b.Timestamp.CompareTo(a.Timestamp));
                if (activities.Count > 12) activities.RemoveRange(12, activities.Count - 12);
                cardSalesRecentActivity.SetData(activities);
            }

            var sortedAcc = new List<KeyValuePair<string, double>>(accountRevenueMap);
            sortedAcc.Sort((x, y) =>
            {
                int cmpRev = y.Value.CompareTo(x.Value);
                if (cmpRev != 0) return cmpRev;
                int ordX = accountOrderCountMap.ContainsKey(x.Key) ? accountOrderCountMap[x.Key] : 0;
                int ordY = accountOrderCountMap.ContainsKey(y.Key) ? accountOrderCountMap[y.Key] : 0;
                int cmpOrd = ordY.CompareTo(ordX);
                if (cmpOrd != 0) return cmpOrd;
                string lblX = accountLabelMap.ContainsKey(x.Key) ? accountLabelMap[x.Key] : x.Key;
                string lblY = accountLabelMap.ContainsKey(y.Key) ? accountLabelMap[y.Key] : y.Key;
                return string.Compare(lblX, lblY, StringComparison.OrdinalIgnoreCase);
            });

            if (gridSalesByAccount != null)
            {
                for (int k = 0; k < sortedAcc.Count; k++)
                {
                    var kv = sortedAcc[k];
                    string kId = kv.Key;
                    string label = accountLabelMap.ContainsKey(kId) ? accountLabelMap[kId] : kId;
                    string uname = accountUsernameMap.ContainsKey(kId) ? accountUsernameMap[kId] : "-";
                    string roleStr = accountRoleMap.ContainsKey(kId) ? accountRoleMap[kId] : "-";
                    int ordCnt = accountOrderCountMap.ContainsKey(kId) ? accountOrderCountMap[kId] : 0;
                    int itemCnt = accountItemsCountMap.ContainsKey(kId) ? accountItemsCountMap[kId] : 0;
                    double discSum = accountDiscountMap.ContainsKey(kId) ? accountDiscountMap[kId] : 0.0;
                    double sharePct = totalRevenue > 0 ? (kv.Value / totalRevenue * 100.0) : 0.0;

                    int rIdx = gridSalesByAccount.Rows.Add(
                        k + 1,
                        label,
                        uname,
                        roleStr,
                        ordCnt,
                        itemCnt,
                        discSum > 0 ? string.Format("{0:N0} đ", discSum) : "-",
                        string.Format("{0:N0} đ", kv.Value),
                        string.Format("{0:0.0}%", sharePct));
                    string rawAid = accountIdMap.ContainsKey(kId) ? accountIdMap[kId] : "";
                    gridSalesByAccount.Rows[rIdx].Tag = rawAid;
                }
                if (staffSalesContainer != null)
                {
                    staffSalesContainer.Height = Math.Min(330, Math.Max(190, 68 + Math.Max(1, gridSalesByAccount.Rows.Count) * 52));
                }
                if (staffSalesHeader != null)
                {
                    staffSalesHeader.Text = string.Format(
                        "THỐNG KÊ DOANH SỐ TỪNG NHÂN VIÊN · {0} TÀI KHOẢN · TỔNG DOANH THU: {1:N0} Đ",
                        gridSalesByAccount.Rows.Count,
                        totalRevenue);
                }
            }

            if (chartSalesByAccount != null)
            {
                var accChartItems = new List<ChartItem>();
                for (int k = 0; k < sortedAcc.Count && accChartItems.Count < 5; k++)
                {
                    var kv = sortedAcc[k];
                    int ordCnt = accountOrderCountMap.ContainsKey(kv.Key) ? accountOrderCountMap[kv.Key] : 0;
                    if (ordCnt == 0 && kv.Value <= 0) continue;
                    string label = accountLabelMap.ContainsKey(kv.Key) ? accountLabelMap[kv.Key] : kv.Key;
                    accChartItems.Add(new ChartItem(label, kv.Value, ChartPalette.Get(accChartItems.Count), "", string.Format("{0} đơn", ordCnt)));
                }
                chartSalesByAccount.SetData(accChartItems);
            }
        }

        private static string createdAtFallback(Dictionary<string, object> ord)
        {
            return SafeString(ord, "created_at", "-");
        }

        private void SetupHardwareListening()
        {
            _wedgeFlushTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _wedgeFlushTimer.Tick += (s, e) =>
            {
                _wedgeFlushTimer.Stop();
                if (!Visible || _currentAccount == null || IsTextInputFocused())
                {
                    _keyboardWedgeBuffer.Clear();
                    return;
                }
                var raw = _keyboardWedgeBuffer.ToString().Trim();
                _keyboardWedgeBuffer.Clear();
                if (raw.Length >= 4)
                {
                    HandleIncomingEpc(raw);
                }
            };

            RfidManager.Instance.OnTagScanned += (epc) =>
            {
                SafeInvoke(() => HandleIncomingEpc(epc));
            };

            RfidManager.Instance.Start();
        }

        private bool IsTextInputFocused()
        {
            if (txtInboundReceiptCode != null && txtInboundReceiptCode.Box != null && txtInboundReceiptCode.Box.Focused) return true;
            if (txtInboundNotes != null && txtInboundNotes.Box != null && txtInboundNotes.Box.Focused) return true;
            if (txtPosCoupon != null && txtPosCoupon.Box != null && txtPosCoupon.Box.Focused) return true;
            if (txtCatalogSearch != null && txtCatalogSearch.Focused) return true;
            if (txtCustomersSearch != null && txtCustomersSearch.Focused) return true;
            if (txtCouponsSearch != null && txtCouponsSearch.Focused) return true;
            if (txtInboundHistorySearch != null && txtInboundHistorySearch.Focused) return true;
            if (txtOutboundHistorySearch != null && txtOutboundHistorySearch.Focused) return true;
            if (txtAccountsSearch != null && txtAccountsSearch.Focused) return true;
            Control c = this.ActiveControl;
            while (c is ContainerControl)
            {
                var cc = (ContainerControl)c;
                if (cc.ActiveControl == null || cc.ActiveControl == c) break;
                c = cc.ActiveControl;
            }
            return (c is TextBoxBase) || (c is SoftInput);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (IsTextInputFocused())
            {
                _keyboardWedgeBuffer.Clear();
                if (_wedgeFlushTimer != null) _wedgeFlushTimer.Stop();
                return base.ProcessCmdKey(ref msg, keyData);
            }

            var now = DateTime.Now;
            if ((now - _lastKeyTime).TotalMilliseconds > 500)
            {
                _keyboardWedgeBuffer.Clear();
            }
            _lastKeyTime = now;

            var key = keyData & Keys.KeyCode;
            if (key == Keys.Enter)
            {
                if (_wedgeFlushTimer != null) _wedgeFlushTimer.Stop();
                var raw = _keyboardWedgeBuffer.ToString().Trim();
                _keyboardWedgeBuffer.Clear();
                if (raw.Length >= 4)
                {
                    HandleIncomingEpc(raw);
                    return true;
                }
            }
            else if (key >= Keys.D0 && key <= Keys.D9)
            {
                _keyboardWedgeBuffer.Append((char)('0' + (key - Keys.D0)));
                TriggerWedgeTimer();
            }
            else if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            {
                _keyboardWedgeBuffer.Append((char)('0' + (key - Keys.NumPad0)));
                TriggerWedgeTimer();
            }
            else if (key >= Keys.A && key <= Keys.Z)
            {
                _keyboardWedgeBuffer.Append((char)('A' + (key - Keys.A)));
                TriggerWedgeTimer();
            }
            else if (key == Keys.Space || key == Keys.Tab)
            {
                _keyboardWedgeBuffer.Append(' ');
                TriggerWedgeTimer();
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void TriggerWedgeTimer()
        {
            if (_keyboardWedgeBuffer.Length >= 4 && _wedgeFlushTimer != null)
            {
                _wedgeFlushTimer.Stop();
                _wedgeFlushTimer.Start();
            }
        }

        private void HandleIncomingEpc(string raw)
        {
            if (!Visible || _currentAccount == null) return;
            RfidManager.LogToFile("[MAIN HANDLE INCOMING]: " + raw);
            var tags = EpcParser.ExtractEpcs(raw);
            if (tags.Count == 0)
            {
                var clean = raw.Trim().ToUpperInvariant();
                if (clean.Length >= 4) tags.Add(clean);
            }

            if (IsActivePage(panelPos))
            {
                if (_posCheckoutBusy || _customerDisplayCheckoutActive) return;
                bool anyChanged = false;
                for (int i = 0; i < tags.Count; i++)
                {
                    if (ProcessPosTag(tags[i], false))
                    {
                        anyChanged = true;
                    }
                }
                if (anyChanged)
                {
                    UpdatePosDisplay();
                }
            }
            else if (IsActivePage(panelReturn))
            {
                if (_posReturnBusy) return;
                bool anyChanged = false;
                for (int i = 0; i < tags.Count; i++)
                {
                    if (ProcessReturnTag(tags[i], false))
                    {
                        anyChanged = true;
                    }
                }
                if (anyChanged)
                {
                    UpdateReturnDisplay();
                }
            }
            else if (IsActivePage(panelInbound))
            {
                if (_inboundSubmitBusy) return;
                var clean = raw.Trim();
                if (MatchAndSelectProduct(clean))
                {
                    Notify("Đã nhận diện sản phẩm: " + cmbInboundItem.SelectedItem.Text, false);
                    return;
                }
                if (MatchAndSelectBin(clean))
                {
                    Notify("Đã nhận diện ô cất: " + cmbInboundBin.SelectedItem.Text, false);
                    return;
                }
                AddInboundEpcs(raw);
            }
            else if (IsActivePage(panelOutbound))
            {
                for (int i = 0; i < tags.Count; i++)
                {
                    ProcessOutboundTag(tags[i]);
                }
            }
        }

        private void ToggleCustomerDisplayFromPos()
        {
            if (AppConfig.CustomerDisplayActive && _customerDisplay != null && _customerDisplay.Visible)
            {
                AppConfig.CustomerDisplayActive = false;
                AppConfig.Save();
                SyncCustomerDisplay();
                Notify("Đã tắt màn hình khách hàng.");
                return;
            }

            AppConfig.CustomerDisplayActive = true;
            AppConfig.Save();
            SyncCustomerDisplay();
            if (_customerDisplay != null && _customerDisplay.Visible)
            {
                Notify("Đã bật màn hình khách hàng trên màn hình phụ.");
            }
            else
            {
                Notify("Chưa phát hiện màn hình phụ. Cắm màn hình thứ 2 và bật Win + P → Extend.", true);
            }
        }

        private void UpdateCustomerDisplayButtonText()
        {
            if (btnPosCustomerDisplay == null) return;
            bool showing = AppConfig.CustomerDisplayActive && _customerDisplay != null && !_customerDisplay.IsDisposed && _customerDisplay.Visible;
            btnPosCustomerDisplay.Text = showing
                ? "Màn hình khách: Bật"
                : (AppConfig.CustomerDisplayActive ? "Màn hình khách: Chờ màn phụ" : "Màn hình khách: Tắt");
            btnPosCustomerDisplay.Kind = ButtonKind.Secondary;
            btnPosCustomerDisplay.Width = btnPosCustomerDisplay.MeasureWidth();
            if (btnPosCustomerDisplay.Parent != null)
            {
                btnPosCustomerDisplay.Parent.PerformLayout();
            }
        }

        private string GetSelectedPosCustomerDisplayName()
        {
            string customerId = (cmbPosCustomer != null && cmbPosCustomer.SelectedItem != null) ? cmbPosCustomer.SelectedItem.Value : "";
            if (string.IsNullOrEmpty(customerId)) return "Khách lẻ";
            var matchedCust = _customerItems.Find(x => SafeString(x, "id").Equals(customerId, StringComparison.OrdinalIgnoreCase));
            if (matchedCust != null)
            {
                string cName = SafeString(matchedCust, "name").Trim();
                if (!string.IsNullOrEmpty(cName)) return cName;
            }
            return "Khách lẻ";
        }

        private CustomerDisplayState BuildCustomerDisplayCartState(CustomerDisplayStage stage, Dictionary<string, object> billOverride = null)
        {
            var st = new CustomerDisplayState
            {
                Stage = stage,
                SellerName = SafeString(_currentAccount, "full_name", SafeString(_currentAccount, "username"))
            };

            if (billOverride != null)
            {
                st.OrderCode = SafeString(billOverride, "order_code", SafeString(billOverride, "code", ""));
                st.CustomerName = SafeString(billOverride, "customer_name", "Khách lẻ");
                st.CouponCode = SafeString(billOverride, "coupon_code", "");
                st.SubtotalAmount = SafeDecimal(billOverride, "subtotal_amount");
                st.DiscountAmount = SafeDecimal(billOverride, "discount_amount");
                st.VatPercent = SafeDecimal(billOverride, "vat_percent");
                st.VatAmount = SafeDecimal(billOverride, "vat_amount");
                st.PayableAmount = SafeDecimal(billOverride, "total_amount");
                decimal overrideAfterDisc = Math.Max(0m, st.SubtotalAmount - st.DiscountAmount);
                if (st.VatAmount <= 0m && st.VatPercent > 0m && overrideAfterDisc > 0m)
                {
                    st.VatAmount = Math.Round(overrideAfterDisc * st.VatPercent / 100m, 0, MidpointRounding.AwayFromZero);
                }
                else if (st.VatAmount <= 0m && st.PayableAmount > overrideAfterDisc && overrideAfterDisc > 0m)
                {
                    st.VatAmount = st.PayableAmount - overrideAfterDisc;
                }
                st.TotalItems = SafeInt(billOverride, "total_items", 0);
                var billItems = ExtractBillItems(billOverride);
                int computedQty = 0;
                for (int i = 0; i < billItems.Count; i++)
                {
                    var bi = billItems[i];
                    int q = SafeInt(bi, "quantity", SafeInt(bi, "qty", 1));
                    decimal p = bi.ContainsKey("unit_price") ? SafeDecimal(bi, "unit_price") : SafeDecimal(bi, "price");
                    computedQty += q;
                    st.Lines.Add(new CustomerDisplayLine
                    {
                        Sku = SafeString(bi, "sku"),
                        Name = SafeString(bi, "name", SafeString(bi, "sku")),
                        Quantity = q,
                        UnitPrice = p,
                        LineTotal = q * p
                    });
                }
                if (st.TotalItems <= 0) st.TotalItems = computedQty;
                return st;
            }

            st.CustomerName = GetSelectedPosCustomerDisplayName();
            st.CouponCode = _appliedPosCouponCode ?? "";
            st.SubtotalAmount = _posSubtotal;
            st.DiscountAmount = _posDiscount;
            decimal cartAfterDisc = Math.Max(0m, _posSubtotal - _posDiscount);
            st.VatPercent = AppConfig.VatRate;
            st.VatAmount = AppConfig.CalcVatAmount(cartAfterDisc);
            st.PayableAmount = cartAfterDisc + st.VatAmount;
            int totalQty = 0;
            for (int i = 0; i < _posCart.Count; i++)
            {
                var c = _posCart[i];
                int q = (int)c["quantity"];
                decimal p = (decimal)c["price"];
                totalQty += q;
                st.Lines.Add(new CustomerDisplayLine
                {
                    Sku = SafeString(c, "sku"),
                    Name = SafeString(c, "name", SafeString(c, "sku")),
                    Quantity = q,
                    UnitPrice = p,
                    LineTotal = q * p
                });
            }
            st.TotalItems = totalQty;
            return st;
        }

        private void SyncCustomerDisplay()
        {
            if (IsDisposed) return;
            if (!AppConfig.CustomerDisplayActive || !Visible)
            {
                _customerDisplayScreenDevice = "";
                if (_customerDisplay != null)
                {
                    _customerDisplay.HideDisplay();
                }
                UpdateCustomerDisplayButtonText();
                return;
            }

            Screen target = CustomerDisplayForm.ResolveTargetScreen(this, AppConfig.CustomerDisplayDevice);
            if (target == null)
            {
                _customerDisplayScreenDevice = "";
                if (_customerDisplay != null)
                {
                    _customerDisplay.HideDisplay();
                }
                UpdateCustomerDisplayButtonText();
                return;
            }

            if (_customerDisplay == null || _customerDisplay.IsDisposed)
            {
                _customerDisplay = new CustomerDisplayForm(_brandLogo);
                _customerDisplay.FormClosed += (s, e) => SafeInvoke(() => UpdateCustomerDisplayButtonText());
            }
            _customerDisplayScreenDevice = target.DeviceName ?? "";
            _customerDisplay.ShowOnScreen(target);
            if (!_customerDisplayCheckoutActive)
            {
                RefreshCustomerDisplayCart(false);
            }
            UpdateCustomerDisplayButtonText();
        }

        private void RefreshCustomerDisplayCart(bool forceIdle)
        {
            if (_customerDisplay == null || _customerDisplay.IsDisposed || _customerDisplayCheckoutActive) return;
            if (_posCart.Count == 0)
            {
                if (!forceIdle && _customerDisplay.CurrentStage == CustomerDisplayStage.Paid) return;
                _customerDisplay.UpdateState(BuildCustomerDisplayCartState(CustomerDisplayStage.Idle));
                return;
            }
            _customerDisplay.UpdateState(BuildCustomerDisplayCartState(CustomerDisplayStage.Cart));
        }

        private void ShowCustomerCheckoutPayment(Dictionary<string, object> bill)
        {
            if (_customerDisplay == null || _customerDisplay.IsDisposed || !_customerDisplay.Visible) return;
            _customerDisplay.UpdateState(BuildCustomerDisplayCartState(CustomerDisplayStage.CheckoutPayment, bill));
        }

        private void ShowCustomerPaid(Dictionary<string, object> billData)
        {
            if (_customerDisplay == null || _customerDisplay.IsDisposed || !_customerDisplay.Visible) return;
            _customerDisplay.UpdateState(BuildCustomerDisplayCartState(CustomerDisplayStage.Paid, billData));
        }

        private void SetTrendMode(string mode)
        {
            _trendMode = mode ?? "7d";
            if (btnTrend7D != null) btnTrend7D.Kind = _trendMode == "7d" ? ButtonKind.Primary : ButtonKind.Secondary;
            if (btnTrend30D != null) btnTrend30D.Kind = _trendMode == "30d" ? ButtonKind.Primary : ButtonKind.Secondary;
            if (btnTrendMonth != null) btnTrendMonth.Kind = _trendMode == "6m" ? ButtonKind.Primary : ButtonKind.Secondary;
            UpdateTrendChartData();
        }

        private void UpdateTrendChartData()
        {
            if (chartRackDensity == null) return;
            SafeThread.Run((_) =>
            {
                var trendList = ApiClient.Instance.GetInventoryTrend(null, _trendMode);
                SafeInvoke(() =>
                {
                    var items = new List<ChartItem>();
                    if (trendList != null && trendList.Count > 0)
                    {
                        for (int i = 0; i < trendList.Count; i++)
                        {
                            var d = trendList[i];
                            string label = SafeString(d, "label");
                            int val = SafeInt(d, "value", 0);
                            string extra = SafeString(d, "extra", val + " SP");
                            Color col = (i == trendList.Count - 1) ? ChartPalette.Emerald : ChartPalette.Blue;
                            items.Add(new ChartItem(label, val, col, "", extra));
                        }
                    }
                    chartRackDensity.SetData(items);
                });
            });
        }

        private void ShowImportInboundPoDialog()
        {
            using (var ofd = new OpenFileDialog())
            {
                ofd.Title = "Chọn file Excel/CSV đơn nhập kho (PO)";
                ofd.Filter = "Excel/CSV (*.xlsx;*.csv)|*.xlsx;*.csv|Tất cả (*.*)|*.*";
                if (ofd.ShowDialog(this) != DialogResult.OK) return;

                string detectedPo;
                string detectedSupplier;
                List<Dictionary<string, object>> parsedItems;
                try
                {
                    parsedItems = ExcelImporter.LoadPoFromFile(ofd.FileName, out detectedPo, out detectedSupplier);
                }
                catch (Exception ex)
                {
                    Notify("Không đọc được file PO: " + ex.Message, true);
                    return;
                }

                if (parsedItems == null || parsedItems.Count == 0)
                {
                    Notify("File không có dòng sản phẩm hợp lệ (cần cột SKU và Số lượng).", true);
                    return;
                }

                int totalReq = 0;
                for (int i = 0; i < parsedItems.Count; i++) totalReq += SafeInt(parsedItems[i], "required_qty", 1);

                var dlg = Ui.CreateDialog("Import đơn nhập kho (PO)", 640, 520);
                var txtCode = new SoftInput(null)
                {
                    Dock = DockStyle.Top,
                    Text = !string.IsNullOrEmpty(detectedPo) ? detectedPo : ("PO-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"))
                };
                txtCode.Box.CharacterCasing = CharacterCasing.Upper;
                var txtSup = new SoftInput(null)
                {
                    Dock = DockStyle.Top,
                    Placeholder = "Tên nhà cung cấp (tùy chọn)",
                    Text = detectedSupplier ?? ""
                };
                var grid = Ui.CreateGrid("Không có dòng sản phẩm", "");
                grid.Dock = DockStyle.Fill;
                grid.Columns.Add("sku", "Mã SKU");
                grid.Columns.Add("name", "Tên sản phẩm");
                grid.Columns.Add("qty", "SL cần nhập");
                grid.Columns["sku"].FillWeight = 28;
                grid.Columns["name"].FillWeight = 52;
                grid.Columns["qty"].FillWeight = 20;
                for (int i = 0; i < parsedItems.Count; i++)
                {
                    grid.Rows.Add(
                        SafeString(parsedItems[i], "sku"),
                        SafeString(parsedItems[i], "name"),
                        SafeInt(parsedItems[i], "required_qty", 1)
                    );
                }

                var lblSummary = new Label
                {
                    Text = string.Format("Tệp: {0}  ·  {1} mặt hàng  ·  Tổng {2} sản phẩm", Path.GetFileName(ofd.FileName), parsedItems.Count, totalReq),
                    Font = Theme.BodyStrong,
                    ForeColor = Theme.Ink,
                    Dock = DockStyle.Top,
                    Height = 28
                };

                var topPanel = new Panel { Dock = DockStyle.Top, Height = 152, Padding = new Padding(16, 12, 16, 8) };
                var lblCode = new Label { Text = "Mã đơn PO", Font = Theme.Caption, ForeColor = Theme.Muted, Dock = DockStyle.Top, Height = 18 };
                var lblSup = new Label { Text = "Nhà cung cấp", Font = Theme.Caption, ForeColor = Theme.Muted, Dock = DockStyle.Top, Height = 22, Padding = new Padding(0, 6, 0, 0) };
                topPanel.Controls.Add(lblSummary);
                topPanel.Controls.Add(txtSup);
                topPanel.Controls.Add(lblSup);
                topPanel.Controls.Add(txtCode);
                topPanel.Controls.Add(lblCode);

                var gridHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 0, 16, 8) };
                gridHost.Controls.Add(grid);

                var footer = new Panel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(16, 8, 16, 12) };
                var btnConfirm = new SoftButton("Tạo đơn PO & đồng bộ PDA", ButtonKind.Primary, "check") { Dock = DockStyle.Right, Width = 220 };
                var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null) { Dock = DockStyle.Right, Width = 90 };
                btnCancel.Click += (s, e) => dlg.Close();
                btnConfirm.Click += (s, e) =>
                {
                    btnConfirm.Enabled = false;
                    string poCodeIn = (txtCode.Text ?? "").Trim().ToUpperInvariant();
                    string supIn = (txtSup.Text ?? "").Trim();
                    string noteIn = "Import PO từ file " + Path.GetFileName(ofd.FileName);
                    SafeThread.Run((_) =>
                    {
                        string createdCode;
                        int createdReq;
                        string err;
                        bool ok = ApiClient.Instance.CreateInboundOrder(poCodeIn, "", supIn, noteIn, parsedItems, out createdCode, out createdReq, out err);
                        SafeInvoke(() =>
                        {
                            btnConfirm.Enabled = true;
                            if (ok)
                            {
                                dlg.Close();
                                Notify("Đã tạo đơn " + (createdCode ?? poCodeIn) + " (" + createdReq + " SP) — PDA đã có thể quét nhập!");
                                LoadInboundData();
                            }
                            else
                            {
                                Notify(string.IsNullOrEmpty(err) ? "Không thể tạo đơn PO." : err, true);
                            }
                        });
                    });
                };
                footer.Controls.Add(btnCancel);
                footer.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8 });
                footer.Controls.Add(btnConfirm);

                dlg.Controls.Add(gridHost);
                dlg.Controls.Add(topPanel);
                dlg.Controls.Add(footer);
                dlg.ShowDialog(this);
            }
        }

        private void ShowInboundPoListDialog()
        {
            var dlg = Ui.CreateDialog("Danh sách đơn nhập kho (PO)", 780, 500);
            var grid = Ui.CreateGrid("Chưa có đơn PO nào", "Bấm Import đơn PO trên màn hình Nhập kho để tạo đơn cho PDA.");
            grid.Dock = DockStyle.Fill;
            grid.Columns.Add("code", "Mã PO");
            grid.Columns.Add("supplier", "Nhà cung cấp");
            grid.Columns.Add("progress", "Tiến độ");
            grid.Columns.Add("status", "Trạng thái");
            grid.Columns.Add("created", "Ngày tạo");
            grid.Columns["code"].FillWeight = 22;
            grid.Columns["supplier"].FillWeight = 24;
            grid.Columns["progress"].FillWeight = 16;
            grid.Columns["status"].FillWeight = 16;
            grid.Columns["created"].FillWeight = 22;

            var poList = new List<Dictionary<string, object>>();
            Action loadOrders = () =>
            {
                SafeThread.Run((_) =>
                {
                    var rows = ApiClient.Instance.GetInboundOrders();
                    SafeInvoke(() =>
                    {
                        poList.Clear();
                        grid.Rows.Clear();
                        if (rows != null)
                        {
                            for (int i = 0; i < rows.Count; i++)
                            {
                                var r = rows[i];
                                poList.Add(r);
                                string st = SafeString(r, "status").ToUpperInvariant();
                                string stLabel = st == "COMPLETED" ? "Hoàn tất" : (st == "PROCESSING" ? "Đang nhập" : "Chờ nhập");
                                int rec = SafeInt(r, "total_received", 0);
                                int req = SafeInt(r, "total_required", 0);
                                grid.Rows.Add(
                                    SafeString(r, "code"),
                                    SafeString(r, "supplier_name", "-"),
                                    rec + " / " + req + " SP",
                                    stLabel,
                                    SafeString(r, "created_at")
                                );
                            }
                        }
                    });
                });
            };

            var gridHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 8) };
            gridHost.Controls.Add(grid);

            var footer = new Panel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(16, 8, 16, 12) };
            var btnRefresh = new SoftButton("Làm mới", ButtonKind.Secondary, "refresh") { Dock = DockStyle.Left, Width = 110 };
            var btnDelete = new SoftButton("Xóa PO chọn", ButtonKind.DangerGhost, "trash") { Dock = DockStyle.Left, Width = 130 };
            var btnClose = new SoftButton("Đóng", ButtonKind.Primary, null) { Dock = DockStyle.Right, Width = 100 };
            btnClose.Click += (s, e) => dlg.Close();
            btnRefresh.Click += (s, e) => loadOrders();
            btnDelete.Click += (s, e) =>
            {
                if (grid.SelectedRows.Count == 0) return;
                int rowIdx = grid.SelectedRows[0].Index;
                if (rowIdx < 0 || rowIdx >= poList.Count) return;
                string id = SafeString(poList[rowIdx], "id");
                string code = SafeString(poList[rowIdx], "code");
                if (MessageBox.Show(dlg, "Xóa đơn PO " + code + "?", "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                SafeThread.Run((_) =>
                {
                    string err;
                    bool ok = ApiClient.Instance.DeleteInboundOrder(id, out err);
                    SafeInvoke(() =>
                    {
                        if (ok) { Notify("Đã xóa đơn PO " + code); loadOrders(); }
                        else Notify(string.IsNullOrEmpty(err) ? "Không thể xóa đơn PO." : err, true);
                    });
                });
            };
            footer.Controls.Add(btnClose);
            footer.Controls.Add(btnDelete);
            footer.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 8 });
            footer.Controls.Add(btnRefresh);

            dlg.Controls.Add(gridHost);
            dlg.Controls.Add(footer);
            loadOrders();
            dlg.ShowDialog(this);
        }
    }
}
