using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using XiangqiLinker.AI;
using XiangqiLinker.Core;
using XiangqiLinker.Utils;
using static XiangqiLinker.Core.GraphLinker;

namespace XiangqiLinker.Linker
{
    /// <summary>
    /// 抽象图形链接器 - 实现核心连接和扫描逻辑
    /// </summary>
    public abstract class AbstractGraphLinker : IGraphLinker
    {
        #region DLL导入

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetCursorPos(out Point lpPoint);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, IntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        private static extern IntPtr GetMessageExtraInfo();

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public MOUSEINPUT mi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private const uint INPUT_MOUSE = 0;
        protected const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        protected const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_MOVE = 0x0001;
        private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;
        private const int SM_CXSCREEN = 0;
        private const int SM_CYSCREEN = 1;



        #endregion

        #region 嵌套类 - 棋盘动作

        /// <summary>
        /// 棋盘动作内部类
        /// </summary>
        protected class Action
        {
            /// <summary>
            /// 动作标志
            /// 1: 对方已走棋，需要同步到引擎
            /// 2: 引擎已走棋，需要同步到目标平台
            /// 3: 识别到新棋局
            /// 4: 可能识别到新棋局
            /// </summary>
            public int Flag { get; set; }

            public int X1 { get; set; }
            public int Y1 { get; set; }
            public int X2 { get; set; }
            public int Y2 { get; set; }

            public Action(int flag)
            {
                Flag = flag;
            }

            public Action(int flag, int x1, int y1, int x2, int y2)
            {
                Flag = flag;
                X1 = x1;
                Y1 = y1;
                X2 = x2;
                Y2 = y2;
            }

            public override string ToString()
            {
                return $"Action{{ Flag={Flag}, X1={X1}, Y1={Y1}, X2={X2}, Y2={Y2} }}";
            }
        }

        #endregion

        #region 字段

        /// <summary>
        /// 扫描线程
        /// </summary>
        protected Thread _scanThread;

        /// <summary>
        /// 取消令牌
        /// </summary>
        protected CancellationTokenSource _cancellationTokenSource;

        /// <summary>
        /// 棋盘区域
        /// </summary>
        protected Rectangle? _boardPos;

        /// <summary>
        /// 识别棋盘 - 当前帧
        /// </summary>
        protected char[][] _board2;

        /// <summary>
        /// 识别棋盘 - 上一帧
        /// </summary>
        protected char[][] _board1;

        /// <summary>
        /// AI识别模型
        /// </summary>
        protected IAIModel _aiModel;

        /// <summary>
        /// 链接器回调
        /// </summary>
        protected ILinkerCallback _callback;

        /// <summary>
        /// 扫描计数器 - 用于检测连续识别新棋局的次数
        /// </summary>
        protected int _count;

        /// <summary>
        /// 暂停标志
        /// </summary>
        protected volatile bool _pause;

        /// <summary>
        /// 连续扫描失败次数（用于退避）
        /// </summary>
        protected int _scanFailCount;

        /// <summary>
        /// 链接器配置
        /// </summary>
        protected LinkerConfig _config;

        /// <summary>
        /// 引擎是否走红方（false = 走黑方）
        /// </summary>
        private bool _enginePlaysRed;

        /// <summary>
        /// 棋盘上当前轮到谁走棋（true=红走, false=黑走）
        /// </summary>
        private bool _boardRedToMove;

        /// <summary>
        /// 引擎走棋历史记录（用于检测重复走法/长将）
        /// </summary>
        private List<(int x1, int y1, int x2, int y2)> _engineMoveHistory = new List<(int, int, int, int)>();




        #endregion

        #region 构造函数

        protected AbstractGraphLinker(ILinkerCallback callback, string configPath = null)
            : this(callback, LinkerConfig.Load(configPath))
        {
        }

        protected AbstractGraphLinker(ILinkerCallback callback, LinkerConfig config)
        {
            _callback = callback ?? throw new ArgumentNullException(nameof(callback));
            _aiModel = new Yolo11Model("model/yolov11.onnx");
            _count = 0;
            _pause = false;
            _cancellationTokenSource = new CancellationTokenSource();
            _config = config;

            // 初始化棋盘数组
            _board1 = new char[10][];
            _board2 = new char[10][];
            for (int i = 0; i < 10; i++)
            {
                _board1[i] = new char[9];
                _board2[i] = new char[9];
            }

        }

        #endregion

        #region 公共方法

        /// <summary>
        /// 启动链接器
        /// </summary>
        public virtual void Start()
        {
            GetTargetWindowId();
        }

        /// <summary>
        /// 停止链接器
        /// </summary>
        public virtual void Stop()
        {
            if (_scanThread != null && _scanThread.IsAlive)
            {
                _cancellationTokenSource?.Cancel();
                _scanThread.Join(5000);
            }
        }

        /// <summary>
        /// 获取目标窗口ID - 由派生类实现
        /// </summary>
        public abstract void GetTargetWindowId();

        /// <summary>
        /// 获取目标窗口位置 - 由派生类实现
        /// </summary>
        public abstract Rectangle GetTargetWindowPosition();

        /// <summary>
        /// 后台截图 - 由派生类实现
        /// </summary>
        public abstract Bitmap ScreenshotByBack(Rectangle? windowPos);

