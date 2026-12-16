using System;
using System.Runtime.InteropServices;

namespace WmsNative
{
    public static class H204Native
    {
        [DllImport("usb.dll", CallingConvention = CallingConvention.StdCall)]
        public static extern IntPtr hidCreate();

        [DllImport("usb.dll", CallingConvention = CallingConvention.StdCall)]
        public static extern void hidClose(IntPtr handle);

        [DllImport("usb.dll", CallingConvention = CallingConvention.StdCall)]
        public static extern int hidEnumerate(IntPtr handle);

        [DllImport("usb.dll", CallingConvention = CallingConvention.StdCall)]
        public static extern int hidReadData(IntPtr handle, byte[] buffer, int length);

        [DllImport("usb.dll", CallingConvention = CallingConvention.StdCall)]
        public static extern int hidWriteData(IntPtr handle, byte[] buffer, int length);
    }
}