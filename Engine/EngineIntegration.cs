using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using XiangqiLinker.Core;
using XiangqiLinker.Utils;

namespace XiangqiLinker.Engine
{
    public class EngineIntegration : ILinkerCallback
    {
        private Process _engineProcess;
        private string _enginePath;
        private char[][] _engineBoard;
        private volatile bool _isThinking;
        private bool _watchMode;
        private string _protocol;

        private StreamWriter _engineWriter;
        private Thread _readerThread;
        private volatile bool _running;

        // 协议检测信号（参考 public-Xiangqi Engine.java）
        private volatile bool _protocolReady;
        private bool _redToMove = true;

        // 挂起的引擎走棋（bestmove 解析后暂存，供 AutoPlay 模式直接取用）
        private readonly object _pendingMoveLock = new object();
        private (int x1, int y1, int x2, int y2)? _pendingEngineMove = null;
        private string _pendingEngineMoveString = null;

        public EngineIntegration(string enginePath)
        {
            _enginePath = enginePath ?? throw new ArgumentNullException(nameof(enginePath));
            _engineBoard = new char[10][];
            _isThinking = false;
            _watchMode = false;
            _protocol = "ucci";

            for (int i = 0; i < 10; i++)
            {
                _engineBoard[i] = new char[9];
            }

            InitializeEngine();
        }

        private void InitializeEngine()
        {
            try
            {
                _engineProcess = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = _enginePath,
                        UseShellExecute = false,
                        RedirectStandardInput = true,
                        RedirectStandardOutput = true,
                        CreateNoWindow = true
                    }
                };

                _engineProcess.Start();
                _engineWriter = _engineProcess.StandardInput;
                Console.WriteLine("象棋引擎已启动");

                _running = true;
                _readerThread = new Thread(ReaderLoop)
                {
                    Name = "EngineReaderThread",
                    IsBackground = true
                };
                _readerThread.Start();

                // 协议检测：先试 uci，再试 ucci（参考 Engine.java）
                _protocolReady = false;
                SendToEngine("uci");
                Thread.Sleep(1000);

                if (!_protocolReady)
                {
                    SendToEngine("ucci");
                    Thread.Sleep(1000);
                }

