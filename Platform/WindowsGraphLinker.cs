using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using XiangqiLinker.Core;
using XiangqiLinker.Linker;

namespace XiangqiLinker.Platform
{
    /// <summary>
    /// Windows平台图形链接器
    /// </summary>
    public class WindowsGraphLinker : AbstractGraphLinker
    {
        #region DLL导入

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, int nFlags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetDpiForWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetDpiForSystem();

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int cx, int cy);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool BitBlt(IntPtr hdcDest, int xDest, int yDest, int cx, int cy, IntPtr hdcSrc, int xSrc, int ySrc, uint rop);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool GetDIBits(IntPtr hdc, IntPtr hbmp, uint uStartScan, uint cScanLines, IntPtr lpvBits, ref BITMAPINFO lpbmi, uint usage);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr PostMessage(IntPtr hWnd, int Msg, int wParam, int lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetCursorPos(out Point lpPoint);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        private const int SW_RESTORE = 9;

        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_SHOWWINDOW = 0x0040;

        #endregion

        #region 结构体定义

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;

            public Rectangle ToRectangle()
            {
                return new Rectangle(Left, Top, Right - Left, Bottom - Top);
            }
        }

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
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public uint[] bmiColors;
        }

        #endregion

        #region 常量定义

        private const int SRCCOPY = 0xCC0020;
        private const int WM_MOUSEMOVE = 0x0200;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_LBUTTONUP = 0x0202;
        private const int PRINTWINDOW_CLIENTONLY = 0x1;
        private const int PRINTWINDOW_ENTIRE = 0x2;
        private const uint DIB_RGB_COLORS = 0;
        private const uint BI_RGB = 0;

        #endregion

        #region 字段

        private IntPtr _hwnd;

        /// <summary>
        /// 设置目标窗口句柄（跳过交互选择）
        /// </summary>
        public void SetTargetWindowHandle(IntPtr hwnd)
        {
            _hwnd = hwnd;
        }
        private double _screenScalingFactor;
        private bool _needScaling;
        private int _systemDpi;
        private int _windowDpi;
        private double _windowScalingFactor;

        #endregion

        #region 构造函数

        public WindowsGraphLinker(ILinkerCallback callback, string configPath = null)
            : base(callback, configPath)
        {
            _screenScalingFactor = GetScreenScalingFactor();
            _systemDpi = GetDpiForSystem();
        }

        public WindowsGraphLinker(ILinkerCallback callback, LinkerConfig config)
            : base(callback, config)
        {
            _screenScalingFactor = GetScreenScalingFactor();
            _systemDpi = GetDpiForSystem();
        }

        #endregion

        #region 公共方法

        /// <summary>
        /// 获取目标窗口ID
        /// </summary>
        public override void GetTargetWindowId()
        {
            try
            {
                if (_hwnd != IntPtr.Zero)
                {
                    var sb = new System.Text.StringBuilder(256);
                    GetWindowText(_hwnd, sb, sb.Capacity);
                    Console.WriteLine($"使用预设窗口: [{sb.ToString()}] (句柄: {_hwnd})");
                }
                else
                {
                    while (true)
                    {
                        Console.Write("请点击象棋窗口使其处于前台，即将自动检测（");
                        for (int i = 5; i > 0; i--)
                        {
                            Console.Write($"{i}...");
                            System.Threading.Thread.Sleep(1000);
                        }
                        Console.WriteLine("检测中!");

                        _hwnd = GetForegroundWindow();

                        if (_hwnd != IntPtr.Zero)
                        {
                            var sb = new System.Text.StringBuilder(256);
                            GetWindowText(_hwnd, sb, sb.Capacity);
                            string title = sb.ToString();
                            Console.WriteLine($"检测到窗口: [{title}] (句柄: {_hwnd})");
                            Console.Write("是这个窗口吗？(Y/n): ");
                            string confirm = Console.ReadLine()?.Trim().ToLower();
                            if (confirm == "" || confirm == "y" || confirm == "yes")
                                break;
                        }
                        else
                        {
                            Console.WriteLine("未检测到窗口，重试...");
                        }
                    }
                }

                _windowDpi = GetDpiForWindow(_hwnd);
                _needScaling = NeedScaling(_hwnd);
                _windowScalingFactor = _windowDpi / 96.0;

                // 调整窗口位置和高度确保棋盘完整可见
                GetWindowRect(_hwnd, out RECT wr);
                int curW = wr.Right - wr.Left;
                int curH = wr.Bottom - wr.Top;
                // 移到屏幕内（防止负坐标导致CopyFromScreen异常）
                int newX = Math.Max(0, wr.Left);
                int newY = Math.Max(0, wr.Top);
                // SetWindowPos 设置的是外框高度，因含标题栏需额外增加
                GetClientRect(_hwnd, out RECT cr);
                int nonClientH = curH - (cr.Bottom - cr.Top);
                int needClientH = 1000;
                int needOuterH = Math.Max(curH, needClientH + nonClientH);
                if (newX != wr.Left || newY != wr.Top || curH < needOuterH)
                {
                    Console.WriteLine($"调整窗口: ({wr.Left},{wr.Top})→({newX},{newY}), 高度{curH}→{needOuterH}px (非客户区={nonClientH}px)");
                    SetWindowPos(_hwnd, IntPtr.Zero, newX, newY,
                                 curW, needOuterH, SWP_NOZORDER | SWP_SHOWWINDOW);
                    System.Threading.Thread.Sleep(1000);
                }

                Console.WriteLine("\n正在扫描棋盘...（程序会自动识别棋盘区域并开始对弈）");

                Scan();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"获取窗口ID失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 获取目标窗口位置
        /// </summary>
        public override Rectangle GetTargetWindowPosition()
        {
            try
            {
                // 将象棋窗口置于前台以确保 CopyFromScreen 能捕获到
                ShowWindow(_hwnd, SW_RESTORE);
                bool fgResult = SetForegroundWindow(_hwnd);
                System.Threading.Thread.Sleep(200);
                if (!fgResult)
                {
                    // SetForegroundWindow可能被Windows限制，尝试附加线程
                    uint currentThreadId = GetCurrentThreadId();
                    uint targetThreadId = GetWindowThreadProcessId(_hwnd, out _);
                    AttachThreadInput(currentThreadId, targetThreadId, true);
                    SetForegroundWindow(_hwnd);
                    AttachThreadInput(currentThreadId, targetThreadId, false);
                    System.Threading.Thread.Sleep(200);
                }

                GetWindowRect(_hwnd, out RECT rect);
                Rectangle rectangle = rect.ToRectangle();

                return rectangle;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"获取窗口位置失败: {ex.Message}");
                return Rectangle.Empty;
            }
        }

        /// <summary>
        /// 后台截图
        /// </summary>
        public override Bitmap ScreenshotByBack(Rectangle? windowPos)
        {
            return Capture(_hwnd, windowPos);
        }

        /// <summary>
        /// 后台点击
        /// </summary>
        public override void MouseClickByBack(Point p1, Point p2)
        {
            try
            {
                Point clickP1 = p1;
                Point clickP2 = p2;

                // 应用窗口缩放因子
                if (_needScaling)
                {
                    clickP1.X = (int)(clickP1.X * _windowScalingFactor);
                    clickP1.Y = (int)(clickP1.Y * _windowScalingFactor);
                    clickP2.X = (int)(clickP2.X * _windowScalingFactor);
                    clickP2.Y = (int)(clickP2.Y * _windowScalingFactor);
                }

                Console.WriteLine($"后台点击: ({clickP1.X},{clickP1.Y}) -> ({clickP2.X},{clickP2.Y})");

                LeftClick(clickP1.X, clickP1.Y);
                Sleep(_config.MouseMoveDelay);
                LeftClick(clickP2.X, clickP2.Y);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"后台点击失败: {ex.Message}");
            }
        }

        #endregion

        #region 私有方法

        /// <summary>
        /// 获取屏幕缩放因子（96 DPI为标准）
        /// </summary>
        private double GetScreenScalingFactor()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    return g.DpiX / 96.0;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"获取屏幕缩放因子失败: {ex.Message}");
                return 1.0;
            }
        }

        /// <summary>
        /// 检查是否需要缩放处理
        /// </summary>
        private bool NeedScaling(IntPtr hwnd)
        {
            try
            {
                int windowDpi = GetDpiForWindow(hwnd);
                int systemDpi = GetDpiForSystem();

                // 如果窗口DPI和系统DPI不同，需要进行缩放处理
                return windowDpi != systemDpi;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"检查缩放需求失败: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 左键点击
        /// </summary>
        private void LeftClick(int x, int y)
        {
            try
            {
                PostMessage(_hwnd, WM_MOUSEMOVE, 1, MakeLParam(x, y));
                Sleep(10);
                PostMessage(_hwnd, WM_LBUTTONDOWN, 1, MakeLParam(x, y));
                Sleep(_config.MouseClickDelay);
                PostMessage(_hwnd, WM_LBUTTONUP, 0, MakeLParam(x, y));

                Console.WriteLine($"已发送点击命令: ({x}, {y})");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"发送点击命令失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 创建LPARAM
        /// </summary>
        private int MakeLParam(int loWord, int hiWord)
        {
            return (hiWord << 16) | (loWord & 0xFFFF);
        }

        /// <summary>
        /// 截图 - 使用PrintWindow方法（更可靠）
        /// </summary>
        private Bitmap Capture(IntPtr hWnd, Rectangle? rect)
        {
            IntPtr hdcWindow = IntPtr.Zero;
            IntPtr hdcMemDC = IntPtr.Zero;
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr hOld = IntPtr.Zero;

            try
            {
                // 获取窗口设备上下文
                hdcWindow = GetDC(hWnd);
                if (hdcWindow == IntPtr.Zero)
                {
                    Console.WriteLine("获取窗口设备上下文失败");
                    return null;
                }

                // 获取窗口客户区大小
                GetClientRect(hWnd, out RECT bounds);
                int width = bounds.Right - bounds.Left;
                int height = bounds.Bottom - bounds.Top;

                // 应用窗口DPI缩放
                if (_needScaling)
                {
                    width = (int)(width / _windowScalingFactor);
                    height = (int)(height / _windowScalingFactor);
                }

                if (width <= 0 || height <= 0)
                {
                    Console.WriteLine($"无效的窗口大小: {width}x{height}");
                    return null;
                }

                // 创建兼容的内存设备上下文
                hdcMemDC = CreateCompatibleDC(hdcWindow);
                if (hdcMemDC == IntPtr.Zero)
                {
                    Console.WriteLine("创建内存设备上下文失败");
                    return null;
                }

                // 创建兼容的位图
                hBitmap = CreateCompatibleBitmap(hdcWindow, width, height);
                if (hBitmap == IntPtr.Zero)
                {
                    Console.WriteLine("创建位图失败");
                    return null;
                }

                // 将位图选入内存设备上下文
                hOld = SelectObject(hdcMemDC, hBitmap);

                // 使用PrintWindow方法截图（可以捕获DPI感知的窗口）
                int flags = PRINTWINDOW_CLIENTONLY | PRINTWINDOW_ENTIRE;
                if (!PrintWindow(hWnd, hdcMemDC, flags))
                {
                    Console.WriteLine("PrintWindow失败，尝试使用BitBlt");
                    // 回退到BitBlt方法
                    if (!BitBlt(hdcMemDC, 0, 0, width, height, hdcWindow, 0, 0, SRCCOPY))
                    {
                        Console.WriteLine("BitBlt失败");
                        return null;
                    }
                }

                // 从内存设备上下文创建Bitmap
                Bitmap image = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);

                // 获取位图数据
                System.Drawing.Imaging.BitmapData bmpData = image.LockBits(
                    new Rectangle(0, 0, width, height),
                    System.Drawing.Imaging.ImageLockMode.WriteOnly,
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb);

                try
                {
                    BITMAPINFO bmi = new BITMAPINFO();
                    bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
                    bmi.bmiHeader.biWidth = width;
                    bmi.bmiHeader.biHeight = -height; // 负数表示顶向下
                    bmi.bmiHeader.biPlanes = 1;
                    bmi.bmiHeader.biBitCount = 32;
                    bmi.bmiHeader.biCompression = BI_RGB;

                    GetDIBits(hdcMemDC, hBitmap, 0, (uint)height, bmpData.Scan0, ref bmi, DIB_RGB_COLORS);
                }
                finally
                {
                    image.UnlockBits(bmpData);
                }

                // 如果指定了裁剪区域，进行裁剪
                if (rect.HasValue)
                {
                    Rectangle cropRect = rect.Value;

                    // 验证裁剪区域
                    if (cropRect.X < 0 || cropRect.Y < 0 || cropRect.Width <= 0 || cropRect.Height <= 0)
                    {
                        Console.WriteLine($"无效的裁剪区域: {cropRect}");
                        return image;
                    }

                    // 确保裁剪区域不超出图像范围
                    int cropX = Math.Max(0, cropRect.X);
                    int cropY = Math.Max(0, cropRect.Y);
                    int cropWidth = Math.Min(width - cropX, cropRect.Width);
                    int cropHeight = Math.Min(height - cropY, cropRect.Height);

                    if (cropWidth > 0 && cropHeight > 0)
                    {
                        Bitmap croppedImage = image.Clone(
                            new Rectangle(cropX, cropY, cropWidth, cropHeight),
                            image.PixelFormat);
                        image.Dispose();
                        return croppedImage;
                    }
                }

                return image;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"截图失败: {ex.Message}\n{ex.StackTrace}");
                return null;
            }
            finally
            {
                // 释放GDI资源
                if (hOld != IntPtr.Zero)
                {
                    SelectObject(hdcMemDC, hOld);
                }
                if (hBitmap != IntPtr.Zero)
                {
                    DeleteObject(hBitmap);
                }
                if (hdcMemDC != IntPtr.Zero)
                {
                    DeleteDC(hdcMemDC);
                }
                if (hdcWindow != IntPtr.Zero)
                {
                    ReleaseDC(hWnd, hdcWindow);
                }
            }
        }

        #endregion
    }
}

