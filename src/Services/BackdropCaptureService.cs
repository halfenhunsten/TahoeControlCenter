using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TahoeControlCenter.Services;

public sealed class BackdropCaptureService : IDisposable
{
    private const uint SRCCOPY = 0x00CC0020;
    private const uint DIB_RGB_COLORS = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BitBlt(IntPtr hdc, int x, int y, int cx, int cy, IntPtr hdcSrc, int x1, int y1, uint rop);

    private int _srcWidth;
    private int _srcHeight;
    private int _outWidth;
    private int _outHeight;
    private IntPtr _memDc;
    private IntPtr _hBitmap;
    private IntPtr _oldObj;
    private IntPtr _bitsPtr;
    private byte[]? _workBuf;
    private byte[]? _tempBuf;
    private WriteableBitmap? _outputBitmap;

    public WriteableBitmap? CaptureBlurred(int screenX, int screenY, int screenW, int screenH, int blurRadius = 10)
    {
        if (screenW <= 4 || screenH <= 4)
            return null;

        int outW = Math.Max(16, screenW / 2);
        int outH = Math.Max(16, screenH / 2);

        EnsureBuffers(screenW, screenH, outW, outH);

        IntPtr screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero)
            return null;

        bool bltOk;
        try
        {
            bltOk = BitBlt(_memDc, 0, 0, screenW, screenH, screenDc, screenX, screenY, SRCCOPY);
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screenDc);
        }

        if (!bltOk || _bitsPtr == IntPtr.Zero || _workBuf == null || _tempBuf == null || _outputBitmap == null)
            return null;

        // 2x box downsample directly from full-res DIB into _workBuf
        Downsample2x(_bitsPtr, screenW, screenH, _workBuf, outW, outH);

        // 3 separable box blur passes approximate a true smooth Gaussian blur
        BoxBlur3Passes(_workBuf, _tempBuf, outW, outH, blurRadius);

        int byteCount = outW * outH * 4;
        _outputBitmap.Lock();
        try
        {
            Marshal.Copy(_workBuf, 0, _outputBitmap.BackBuffer, byteCount);
            _outputBitmap.AddDirtyRect(new Int32Rect(0, 0, outW, outH));
        }
        finally
        {
            _outputBitmap.Unlock();
        }

        return _outputBitmap;
    }

    private static unsafe void Downsample2x(IntPtr srcPtr, int srcW, int srcH, byte[] dst, int dstW, int dstH)
    {
        byte* src = (byte*)srcPtr.ToPointer();
        int srcStride = srcW * 4;
        fixed (byte* pDst = dst)
        {
            for (int y = 0; y < dstH; y++)
            {
                int sy0 = Math.Min(srcH - 1, y * 2);
                int sy1 = Math.Min(srcH - 1, y * 2 + 1);
                byte* row0 = src + sy0 * srcStride;
                byte* row1 = src + sy1 * srcStride;
                int dstRow = y * dstW * 4;

                for (int x = 0; x < dstW; x++)
                {
                    int sx0 = Math.Min(srcW - 1, x * 2) * 4;
                    int sx1 = Math.Min(srcW - 1, x * 2 + 1) * 4;

                    int b = row0[sx0] + row0[sx1] + row1[sx0] + row1[sx1];
                    int g = row0[sx0 + 1] + row0[sx1 + 1] + row1[sx0 + 1] + row1[sx1 + 1];
                    int r = row0[sx0 + 2] + row0[sx1 + 2] + row1[sx0 + 2] + row1[sx1 + 2];

                    int di = dstRow + x * 4;
                    pDst[di] = (byte)(b >> 2);
                    pDst[di + 1] = (byte)(g >> 2);
                    pDst[di + 2] = (byte)(r >> 2);
                    pDst[di + 3] = 255;
                }
            }
        }
    }

    private void EnsureBuffers(int srcW, int srcH, int outW, int outH)
    {
        if (_srcWidth == srcW && _srcHeight == srcH && _outWidth == outW && _outHeight == outH &&
            _memDc != IntPtr.Zero && _outputBitmap != null)
            return;

        ReleaseNative();

        _srcWidth = srcW;
        _srcHeight = srcH;
        _outWidth = outW;
        _outHeight = outH;
        _workBuf = new byte[outW * outH * 4];
        _tempBuf = new byte[outW * outH * 4];
        _outputBitmap = new WriteableBitmap(outW, outH, 96, 96, PixelFormats.Bgr32, null);

        IntPtr screenDc = GetDC(IntPtr.Zero);
        try
        {
            _memDc = CreateCompatibleDC(screenDc);
            var bmi = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = srcW,
                    biHeight = -srcH, // top-down DIB
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0
                }
            };
            _hBitmap = CreateDIBSection(_memDc, ref bmi, DIB_RGB_COLORS, out _bitsPtr, IntPtr.Zero, 0);
            _oldObj = SelectObject(_memDc, _hBitmap);
        }
        finally
        {
            if (screenDc != IntPtr.Zero)
                ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private static unsafe void BoxBlur3Passes(byte[] src, byte[] tmp, int w, int h, int radius)
    {
        if (radius < 1) return;
        fixed (byte* pSrc = src)
        fixed (byte* pTmp = tmp)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                BoxBlurHorizontal(pSrc, pTmp, w, h, radius);
                BoxBlurVertical(pTmp, pSrc, w, h, radius);
            }
        }
    }

    private static unsafe void BoxBlurHorizontal(byte* src, byte* dst, int w, int h, int r)
    {
        int window = r * 2 + 1;
        for (int y = 0; y < h; y++)
        {
            int row = y * w * 4;
            int sumB = 0, sumG = 0, sumR = 0;

            for (int i = -r; i <= r; i++)
            {
                int sx = Math.Clamp(i, 0, w - 1);
                int idx = row + sx * 4;
                sumB += src[idx];
                sumG += src[idx + 1];
                sumR += src[idx + 2];
            }

            for (int x = 0; x < w; x++)
            {
                int dstIdx = row + x * 4;
                dst[dstIdx] = (byte)(sumB / window);
                dst[dstIdx + 1] = (byte)(sumG / window);
                dst[dstIdx + 2] = (byte)(sumR / window);
                dst[dstIdx + 3] = 255;

                int addX = Math.Min(w - 1, x + r + 1);
                int subX = Math.Max(0, x - r);
                int addIdx = row + addX * 4;
                int subIdx = row + subX * 4;
                sumB += src[addIdx] - src[subIdx];
                sumG += src[addIdx + 1] - src[subIdx + 1];
                sumR += src[addIdx + 2] - src[subIdx + 2];
            }
        }
    }

    private static unsafe void BoxBlurVertical(byte* src, byte* dst, int w, int h, int r)
    {
        int window = r * 2 + 1;
        int stride = w * 4;
        for (int x = 0; x < w; x++)
        {
            int col = x * 4;
            int sumB = 0, sumG = 0, sumR = 0;

            for (int i = -r; i <= r; i++)
            {
                int sy = Math.Clamp(i, 0, h - 1);
                int idx = sy * stride + col;
                sumB += src[idx];
                sumG += src[idx + 1];
                sumR += src[idx + 2];
            }

            for (int y = 0; y < h; y++)
            {
                int dstIdx = y * stride + col;
                dst[dstIdx] = (byte)(sumB / window);
                dst[dstIdx + 1] = (byte)(sumG / window);
                dst[dstIdx + 2] = (byte)(sumR / window);
                dst[dstIdx + 3] = 255;

                int addY = Math.Min(h - 1, y + r + 1);
                int subY = Math.Max(0, y - r);
                int addIdx = addY * stride + col;
                int subIdx = subY * stride + col;
                sumB += src[addIdx] - src[subIdx];
                sumG += src[addIdx + 1] - src[subIdx + 1];
                sumR += src[addIdx + 2] - src[subIdx + 2];
            }
        }
    }

    private void ReleaseNative()
    {
        if (_memDc != IntPtr.Zero)
        {
            if (_oldObj != IntPtr.Zero)
                SelectObject(_memDc, _oldObj);
            if (_hBitmap != IntPtr.Zero)
                DeleteObject(_hBitmap);
            DeleteDC(_memDc);
        }
        _memDc = IntPtr.Zero;
        _hBitmap = IntPtr.Zero;
        _oldObj = IntPtr.Zero;
        _bitsPtr = IntPtr.Zero;
    }

    public void Dispose()
    {
        ReleaseNative();
    }
}