                if (!_protocolReady)
                {
                    Console.WriteLine("警告: 引擎未响应 uci/ucci 协议，尝试继续...");
                }
                else
                {
                    Console.WriteLine($"引擎协议: {_protocol}");
                    // 设置 NNUE 权重文件路径
                    string evalFile = System.IO.Path.GetFullPath("pikafish.nnue", 
                        System.IO.Path.GetDirectoryName(_enginePath));
                    SendToEngine($"setoption name EvalFile value {evalFile}");
                    Thread.Sleep(200);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"启动象棋引擎失败: {ex.Message}");
            }
        }

        private void ReaderLoop()
        {
            try
            {
                using (var reader = _engineProcess.StandardOutput)
                {
                    string line;
                    while (_running && (line = reader.ReadLine()) != null)
                    {
                        string trimmed = line.Trim();
                        if (!trimmed.StartsWith("info") || trimmed.StartsWith("info string"))
                            Console.WriteLine($"引擎: {line}");

                        if (trimmed == "uciok")
                        {
                            _protocol = "uci";
                            _protocolReady = true;
                        }
                        else if (line.Trim() == "ucciok")
                        {
                            _protocol = "ucci";
                            _protocolReady = true;
                        }
                        else if (line.Contains("bestmove"))
                        {
                            ProcessBestMove(line);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (_running)
                    Console.WriteLine($"读取引擎输出失败: {ex.Message}");
            }
        }

        private void ProcessBestMove(string msg)
        {
            if (_isThinking == false)
                return;

            string[] parts = msg.Split(' ');
            if (parts.Length < 2 || parts[1].Length != 4)
                return;

            string move = parts[1];
            int fromX = move[0] - 'a';
            int fromY = move[1] - '0';
            int toX = move[2] - 'a';
            int toY = move[3] - '0';

            // UCCI ranks: 0=red back rank(bottom), 9=black back rank(top)
            // Engine board rows: 0=top(black), 9=bottom(red)
            // Convert: engineY = 9 - ucciRank
            fromY = 9 - fromY;
            toY = 9 - toY;

            if (fromX < 0 || fromX > 8 || fromY < 0 || fromY > 9 ||
                toX < 0 || toX > 8 || toY < 0 || toY > 9)
                return;

            char piece = _engineBoard[fromY][fromX];
            if (piece == ' ')
                return;

            _engineBoard[toY][toX] = piece;
            _engineBoard[fromY][fromX] = ' ';

            lock (_pendingMoveLock)
            {
                _pendingEngineMove = (fromX, fromY, toX, toY);
                _pendingEngineMoveString = move;
            }

            _isThinking = false;
            _redToMove = !_redToMove;

            Console.Out.Flush();
        }

        public void SendToEngine(string command)
        {
            try
            {
                _engineWriter?.WriteLine(command);
                _engineWriter?.Flush();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"发送命令失败: {ex.Message}");
            }
        }

        public void LinkerInitChessBoard(string fenCode, bool isReverse)
        {
            try
            {
                lock (_pendingMoveLock)
                {
                    _pendingEngineMove = null;
                    _pendingEngineMoveString = null;
                }

                SendToEngine($"position fen {fenCode}");

                if (!FenConverter.FenToBoard(fenCode, _engineBoard))
                {
                    Console.WriteLine("FEN解析失败，使用初始棋盘");
                    FenConverter.FenToBoard(FenConverter.INITIAL_FEN + " w - - 0 1", _engineBoard);
                }

                bool? toMove = FenConverter.GetToMove(fenCode);
                _redToMove = toMove ?? true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"初始化棋盘失败: {ex.Message}");
            }
        }

        public char[][] GetEngineBoard()
        {
            return _engineBoard;
        }

        public bool IsThinking()
        {
            return _isThinking;
        }

        public bool IsWatchMode()
        {
            return _watchMode;
        }

        public void StartEngineThinking()
        {
            try
            {
                string fen = FenConverter.BoardToFenFull(_engineBoard, _redToMove);
                SendToEngine($"position fen {fen}");
                _isThinking = true;
                SendToEngine("go movetime 3000");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"启动引擎失败: {ex.Message}");
                _isThinking = false;
            }
        }

        public (int x1, int y1, int x2, int y2)? TakePendingEngineMove()
        {
            lock (_pendingMoveLock)
            {
                var m = _pendingEngineMove;
                _pendingEngineMove = null;
                _pendingEngineMoveString = null;
                return m;
            }
        }

        public string PeekLastSuggestedMove()
        {
            lock (_pendingMoveLock)
            {
                return _pendingEngineMoveString;
            }
        }

        public void LinkerMove(int x1, int y1, int x2, int y2)
        {
            try
            {
                lock (_pendingMoveLock)
                {
                    _pendingEngineMove = null;
                    _pendingEngineMoveString = null;
                }

                char piece = _engineBoard[y1][x1];
                _engineBoard[y2][x2] = piece;
                _engineBoard[y1][x1] = ' ';

                // 对方走完后轮到引擎走棋
                _redToMove = !XiangqiUtils.IsRed(piece);

                string fen = FenConverter.BoardToFenFull(_engineBoard, _redToMove);
                SendToEngine($"position fen {fen}");

                _isThinking = true;
                SendToEngine("go movetime 3000");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"处理走棋失败: {ex.Message}");
                _isThinking = false;
            }
        }

        private string CoordinateToAlgebraic(int x1, int y1, int x2, int y2)
        {
            return $"{(char)('a' + x1)}{(char)('0' + y1)}{(char)('a' + x2)}{(char)('0' + y2)}";
        }

        public void Dispose()
        {
            _running = false;
            try
            {
                if (_engineProcess != null && !_engineProcess.HasExited)
                {
                    SendToEngine("quit");
                    _engineProcess.WaitForExit(2000);
                }
            }
            catch { }
            try
            {
                _engineProcess?.Dispose();
                _engineWriter?.Dispose();
            }
            catch { }
        }
    }
}