        /// <summary>
        /// 前台截图 — 使用CopyFromScreen直接截取窗口区域
        /// </summary>
        public virtual Bitmap ScreenshotByFront(Rectangle windowPos)
        {
            if (windowPos.Width <= 0 || windowPos.Height <= 0)
                return null;

            try
            {
                Bitmap bmp = new Bitmap(windowPos.Width, windowPos.Height);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(windowPos.X, windowPos.Y, 0, 0,
                        new System.Drawing.Size(windowPos.Width, windowPos.Height));
                }
                return bmp;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"前台截图失败: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 前台点击
        /// </summary>
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        private void ClickAtScreenPoint(int screenX, int screenY)
        {
            // 先把光标移动到目标屏幕坐标（绝对定位）
            int screenWidth = GetSystemMetrics(SM_CXSCREEN);
            int screenHeight = GetSystemMetrics(SM_CYSCREEN);
            int absX = (int)((long)screenX * 65535 / Math.Max(1, screenWidth - 1));
            int absY = (int)((long)screenY * 65535 / Math.Max(1, screenHeight - 1));

            var moveInput = new INPUT
            {
                type = INPUT_MOUSE,
                mi = new MOUSEINPUT
                {
                    dx = absX,
                    dy = absY,
                    mouseData = 0,
                    dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero
                }
            };
            SendInput(1, new[] { moveInput }, Marshal.SizeOf<INPUT>());
            SetCursorPos(screenX, screenY);
            Sleep(80);

            // 按下左键
            var downInput = new INPUT
            {
                type = INPUT_MOUSE,
                mi = new MOUSEINPUT
                {
                    dx = 0,
                    dy = 0,
                    mouseData = 0,
                    dwFlags = MOUSEEVENTF_LEFTDOWN,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero
                }
            };
            SendInput(1, new[] { downInput }, Marshal.SizeOf<INPUT>());
            Sleep(120);

            // 释放左键
            var upInput = new INPUT
            {
                type = INPUT_MOUSE,
                mi = new MOUSEINPUT
                {
                    dx = 0,
                    dy = 0,
                    mouseData = 0,
                    dwFlags = MOUSEEVENTF_LEFTUP,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero
                }
            };
            SendInput(1, new[] { upInput }, Marshal.SizeOf<INPUT>());
        }

        public virtual void MouseClickByFront(Rectangle windowPos, Point p1, Point p2)
        {
            try
            {
                // 确保本进程为 DPI 感知，避免系统对鼠标坐标做二次缩放
                try { SetProcessDPIAware(); } catch { }

                int clickX1 = windowPos.X + p1.X;
                int clickY1 = windowPos.Y + p1.Y;
                int clickX2 = windowPos.X + p2.X;
                int clickY2 = windowPos.Y + p2.Y;

                // 预热：先把鼠标移到窗口中心空位并点一下，确保浏览器获得焦点、
                // 准备好接收后续输入（Edge 首次合成输入常有较长延迟）。
                int warmX = windowPos.X + windowPos.Width / 2;
                int warmY = windowPos.Y + 40;
                ClickAtScreenPoint(warmX, warmY);
                Sleep(250);

                // 第一次点击：选择棋子
                ClickAtScreenPoint(clickX1, clickY1);
                Sleep(400);

                // 第二次点击：移动到目标位置
                ClickAtScreenPoint(clickX2, clickY2);
                Sleep(200);

                Console.Out.Flush();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"前台点击失败: {ex.Message}");
                Console.Out.Flush();
            }
        }

        /// <summary>
        /// 后台点击 - 由派生类实现
        /// </summary>
        public abstract void MouseClickByBack(Point p1, Point p2);

        /// <summary>
        /// 暂停链接器
        /// </summary>
        public void Pause()
        {
            _pause = true;
        }

        /// <summary>
        /// 恢复链接器
        /// </summary>
        public void Resume()
        {
            _pause = false;
        }

        #endregion

        #region 保护方法

        /// <summary>
        /// 开始扫描
        /// </summary>
        protected void Scan()
        {
            _cancellationTokenSource = new CancellationTokenSource();
            _scanThread = new Thread(() => ScanLoop())
            {
                Name = "ChessLinkerScanThread",
                IsBackground = true
            };
            _scanThread.Start();
        }

