using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using XiangqiLinker.Engine;
using XiangqiLinker.Platform;

namespace XiangqiLinker.Examples
{
    public class Example
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;

            public int Width => Right - Left;
            public int Height => Bottom - Top;
        }


        [DllImport("user32.dll")]
        static extern bool GetWindowRect(
            IntPtr hwnd,
            out RECT rect);

       

        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        public static Bitmap CaptureWindow(IntPtr hwnd)
        {
            GetWindowRect(hwnd, out RECT rect);

            int width = rect.Right - rect.Left;
            int height = rect.Bottom - rect.Top;

            Bitmap bmp =
                new Bitmap(width, height);

            using Graphics g =
                Graphics.FromImage(bmp);

            g.CopyFromScreen(
                rect.Left,
                rect.Top,
                0,
                0,
                new Size(width, height));

            return bmp;
        }

        private static void PrintUsage()
        {
            Console.WriteLine("用法: dotnet run -- [引擎路径] [--back] [--auto] [--advisor] [--hwnd <句柄>]");
            Console.WriteLine("  --back       使用后台截图模式 (PrintWindow)");
            Console.WriteLine("  --auto       自动对弈模式（引擎只走己方，含自动点击）");
            Console.WriteLine("  --advisor    顾问模式：只识别棋盘并打印引擎建议，不自动点击");
            Console.WriteLine("  --hwnd       直接指定窗口句柄（跳过交互选择）");
            Console.WriteLine("  引擎路径     可选，默认 pikafish-bmi2.exe");
        }

        private static bool TryRunProgram(string enginePath, bool backMode, bool autoPlay, bool advisorMode, IntPtr hwnd)
        {
            Console.WriteLine($"引擎路径: {enginePath}");
            if (backMode)
                Console.WriteLine("模式: 后台截图 (LinkBackMode = true)");
            if (advisorMode)
                Console.WriteLine("模式: 顾问 (AdvisorMode = true, 仅打印建议)");
            Console.WriteLine("正在启动引擎...");

            EngineIntegration engine = null;
            try
            {
                engine = new EngineIntegration(enginePath);

                var config = XiangqiLinker.Core.LinkerConfig.Load("config.json");
                if (backMode)
                {
                    config.LinkBackMode = true;
                    Console.WriteLine("已启用后台截图模式");
                }
                if (autoPlay)
                {
                    config.AutoPlay = true;
                    Console.WriteLine("已启用自动对弈模式（引擎走双方）");
                }
                if (advisorMode)
                {
                    config.AdvisorMode = true;
                    config.AutoPlay = false;
                    Console.WriteLine("已启用顾问模式（仅打印引擎建议）");
                }
                WindowsGraphLinker linker = new WindowsGraphLinker(engine, config);

                if (hwnd != IntPtr.Zero)
                {
                    linker.SetTargetWindowHandle(hwnd);
                    Console.WriteLine($"已指定窗口句柄: {hwnd}");
                }

                Console.WriteLine("\n启动链接器...");
                linker.Start();

                Console.WriteLine("链接器运行中...按 Ctrl+C 停止");
                using (var exitEvent = new ManualResetEvent(false))
                {
                    Console.CancelKeyPress += (sender, e) =>
                    {
                        e.Cancel = true;
                        exitEvent.Set();
                    };
                    exitEvent.WaitOne();
                }

                linker.Stop();
                Console.WriteLine("链接器已停止");
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\n错误: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
                return false;
            }
            finally
            {
                engine?.Dispose();
            }
        }

        public static void Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.Title = "象棋链接器";
            Console.WriteLine("象棋链接器 - C# 实现");
            Console.WriteLine("================================");

            SetProcessDPIAware();

            string enginePath = @"pikafish-bmi2.exe";
            bool backMode = false, autoPlay = false, advisorMode = false;
            IntPtr hwnd = IntPtr.Zero;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--back")
                    backMode = true;
                else if (args[i] == "--auto")
                    autoPlay = true;
                else if (args[i] == "--advisor")
                    advisorMode = true;
                else if (args[i] == "--hwnd" && i + 1 < args.Length)
                    hwnd = new IntPtr(long.Parse(args[++i]));
                else if (args[i] == "--help" || args[i] == "-h")
                {
                    PrintUsage();
                    return;
                }
                else if (!args[i].StartsWith("-"))
                    enginePath = args[i];
            }

            do
            {
                TryRunProgram(enginePath, backMode, autoPlay, advisorMode, hwnd);

                Console.Write("\n程序已停止。按 R 重新运行 / Q 退出 (Q): ");
                Console.Out.Flush();
                var exitKey = Console.ReadKey(intercept: true);
                Console.WriteLine();
                if (exitKey.Key != ConsoleKey.R)
                    break;
            } while (true);

            Console.WriteLine("程序结束");
        }
    }
}
