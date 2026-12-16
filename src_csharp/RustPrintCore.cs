using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace WmsNative
{
    public static class RustPrintCore
    {
        private const string DllName = "sidelax_core.dll";
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern void sidelax_free_str(IntPtr ptr);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sidelax_version();

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sidelax_format_counter(int padLength, int method, int lowercase, int preserveWidth, long value);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sidelax_resolve_template(byte[] templateUtf8, byte[] recordJsonUtf8, int index, byte[] dateUtf8, byte[] timeUtf8);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sidelax_encode_code128(byte[] textUtf8);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sidelax_build_rfid_zpl(byte[] configJsonUtf8, byte[] rawPayloadUtf8);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sidelax_build_zpl_from_bgra(int widthDots, int heightDots, int offsetYDots, int copies, IntPtr bgraPtr, int bgraLen, int bmpW, int bmpH, int stride, byte[] rfidZplUtf8);

        private static byte[] ToUtf8Z(string s)
        {
            if (string.IsNullOrEmpty(s)) return new byte[] { 0 };
            byte[] raw = Encoding.UTF8.GetBytes(s);
            byte[] res = new byte[raw.Length + 1];
            Buffer.BlockCopy(raw, 0, res, 0, raw.Length);
            return res;
        }

        private static string ConsumeUtf8Ptr(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return "";
            try
            {
                int len = 0;
                while (Marshal.ReadByte(ptr, len) != 0) len++;
                if (len == 0) return "";
                byte[] buf = new byte[len];
                Marshal.Copy(ptr, buf, 0, len);
                return Encoding.UTF8.GetString(buf);
            }
            finally
            {
                sidelax_free_str(ptr);
            }
        }

        public static string GetVersion()
        {
            return ConsumeUtf8Ptr(sidelax_version());
        }

        public static string FormatCounter(int padLength, int method, bool lowercase, bool preserveWidth, long value)
        {
            return ConsumeUtf8Ptr(sidelax_format_counter(padLength, method, lowercase ? 1 : 0, preserveWidth ? 1 : 0, value));
        }

        public static string ResolveTemplate(string template, Dictionary<string, string> record, int index)
        {
            if (string.IsNullOrEmpty(template)) return "";
            string recJson = record != null ? Serializer.Serialize(record) : "{}";
            string dateStr = DateTime.Now.ToString("dd/MM/yyyy");
            string timeStr = DateTime.Now.ToString("HH:mm");
            IntPtr ptr = sidelax_resolve_template(ToUtf8Z(template), ToUtf8Z(recJson), index, ToUtf8Z(dateStr), ToUtf8Z(timeStr));
            return ConsumeUtf8Ptr(ptr);
        }

        public static bool[] EncodeCode128(string text)
        {
            if (string.IsNullOrEmpty(text)) return new bool[0];
            string bits = ConsumeUtf8Ptr(sidelax_encode_code128(ToUtf8Z(text)));
            bool[] modules = new bool[bits.Length];
            for (int i = 0; i < bits.Length; i++)
            {
                modules[i] = bits[i] == '1';
            }
            return modules;
        }

        public static string BuildRfidZpl(RfidEncodeConfig config, string rawPayload)
        {
            if (config == null || !config.Enabled) return "";
            var dto = new Dictionary<string, object>
            {
                { "enabled", config.Enabled },
                { "memory_bank", config.MemoryBank ?? "EPC" },
                { "payload_encoding", config.PayloadEncoding ?? "HEX" },
                { "word_offset", config.WordOffset },
                { "read_write_position_dots", config.ReadWritePositionDots },
                { "void_on_error_length_dots", config.VoidOnErrorLengthDots },
                { "retry_count", config.RetryCount > 0 ? config.RetryCount : 3 },
                { "on_error_action", config.OnErrorAction ?? "None" },
                { "access_password", config.AccessPassword ?? "" },
                { "lock_after_write", config.LockAfterWrite }
            };
            string cfgJson = Serializer.Serialize(dto);
            string respJson = ConsumeUtf8Ptr(sidelax_build_rfid_zpl(ToUtf8Z(cfgJson), ToUtf8Z(rawPayload ?? "")));
            var resp = Serializer.Deserialize<Dictionary<string, object>>(respJson);
            if (resp != null && resp.ContainsKey("error"))
            {
                throw new InvalidOperationException(Convert.ToString(resp["error"]));
            }
            if (resp != null && resp.ContainsKey("ok"))
            {
                return Convert.ToString(resp["ok"]) ?? "";
            }
            return "";
        }

        public static string BuildZplFromBitmap(int widthDots, int heightDots, int offsetYDots, int copies, Bitmap bmp, string rfidZpl)
        {
            if (bmp == null)
            {
                IntPtr pEmpty = sidelax_build_zpl_from_bgra(widthDots, heightDots, offsetYDots, copies, IntPtr.Zero, 0, 0, 0, 0, ToUtf8Z(rfidZpl ?? ""));
                return ConsumeUtf8Ptr(pEmpty);
            }
            var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = Math.Abs(data.Stride);
                int totalLen = stride * bmp.Height;
                IntPtr ptr = sidelax_build_zpl_from_bgra(widthDots, heightDots, offsetYDots, copies, data.Scan0, totalLen, bmp.Width, bmp.Height, stride, ToUtf8Z(rfidZpl ?? ""));
                return ConsumeUtf8Ptr(ptr);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }
    }
}