        /// <summary>
        /// 自动点击走棋
        /// </summary>
        public void AutoClick(int x1, int y1, int x2, int y2)
        {
            try
            {
                Point p1 = GetPosition(x1, y1);
                Point p2 = GetPosition(x2, y2);

                if (_config.LinkBackMode)
                {
                    MouseClickByBack(p1, p2);
                }
                else
                {
                    Rectangle windowPos = GetTargetWindowPosition();
                    MouseClickByFront(windowPos, p1, p2);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"自动点击失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 睡眠
        /// </summary>
        protected void Sleep(int milliseconds)
        {
            try
            {
                Thread.Sleep(milliseconds);
            }
            catch (ThreadInterruptedException ex)
            {
                Console.WriteLine($"线程睡眠被中断: {ex.Message}");
                Thread.CurrentThread.Interrupt();
            }
        }

        #endregion

        #region 私有方法 - 扫描循环

        /// <summary>
        /// 扫描循环
        /// </summary>
        private void ScanLoop()
        {
            while (!_cancellationTokenSource.Token.IsCancellationRequested)
            {
                try
                {
                    while (!_cancellationTokenSource.Token.IsCancellationRequested)
                    {
                        // 检查用户按键：Q=退出
                        if (Console.KeyAvailable)
                        {
                            var key = Console.ReadKey(intercept: true);
                            if (key.Key == ConsoleKey.Q)
                            {
                                Console.WriteLine("\n[用户] 请求退出");
                                Environment.Exit(0);
                            }
                        }

                        // 查找棋盘位置
                        if (!FindBoardPosition())
                        {
                            Console.WriteLine("正在寻找棋盘区域...（请确保象棋窗口在前台且棋盘可见）");
                            Sleep(3000);
                            continue;
                        }

                        // 初始化棋盘
                        Console.WriteLine("已找到棋盘区域，正在识别棋子...");
                        if (!InitChessBoard())
                        {
                            Console.WriteLine("棋盘初始化失败，重新寻找...");
                            Sleep(1000);
                            continue;
                        }

                        Console.WriteLine("棋盘初始化完成");
                        PrintBoard(_board2, "识别到的棋盘 (红在下/大写，黑在上/小写)");

                        // 顾问模式：让引擎先思考，生成建议
                        if (_config.AdvisorMode)
                        {
                            Console.WriteLine("顾问模式：引擎分析当前局面，仅打印建议，不自动走棋");
                            _callback.StartEngineThinking();
                        }

                        // 自动对弈模式（只走己方）：仅当轮到引擎走棋时才开局思考
                        if (_config.AutoPlay)
                        {
                            bool isEngineTurn = _enginePlaysRed == _boardRedToMove;
                            if (isEngineTurn)
                            {
                                Console.WriteLine("自动对弈模式：轮到引擎走棋，思考中...");
                                _callback.StartEngineThinking();
                            }
                            else
                            {
                                Console.WriteLine("自动对弈模式：轮到对方走棋，等待对方落子...");
                            }
                        }

                        // 主扫描循环
                        while (!_cancellationTokenSource.Token.IsCancellationRequested)
                        {
                        Sleep(_config.LinkScanTime);

                        // 检查用户按键：R=重新扫描，Q=退出
                        if (Console.KeyAvailable)
                        {
                            var key = Console.ReadKey(intercept: true);
                            if (key.Key == ConsoleKey.R)
                            {
                                Console.WriteLine("\n[用户] 请求重启扫描循环");
                                goto EndInnerLoop;
                            }
                             if (key.Key == ConsoleKey.Q)
                            {
                                Console.WriteLine("\n[用户] 请求退出");
                                Environment.Exit(0);
                            }
                        }

                        // 顾问模式：在处理其他逻辑之前，先检查是否有引擎建议待显示
                        if (_config.AdvisorMode && !_callback.IsThinking())
                        {
                            string rawMoveBeforeTake = _callback.PeekLastSuggestedMove();
                            var pending = _callback.TakePendingEngineMove();
                            if (pending.HasValue)
                            {
                                var (px1, py1, px2, py2) = pending.Value;
                                ShowAdvisorSuggestion(px1, py1, px2, py2, rawMoveBeforeTake ?? "?");
                                _count = 0;
                                continue;
                            }
                        }

                        // 检查引擎状态
                        if (!_callback.IsThinking() && !_pause)
                        {
                            // 查找当前棋盘
                            if (!FindChessBoard(_board2))
                            {
                                _scanFailCount++;
                                int delay = Math.Min(_scanFailCount * 500, 5000);
                                Sleep(delay);
                                continue;
                            }
                            _scanFailCount = 0;

                            // 检查是否需要反转
                            bool isReverse;
                            try
                            {
                                isReverse = Reverse(_board2);
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"反转棋盘失败: {ex.Message}");
                                continue;
                            }

                            // 检查棋盘是否相同
                            if (IsSame(_board2, _callback.GetEngineBoard()))
                            {
                                continue;
                            }

                            // 自动对弈 / 顾问模式：优先使用引擎已报告的 bestmove，
                            // 跳过 CompareBoard（避免因网站未走棋导致的差异计算失败）。
                            Action action = null;
                            if (_config.AutoPlay)
                            {
                                var pending = _callback.TakePendingEngineMove();
                                if (pending.HasValue)
                                {
                                    var (px1, py1, px2, py2) = pending.Value;
                                    action = new Action(2, px1, py1, px2, py2);
                                }
                            }

                            // 对比棋盘，生成动作
                            if (action == null)
                            {
                                action = CompareBoard(_board2, _callback.GetEngineBoard(), isReverse, _callback.IsWatchMode());
                            }

                            // 单差异吃子兜底：CompareBoard 的成对算法对吃子场景会漏判，
                            // 借助上一帧 _board1 推断来源格。
                            if (action == null && _board1 != null)
                            {
                                action = TryDetectCapture(_board2, _callback.GetEngineBoard(),
                                    _board1, isReverse);
                                if (action != null)
                                {
                                }
                            }

                            // 如果启用动画检测并需要确认，进行动画检测
                            if (_config.LinkAnimation && NeedConfirm(_board2, _callback.GetEngineBoard(), action))
                            {
                                bool failed = false;
                                do
                                {
                                    // 交换棋盘
                                    var tmp = _board1;
                                    _board1 = _board2;
                                    _board2 = tmp;

                                    if (!FindChessBoard(_board2))
                                    {
                                        failed = true;
                                        break;
                                    }

                                    try
                                    {
                                        isReverse = Reverse(_board2);
                                    }
                                    catch (Exception ex)
                                    {
                                        Console.WriteLine($"反转棋盘失败: {ex.Message}");
                                        failed = true;
                                        break;
                                    }

                                } while (!IsSame(_board1, _board2));

                                if (failed)
                                    continue;

                                action = CompareBoard(_board2, _callback.GetEngineBoard(), isReverse, _callback.IsWatchMode());
                            }

                            // 处理动作
                            if (action != null)
                            {
                                switch (action.Flag)
                                {
                                    case 1:
                                        // 对方已走棋，同步到引擎
                                        {
                                            int hx1 = action.X1, hy1 = action.Y1;
                                            int hx2 = action.X2, hy2 = action.Y2;
                                            if (isReverse)
                                            {
                                                hy1 = 9 - hy1; hy2 = 9 - hy2;
                                                hx1 = 8 - hx1; hx2 = 8 - hx2;
                                            }
                                            _callback.LinkerMove(hx1, hy1, hx2, hy2);
                                        }
                                        _count = 0;
                                        break;

                                    case 2:
                                        if (_config.AdvisorMode)
                                        {
                                            ShowAdvisorSuggestion(action.X1, action.Y1, action.X2, action.Y2, "?");
                                            string syncFen = BoardToFen(_board2, null);
                                            bool syncRedGo = !isReverse || FenConverter.INITIAL_FEN == syncFen;
                                            syncFen = BoardToFen(_board2, syncRedGo);
                                            _callback.LinkerInitChessBoard(syncFen, isReverse);
                                            _count = 0;
                                            break;
                                        }

                                        // 引擎已走棋，同步到平台
                                        if (isReverse)
                                        {
                                            action.Y1 = 9 - action.Y1;
                                            action.Y2 = 9 - action.Y2;
                                            action.X1 = 8 - action.X1;
                                            action.X2 = 8 - action.X2;
                                        }

                                        // 检测重复走法（长将等禁止着法）
                                        bool doClick = true;
                                        if (IsRepetitiveMove(action.X1, action.Y1, action.X2, action.Y2))
                                        {
                                            Console.WriteLine("\n检测到重复走法，可能为长将等禁止着法。");
                                            Console.Write("按 R 继续 / M 手动走棋 / Q 退出 (R): ");
                                            Console.Out.Flush();
                                            while (true)
                                            {
                                                if (Console.KeyAvailable)
                                                {
                                                    var key = Console.ReadKey(intercept: true);
                                                    if (key.Key == ConsoleKey.Q)
                                                        Environment.Exit(0);
                                                    if (key.Key == ConsoleKey.M)
                                                    {
                                                        doClick = false;
                                                        Console.WriteLine("\n请输入走棋坐标 (x1 y1 x2 y2): ");
                                                        var parts = Console.ReadLine()?.Split();
                                                        if (parts != null && parts.Length == 4 &&
                                                            int.TryParse(parts[0], out int mx1) &&
                                                            int.TryParse(parts[1], out int my1) &&
                                                            int.TryParse(parts[2], out int mx2) &&
                                                            int.TryParse(parts[3], out int my2))
                                                        {
                                                            AutoClick(mx1, my1, mx2, my2);
                                                        }
                                                        else
                                                        {
                                                            Console.WriteLine("无效输入，跳过本回合");
                                                        }
                                                    }
                                                    break; // R 或其它键默认继续
                                                }
                                                Sleep(100);
                                            }
                                            Console.WriteLine();
                                            _engineMoveHistory.Clear();
                                            if (doClick)
                                                Console.WriteLine("继续自动对弈...");
                                        }

                                        if (doClick)
                                        {
                                            _engineMoveHistory.Add((action.X1, action.Y1, action.X2, action.Y2));
                                            if (_engineMoveHistory.Count > 20)
                                                _engineMoveHistory.RemoveAt(0);
                                            AutoClick(action.X1, action.Y1, action.X2, action.Y2);
                                        }

                                        // 等待棋盘变化（网站响应点击）
                                        var prev = _board2.Select(r => (char[])r.Clone()).ToArray();
                                        var elapsed = 0;
                                        bool boardChanged = false;
                                        while (!_cancellationTokenSource.Token.IsCancellationRequested)
                                        {
                                            Sleep(500);
                                            elapsed += 500;
                                            if (!FindChessBoard(_board2))
                                                continue;
                                            if (!IsSame(_board2, prev))
                                            {
                                                Console.WriteLine($"检测到棋盘变化（等待 {elapsed}ms）");
                                                Console.Out.Flush();
                                                boardChanged = true;
                                                break;
                                            }
                                            if (elapsed > 8000)
                                            {
                                                Console.WriteLine("等待超时（8s），重新检测...");
                                                Console.Out.Flush();
                                                break;
                                            }
                                        }

                                        // 若第一次点击未生效（网站未变化），再重试一次点击
                                        if (!boardChanged && !_cancellationTokenSource.Token.IsCancellationRequested)
                                        {
                                            Console.WriteLine("[AutoPlay] 第一次点击未生效，重试...");
                                            Console.Out.Flush();
                                            AutoClick(action.X1, action.Y1, action.X2, action.Y2);
                                            elapsed = 0;
                                            while (!_cancellationTokenSource.Token.IsCancellationRequested)
                                            {
                                                Sleep(500);
                                                elapsed += 500;
                                                if (!FindChessBoard(_board2))
                                                    continue;
                                                if (!IsSame(_board2, prev))
                                                {
                                                    Console.WriteLine($"重试后检测到棋盘变化（等待 {elapsed}ms）");
                                                    Console.Out.Flush();
                                                    boardChanged = true;
                                                    break;
                                                }
                                                if (elapsed > 8000)
                                                {
                                                    Console.WriteLine("重试后仍无变化，放弃本次动作");
                                                    Console.Out.Flush();
                                                    break;
                                                }
                                            }
                                        }

                                        _count = 0;
                                        break;

                                    case 3:
                                        // 识别到新棋局，重新开始
                                        goto EndInnerLoop;

                                    case 4:
                                        // 可能识别到新棋局
                                        _count++;
                                        if (_count > 9)
                                        {
                                            goto EndInnerLoop;
                                        }
                                        break;
                                }
                            }

                            // 迭代结束：保留当前帧供下一轮吃子检测使用
                            {
                                var tmp = _board1;
                                _board1 = _board2;
                                _board2 = tmp;
                            }
                        }
                    }

                EndInnerLoop:
                    ;
                }
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine("扫描线程已取消");
                return;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\n扫描线程异常: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
                Console.Write("\n按 R 重新运行 / Q 退出 (5秒后自动重试): ");

                bool shouldExit = false;
                DateTime deadline = DateTime.Now.AddSeconds(5);
                while (DateTime.Now < deadline && !_cancellationTokenSource.Token.IsCancellationRequested)
                {
                    if (Console.KeyAvailable)
                    {
                        var key = Console.ReadKey(intercept: true);
                        if (key.Key == ConsoleKey.Q)
                            shouldExit = true;
                        break;
                    }
                    Thread.Sleep(100);
                }

                if (shouldExit)
                {
                    _cancellationTokenSource.Cancel();
                    return;
                }
                Console.WriteLine("正在重试...");
            }
            }
        }

        #endregion

        #region 私有方法 - 棋盘识别

        /// <summary>
        /// 查找棋盘位置
        /// </summary>
        private bool FindBoardPosition()
        {
            Bitmap img = Screenshot(true);
            if (img == null)
                return false;

            Rectangle? boardPos = _aiModel.FindBoardPosition(img);
            img.Dispose();

            if (boardPos.HasValue)
            {
                _boardPos = boardPos;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 初始化棋盘
        /// </summary>
        private bool InitChessBoard()
        {
            if (!FindChessBoard(_board2))
            {
                return false;
            }

            bool isReverse = false;
            try
            {
                isReverse = Reverse(_board2);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"反转棋盘失败: {ex.Message}");
                return false;
            }

            // 是否红走
            string fenCode = BoardToFen(_board2, null);
            bool redGo = !isReverse || "rnbakabnr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR" == fenCode;
            fenCode = BoardToFen(_board2, redGo);

            // 引擎走的颜色：isReverse=false(标准) → 引擎走红, isReverse=true(反转) → 引擎走黑
            _enginePlaysRed = !isReverse;
            _boardRedToMove = redGo;

            _callback.LinkerInitChessBoard(fenCode, isReverse);
            return true;
        }

        /// <summary>
        /// 查找棋盘
        /// </summary>
        private bool FindChessBoard(char[][] board)
        {
            Bitmap img = Screenshot(true);
            if (img == null)
            {
                Console.WriteLine("截图失败");
                return false;
            }

            // 每帧都用全图检测（2-param），避免 `_boardPos` 缓存漂移导致网格错位
            bool result = _aiModel.FindChessBoard(img, board);

            // 识别成功后刷新 _boardPos（用于点击坐标换算，模型已缓存无需重复推理）
            if (result && _aiModel.LastBoardPos.HasValue)
                _boardPos = _aiModel.LastBoardPos;

            if (!result)
            {
                img.Dispose();
                return false;
            }

            bool valid = XiangqiUtils.ValidateChessBoard(board);
            if (!valid)
            {
                string fen = FenConverter.BoardToFenBoard(board);
                Console.WriteLine($"--- 无效棋盘输出（供调试）---");
                Console.WriteLine($"FEN: {fen}");
                PrintBoard(board, "无效棋盘（ASCII+中文）");
                Console.WriteLine("----------------------------");
                System.Threading.Thread.Sleep(3000);
            }

            img.Dispose();
            return valid;
        }

        private void ClearBoardForRetry(char[][] board)
        {
            for (int i = 0; i < 10; i++)
                for (int j = 0; j < 9; j++)
                    board[i][j] = ' ';
        }

        /// <summary>
        /// 反转棋盘
        /// </summary>
        private bool Reverse(char[][] board)
        {
            int rowRedKing = -1, rowBlackKing = -1;

            for (int i = 0; i < 10; i++)
            {
                for (int j = 3; j < 6; j++)
                {
                    if (board[i][j] == 'k')
                        rowBlackKing = i;
                    else if (board[i][j] == 'K')
                        rowRedKing = i;
                }
            }

            if (rowBlackKing == -1 && rowRedKing == -1)
                throw new Exception("未找到王");

            bool isReverse = (rowRedKing >= 0 && rowRedKing <= 2) || (rowBlackKing >= 7 && rowBlackKing <= 9);

            if (isReverse)
            {
                for (int i = 0; i < 5; i++)
                {
                    for (int j = 0; j < 9; j++)
                    {
                        char tmp = board[i][j];
                        board[i][j] = board[9 - i][8 - j];
                        board[9 - i][8 - j] = tmp;
                    }
                }
            }

            return isReverse;
        }

        /// <summary>
        /// 截图
        /// </summary>
        private Bitmap Screenshot(bool fullScreen)
        {
            try
            {
                // PrintWindow在Edge等硬件加速浏览器上无法捕获内容
                // 使用CopyFromScreen进行前台截图
                Rectangle pos = GetTargetWindowPosition();
                if (!fullScreen && _boardPos.HasValue)
                {
                    Rectangle boardRect = _boardPos.Value;
                    pos.X += boardRect.X;
                    pos.Y += boardRect.Y;
                    pos.Width = boardRect.Width;
                    pos.Height = boardRect.Height;
                }
                return ScreenshotByFront(pos);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"截图失败: {ex.Message}");
                return null;
            }
        }

        #endregion

        #region 私有方法 - 棋盘对比

        /// <summary>
        /// 检查两个棋盘是否相同
        /// </summary>
        /// <summary>
        /// 检测引擎走棋是否重复（长将等禁止着法）
        /// 相同移动出现 3+ 次视为重复
        /// </summary>
        private bool IsRepetitiveMove(int x1, int y1, int x2, int y2)
        {
            int count = 0;
            foreach (var m in _engineMoveHistory)
            {
                if (m.x1 == x1 && m.y1 == y1 && m.x2 == x2 && m.y2 == y2)
                    count++;
            }
            return count >= 3;
        }

        private bool IsSame(char[][] board1, char[][] board2)
        {
            if (board1 == null || board2 == null)
                return false;

            for (int i = 0; i < 10; i++)
            {
                for (int j = 0; j < 9; j++)
                {
                    if (board1[i][j] != board2[i][j])
                        return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 对比棋盘，计算出当前操作
        /// </summary>
        private Action CompareBoard(char[][] linkBoard, char[][] engineBoard, bool robotBlack, bool analysisMode)
        {
            int diff1 = 0, diff2 = 0, diff3 = 0;
            List<(int x, int y)> diffList = new List<(int, int)>();

            // 统计差异
            for (int i = 0; i < 10; i++)
            {
                for (int j = 0; j < 9; j++)
                {
                    if (linkBoard[i][j] != engineBoard[i][j])
                    {
                        diffList.Add((i, j));
                        if (linkBoard[i][j] != ' ' && engineBoard[i][j] != ' ')
                        {
                            diff1++; // 两个位置都有棋子但不同
                        }
                        else if (linkBoard[i][j] != ' ' && engineBoard[i][j] == ' ')
                        {
                            diff2++; // 链接器有，引擎没有
                        }
                        else
                        {
                            diff3++; // 链接器没有，引擎有
                        }
                    }
                }
            }

            // 差异过大，可能是新棋局
            if (diff1 > 2 || (diff2 >= 2 && diff3 > 2))
            {
                return new Action(3);
            }

            Action action = null;
            int flag = 0, sum = 0;
            (int x, int y) from = (-1, -1), to = (-1, -1);

            // 对比两两差异位置
            for (int i = 0; i < diffList.Count; i++)
            {
                for (int j = i + 1; j < diffList.Count; j++)
                {
                    var p1 = diffList[i];
                    var p2 = diffList[j];

                    // 检查第一种情况：p1位置在链接器中是某棋子，在引擎中也是该棋子
                    if (linkBoard[p1.x][p1.y] == engineBoard[p2.x][p2.y] && linkBoard[p1.x][p1.y] != ' ')
                    {
                        bool f = false;

                        // 情况1：p1有棋子p2无棋子，p2在引擎中无棋子p1有棋子
                        if (linkBoard[p2.x][p2.y] == ' ' && engineBoard[p1.x][p1.y] == ' ')
                        {
                            if (analysisMode || (robotBlack && XiangqiUtils.IsRed(linkBoard[p1.x][p1.y])) ||
                                (!robotBlack && !XiangqiUtils.IsRed(linkBoard[p1.x][p1.y])))
                            {
                                flag = 1; // 对方走棋
                                from = p2;
                                to = p1;
                                f = true;
                            }
                            else if ((robotBlack && !XiangqiUtils.IsRed(linkBoard[p1.x][p1.y])) ||
                                     (!robotBlack && XiangqiUtils.IsRed(linkBoard[p1.x][p1.y])))
                            {
                                flag = 2; // 引擎走棋
                                from = p2;
                                to = p1;
                                f = true;
                            }
                        }

                        // 情况2：p2无棋子但引擎有棋子且颜色不同（被吃掉）
                        if (linkBoard[p2.x][p2.y] == ' ' && engineBoard[p1.x][p1.y] != ' ' &&
                            XiangqiUtils.IsRed(linkBoard[p1.x][p1.y]) != XiangqiUtils.IsRed(engineBoard[p1.x][p1.y]))
                        {
                            flag = 1;
                            from = p2;
                            to = p1;
                            f = true;
                        }

                        // 情况3：非分析模式下，p1在引擎中无棋子但链接器有，且颜色不同
                        if (!analysisMode && engineBoard[p1.x][p1.y] == ' ' && linkBoard[p2.x][p2.y] != ' ' &&
                            XiangqiUtils.IsRed(engineBoard[p2.x][p2.y]) != XiangqiUtils.IsRed(linkBoard[p2.x][p2.y]))
                        {
                            flag = 2;
                            from = p2;
                            to = p1;
                            f = true;
                        }

                        if (f)
                        {
                            try
                            {
                                if (ValidateMove(flag, from, to, engineBoard, linkBoard))
                                {
                                    sum++;
                                    action = new Action(flag, from.y, from.x, to.y, to.x);
                                }
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"走棋验证异常(flag={flag}, from=({from.x},{from.y}), to=({to.x},{to.y})): {ex.Message}");
                            }
                        }
                    }

                    // 检查第二种情况：p2位置的棋子等于p1位置引擎的棋子
                    if (linkBoard[p2.x][p2.y] == engineBoard[p1.x][p1.y] && linkBoard[p2.x][p2.y] != ' ')
                    {
                        bool f = false;

                        if (linkBoard[p1.x][p1.y] == ' ' && engineBoard[p2.x][p2.y] == ' ')
                        {
                            if (analysisMode || (robotBlack && XiangqiUtils.IsRed(linkBoard[p2.x][p2.y])) ||
                                (!robotBlack && !XiangqiUtils.IsRed(linkBoard[p2.x][p2.y])))
                            {
                                flag = 1;
                                from = p1;
                                to = p2;
                                f = true;
                            }
                            else if ((robotBlack && !XiangqiUtils.IsRed(linkBoard[p2.x][p2.y])) ||
                                     (!robotBlack && XiangqiUtils.IsRed(linkBoard[p2.x][p2.y])))
                            {
                                flag = 2;
                                from = p1;
                                to = p2;
                                f = true;
                            }
                        }

                        if (linkBoard[p1.x][p1.y] == ' ' && engineBoard[p2.x][p2.y] != ' ' &&
                            XiangqiUtils.IsRed(linkBoard[p2.x][p2.y]) != XiangqiUtils.IsRed(engineBoard[p2.x][p2.y]))
                        {
                            flag = 1;
                            from = p1;
                            to = p2;
                            f = true;
                        }

                        if (!analysisMode && engineBoard[p2.x][p2.y] == ' ' && linkBoard[p1.x][p1.y] != ' ' &&
                            XiangqiUtils.IsRed(engineBoard[p1.x][p1.y]) != XiangqiUtils.IsRed(linkBoard[p1.x][p1.y]))
                        {
                            flag = 2;
                            from = p1;
                            to = p2;
                            f = true;
                        }

                        if (f)
                        {
                            try
                            {
                                if (ValidateMove(flag, from, to, engineBoard, linkBoard))
                                {
                                    sum++;
                                    action = new Action(flag, from.y, from.x, to.y, to.x);
                                }
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"走棋验证异常(flag={flag}, from=({from.x},{from.y}), to=({to.x},{to.y})): {ex.Message}");
                            }
                        }
                    }
                }
            }

            if (sum == 1)
            {
                return action;
            }

            // 差异过多，可能是新棋局
            if (diff1 + diff2 + diff3 > 2)
            {
                return new Action(4);
            }

            return null;
        }

        /// <summary>
        /// 验证走棋是否合法
        /// </summary>
        private bool ValidateMove(int flag, (int x, int y) from, (int x, int y) to,
            char[][] engineBoard, char[][] linkBoard)
        {
            if (flag == 1)
            {
                return XiangqiUtils.CanGo(engineBoard, from.x, from.y, to.x, to.y);
            }
            else if (flag == 2)
            {
                return XiangqiUtils.CanGo(linkBoard, from.x, from.y, to.x, to.y);
            }
            return false;
        }

        /// <summary>
        /// 处理"单差异 + 吃子"场景：linkBoard 和 engineBoard 仅在一个位置不同，
        /// 该位置 linkBoard 上是敌方棋子（吃子后落子的位置），engineBoard 上是
        /// 我方棋子（尚未反映这次吃子）。
        /// 需要借助 prevLinkBoard 找到被移动棋子的来源格。
        /// 返回识别出的 Action（flag 1 或 2），若无法识别返回 null。
        /// </summary>
        private Action TryDetectCapture(char[][] linkBoard, char[][] engineBoard,
            char[][] prevLinkBoard, bool robotBlack)
        {
            var diffs = new List<(int x, int y)>();
            for (int i = 0; i < 10 && diffs.Count <= 2; i++)
                for (int j = 0; j < 9 && diffs.Count <= 2; j++)
                    if (linkBoard[i][j] != engineBoard[i][j])
                        diffs.Add((i, j));

            if (diffs.Count != 1)
                return null;

            var d = diffs[0];
            char linkPiece = linkBoard[d.x][d.y];
            char enginePiece = engineBoard[d.x][d.y];

            if (linkPiece == ' ' || enginePiece == ' ') return null;
            if (XiangqiUtils.IsRed(linkPiece) == XiangqiUtils.IsRed(enginePiece)) return null;

            bool linkPieceIsRed = XiangqiUtils.IsRed(linkPiece);
            bool linkPieceIsOurSide = robotBlack ? linkPieceIsRed : !linkPieceIsRed;

            (int x, int y) src = FindPieceSourceOnPrevBoard(
                prevLinkBoard, linkPiece, d.x, d.y);
            if (src.x < 0) return null;

            char prevSrcPiece = prevLinkBoard[src.x][src.y];
            bool srcIsOurSide = robotBlack ? XiangqiUtils.IsRed(prevSrcPiece)
                                           : !XiangqiUtils.IsRed(prevSrcPiece);

            if (!linkPieceIsOurSide && srcIsOurSide)
            {
                // 对方走棋吃了我方子：对方从 src 走到 d
                if (XiangqiUtils.CanGo(prevLinkBoard, src.x, src.y, d.x, d.y))
                    return new Action(1, src.y, src.x, d.y, d.x);
            }
            else if (linkPieceIsOurSide && !srcIsOurSide)
            {
                // 我方走棋吃了对方子：我方从 src 走到 d
                if (XiangqiUtils.CanGo(prevLinkBoard, src.x, src.y, d.x, d.y))
                    return new Action(2, src.y, src.x, d.y, d.x);
            }

            return null;
        }

        /// <summary>
        /// 在上一帧棋盘 prevBoard 上寻找某个棋子的可能来源格。
        /// 规则：来源格上的棋子必须等于 movingPiece，且能从来源格一步走到 (toX,toY)。
        /// </summary>
        private (int x, int y) FindPieceSourceOnPrevBoard(
            char[][] prevBoard, char movingPiece, int toX, int toY)
        {
            for (int i = 0; i < 10; i++)
            {
                for (int j = 0; j < 9; j++)
                {
                    if (prevBoard[i][j] == movingPiece &&
                        XiangqiUtils.CanGo(prevBoard, i, j, toX, toY))
                    {
                        return (i, j);
                    }
                }
            }
            return (-1, -1);
        }

        /// <summary>
        /// 检查是否需要确认（用于处理动画帧）
        /// </summary>
        private bool NeedConfirm(char[][] linkBoard, char[][] engineBoard, Action action)
        {
            if (action == null)
                return false;

            if (action.Flag == 3)
                return true;

            // 只在flag=1且是车或炮的情况下才需要确认
            if (action.Flag != 1)
                return false;

            char targetPiece = linkBoard[action.Y2][action.X2];
            if (targetPiece != 'r' && targetPiece != 'R' && targetPiece != 'c' && targetPiece != 'C')
                return false;

            // 车的确认逻辑
            if (targetPiece == 'r' || targetPiece == 'R')
            {
                return ValidateChariotMove(linkBoard, engineBoard, action);
            }

            // 炮的确认逻辑
            if (targetPiece == 'c' || targetPiece == 'C')
            {
                return ValidateCannonMove(linkBoard, engineBoard, action);
            }

            return false;
        }

        /// <summary>
        /// 验证车的移动
        /// </summary>
        private bool ValidateChariotMove(char[][] linkBoard, char[][] engineBoard, Action action)
        {
            int x = -1, y = -1;

            if (action.X1 == action.X2)
            {
                x = action.X1;
                y = action.Y2 > action.Y1 ? action.Y2 + 1 : action.Y2 - 1;
            }
            else if (action.Y1 == action.Y2)
            {
                y = action.Y1;
                x = action.X2 > action.X1 ? action.X2 + 1 : action.X2 - 1;
            }

            if (x < 0 || x > 8 || y < 0 || y > 9)
                return false;

            if (engineBoard[y][x] != ' ')
            {
                // 检查目标位置是否是敌方棋子
                bool isFromRed = XiangqiUtils.IsRed(engineBoard[action.Y1][action.X1]);
                bool isTargetRed = XiangqiUtils.IsRed(engineBoard[y][x]);
                return isFromRed != isTargetRed;
            }

            return false;
        }

        /// <summary>
        /// 验证炮的移动
        /// </summary>
        private bool ValidateCannonMove(char[][] linkBoard, char[][] engineBoard, Action action)
        {
            if (action.X1 == action.X2)
            {
                return ValidateCannonVerticalMove(linkBoard, engineBoard, action);
            }
            else if (action.Y1 == action.Y2)
            {
                return ValidateCannonHorizontalMove(linkBoard, engineBoard, action);
            }

            return false;
        }

        /// <summary>
        /// 验证炮的竖向移动
        /// </summary>
        private bool ValidateCannonVerticalMove(char[][] linkBoard, char[][] engineBoard, Action action)
        {
            int x = action.X1;
            int y;
            int p;

            if (action.Y2 > action.Y1)
            {
                y = action.Y2 + 1;
                p = 1;
            }
            else
            {
                y = action.Y2 - 1;
                p = -1;
            }

            if (y < 0 || y > 9)
                return false;

            if (engineBoard[y][x] != ' ')
            {
                // 检查是否能跳过障碍物吃掉敌方棋子
                for (int i = y + p; i >= 0 && i <= 9; i += p)
                {
                    if (engineBoard[i][x] != ' ')
                    {
                        bool isFromRed = XiangqiUtils.IsRed(engineBoard[action.Y1][action.X1]);
                        bool isTargetRed = XiangqiUtils.IsRed(engineBoard[i][x]);
                        return isFromRed != isTargetRed;
                    }
                }
                return false;
            }

            return false;
        }

        /// <summary>
        /// 验证炮的横向移动
        /// </summary>
        private bool ValidateCannonHorizontalMove(char[][] linkBoard, char[][] engineBoard, Action action)
        {
            int y = action.Y1;
            int x;
            int p;

            if (action.X2 > action.X1)
            {
                x = action.X2 + 1;
                p = 1;
            }
            else
            {
                x = action.X2 - 1;
                p = -1;
            }

            if (x < 0 || x > 8 || y < 0 || y > 9)
                return false;

            if (engineBoard[y][x] != ' ')
            {
                // 检查是否能跳过障碍物吃掉敌方棋子
                for (int j = x + p; j >= 0 && j <= 8; j += p)
                {
                    if (engineBoard[y][j] != ' ')
                    {
                        bool isFromRed = XiangqiUtils.IsRed(engineBoard[action.Y1][action.X1]);
                        bool isTargetRed = XiangqiUtils.IsRed(engineBoard[y][j]);
                        return isFromRed != isTargetRed;
                    }
                }
                return false;
            }

            return false;
        }

        #endregion

        #region 私有方法 - 坐标转换

        /// <summary>
        /// 获取棋盘上的像素坐标
        /// </summary>
        private Point GetPosition(int x, int y)
        {
            double pieceWidth = _boardPos.Value.Width / (8 + Yolo11Model.PADDING * 2);
            double pieceHeight = _boardPos.Value.Height / (9 + Yolo11Model.PADDING * 2);

            Point p = new Point(
                (int)(_boardPos.Value.X + pieceWidth * Yolo11Model.PADDING + (x * pieceWidth)),
                (int)(_boardPos.Value.Y + pieceHeight * Yolo11Model.PADDING + (y * pieceHeight))
            );

            // 边界处理
            if (x == 0)
                p.X += (int)(0.2 * pieceWidth);
            else if (x == 8)
                p.X -= (int)(0.2 * pieceWidth);

            if (y == 0)
                p.Y += (int)(0.2 * pieceHeight);
            else if (y == 9)
                p.Y -= (int)(0.2 * pieceHeight);

            return p;
        }

        /// <summary>
        /// 棋盘转换为FEN代码
        /// </summary>
        private string BoardToFen(char[][] board, bool? forRed)
        {
            if (board == null)
                return "";

            try
            {
                // 使用 FenConverter 进行转换
                if (forRed.HasValue)
                {
                    return FenConverter.BoardToFenFull(board, forRed.Value);
                }
                else
                {
                    return FenConverter.BoardToFenBoard(board);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"转换FEN代码失败: {ex.Message}");
                return "";
            }
        }

        #endregion

        #region 调试方法

        /// <summary>
        /// 将棋子字符转换为中文名
        /// </summary>
        private static string PieceToChinese(char p)
        {
            return p switch
            {
                'R' => "车", 'N' => "马", 'B' => "相", 'A' => "仕", 'K' => "帅", 'C' => "炮", 'P' => "兵",
                'r' => "车", 'n' => "马", 'b' => "象", 'a' => "士", 'k' => "将", 'c' => "炮", 'p' => "卒",
                _ => "."
            };
        }

        /// <summary>
        /// 打印棋盘（ASCII + 中文 + FEN）
        /// </summary>
        protected void PrintBoard(char[][] board, string name)
        {
            if (board == null) return;

            // FEN输出
            string fen = FenConverter.BoardToFenBoard(board);
            Console.WriteLine($"\n===== {name} =====");
            Console.WriteLine($"FEN: {fen}");

            // 打印ASCII版本和中文版本
            Console.Write("    ");
            for (int j = 0; j < 9; j++) Console.Write($" {j} ");
            Console.WriteLine();

            for (int i = 0; i < 10; i++)
            {
                Console.Write($" {i,2}  ");
                for (int j = 0; j < 9; j++)
                {
                    char c = board[i][j];
                    Console.Write(c == ' ' ? "  ." : $"  {c}");
                }
                Console.Write("    ");
                for (int j = 0; j < 9; j++)
                {
                    Console.Write($" {PieceToChinese(board[i][j])} ");
                }
                Console.WriteLine();
            }
            Console.WriteLine("==================");
        }

        /// <summary>
        /// 打印带高亮的走棋提示（从/到位置用 [F]/[T] 标出）
        /// x/y 为列/行坐标，与 Action 一致。
        /// </summary>
        protected void PrintMoveHighlight(int x1, int y1, int x2, int y2)
        {
            Console.WriteLine($"走棋提示: 列{x1}行{y1} -> 列{x2}行{y2}");
            Console.WriteLine("  (列从左到右 0-8，行从上到下 0-9；红大写/黑小写)");
        }

        /// <summary>
        /// 显示引擎建议（顾问模式），无论当前识别是否成功
        /// </summary>
        private void ShowAdvisorSuggestion(int x1, int y1, int x2, int y2, string rawMove)
        {
            char[][] engBoard = _callback.GetEngineBoard();
            char movingPiece = engBoard[y2][x2];
            if (movingPiece == ' ' && _board2 != null && y1 >= 0 && y1 < 10 && x1 >= 0 && x1 < 9)
                movingPiece = _board2[y1][x1];

            string side = _enginePlaysRed ? "红方" : "黑方";

            char[][] displayBoard = _board2 != null
                ? _board2.Select(r => (char[])r.Clone()).ToArray()
                : engBoard.Select(r => (char[])r.Clone()).ToArray();
            if (movingPiece != ' ')
                displayBoard[y1][x1] = movingPiece;

            string cnMove = movingPiece != ' '
                ? ToChineseNotation(displayBoard, x1, y1, x2, y2)
                : "?";

            Console.WriteLine();
            Console.WriteLine("╔══════════════════════════════════════╗");
            Console.WriteLine($"║  引擎建议（{side}）:  {cnMove}");
            Console.WriteLine($"║  引擎原始: {rawMove}");
            Console.WriteLine("╚══════════════════════════════════════╝");
            Console.Out.Flush();
        }

        /// <summary>
        /// 把一次走棋转换为中文象棋记谱（如 "相五进三"、"炮二平五"、"马2进3"）。
        /// board 为 canonical 棋盘（红在下，行9=红底线）。
        /// x/y 为列/行，与 Action 一致。
        /// </summary>
        protected string ToChineseNotation(char[][] board, int x1, int y1, int x2, int y2)
        {
            if (board == null || x1 < 0 || x1 > 8 || y1 < 0 || y1 > 9 ||
                x2 < 0 || x2 > 8 || y2 < 0 || y2 > 9)
                return "?";

            char piece = board[y1][x1];
            if (piece == ' ') return "?";

            bool isRed = XiangqiUtils.IsRed(piece);

            // 棋子汉字
            string pieceName = piece switch
            {
                'R' => "车", 'N' => "马", 'B' => "相", 'A' => "仕",
                'K' => "帅", 'C' => "炮", 'P' => "兵",
                'r' => "车", 'n' => "马", 'b' => "象", 'a' => "士",
                'k' => "将", 'c' => "炮", 'p' => "卒",
                _ => "?"
            };

            // 线路：红用中文数字（从己方右侧起计），黑用阿拉伯数字
            string[] redDigits = { "一", "二", "三", "四", "五", "六", "七", "八", "九" };
            int redFile = 9 - x1;                // 红列0→九, 列8→一
            int blackFile = x1 + 1;              // 黑列0→1, 列8→9
            string fromFile = isRed ? redDigits[redFile - 1] : blackFile.ToString();

            // 直走/斜走分组
            bool isOblique = (piece == 'N' || piece == 'n' ||
                              piece == 'A' || piece == 'a' ||
                              piece == 'B' || piece == 'b');

            // 方向：红向上(行号减小)为"进"，黑向下(行号增大)为"进"
            int dir = y1 == y2 ? 0 : (isRed ? (y1 > y2 ? 1 : -1) : (y2 > y1 ? 1 : -1));

            string actionChar;
            string destStr;

            if (isOblique)
            {
                // 马/士/象：用目的线路 + 进/退
                int destFileNum = isRed ? (9 - x2) : (x2 + 1);
                destStr = isRed ? redDigits[destFileNum - 1] : destFileNum.ToString();
                actionChar = dir > 0 ? "进" : "退";
            }
            else
            {
                if (y1 == y2)
                {
                    actionChar = "平";
                    int destFileNum = isRed ? (9 - x2) : (x2 + 1);
                    destStr = isRed ? redDigits[destFileNum - 1] : destFileNum.ToString();
                }
                else
                {
                    actionChar = dir > 0 ? "进" : "退";
                    int steps = Math.Abs(y2 - y1);
                    if (isRed)
                        destStr = steps <= 9 ? redDigits[steps - 1] : steps.ToString();
                    else
                        destStr = steps.ToString();
                }
            }

            return $"{pieceName}{fromFile}{actionChar}{destStr}";
        }

        #endregion
    }
}
