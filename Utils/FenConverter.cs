using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace XiangqiLinker.Utils
{
    /// <summary>
    /// FEN代码转换器 - 象棋FEN格式转换
    /// FEN格式说明:
    /// - 棋盘部分：从上到下，每行用'/'分隔，空位用数字表示（1-9），棋子用字符表示
    /// - 走棋方：'w'表示红走，'b'表示黑走
    /// - 其他部分：固定为 "- - 0 1"（不涉及吃过路兵等）
    /// 
    /// 棋子符号说明：
    /// 红方（大写）: K(王)、A(士)、B(象)、N(马)、R(车)、C(炮)、P(兵)
    /// 黑方（小写）: k、a、b、n、r、c、p
    /// 
    /// 示例：
    /// 初始局面: rnbakabnr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR w - - 0 1
    /// </summary>
    public static class FenConverter
    {
        /// <summary>
        /// 初始棋盘FEN
        /// </summary>
        public const string INITIAL_FEN = "rnbakabnr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR";

        #region 棋盘转FEN

        /// <summary>
        /// 将棋盘状态转换为FEN字符串
        /// </summary>
        /// <param name="board">10x9的棋盘数组</param>
        /// <param name="redToMove">true表示红走，false表示黑走，null表示不包含走棋方</param>
        /// <returns>FEN字符串</returns>
        public static string BoardToFen(char[][] board, bool? redToMove)
        {
            if (board == null || board.Length != 10)
                throw new ArgumentException("棋盘必须是10x9的二维数组");

            StringBuilder fen = new StringBuilder();

            try
            {
                // 遍历每一行（从上到下）
                for (int row = 0; row < 10; row++)
                {
                    int emptyCount = 0;

                    // 遍历每一列
                    for (int col = 0; col < 9; col++)
                    {
                        char piece = board[row][col];

                        if (piece == ' ')
                        {
                            // 计数空位
                            emptyCount++;
                        }
                        else
                        {
                            // 如果之前有空位，先输出空位数
                            if (emptyCount > 0)
                            {
                                fen.Append(emptyCount);
                                emptyCount = 0;
                            }

                            // 输出棋子
                            fen.Append(piece);
                        }
                    }

                    // 行末输出剩余空位数
                    if (emptyCount > 0)
                    {
                        fen.Append(emptyCount);
                    }

                    // 除了最后一行，添加分隔符
                    if (row < 9)
                    {
                        fen.Append('/');
                    }
                }

                // 添加走棋方信息
                if (redToMove.HasValue)
                {
                    fen.Append(' ');
                    fen.Append(redToMove.Value ? 'w' : 'b');
                    fen.Append(" - - 0 1");
                }

                return fen.ToString();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("转换棋盘到FEN时出错", ex);
            }
        }

        /// <summary>
        /// 将棋盘状态转换为FEN字符串（仅棋盘部分，不包含走棋方）
        /// </summary>
        public static string BoardToFenBoard(char[][] board)
        {
            return BoardToFen(board, null);
        }

        /// <summary>
        /// 将棋盘状态转换为完整FEN字符串
        /// </summary>
        public static string BoardToFenFull(char[][] board, bool redToMove)
        {
            return BoardToFen(board, redToMove);
        }

        #endregion

        #region FEN转棋盘

        /// <summary>
        /// 将FEN字符串转换为棋盘状态
        /// </summary>
        /// <param name="fen">FEN字符串</param>
        /// <param name="board">输出的棋盘数组（10x9）</param>
        /// <returns>true表示转换成功，false表示FEN格式无效</returns>
        public static bool FenToBoard(string fen, char[][] board)
        {
            if (string.IsNullOrWhiteSpace(fen) || board == null || board.Length != 10)
                return false;

            try
            {
                // 初始化棋盘为空
                for (int i = 0; i < 10; i++)
                {
                    for (int j = 0; j < 9; j++)
                    {
                        board[i][j] = ' ';
                    }
                }

                // 分离FEN的各个部分
                string[] parts = fen.Split(' ');
                if (parts.Length == 0)
                    return false;

                string boardPart = parts[0];
                string[] rows = boardPart.Split('/');

                if (rows.Length != 10)
                    return false;

                // 解析每一行
                for (int row = 0; row < 10; row++)
                {
                    string rowStr = rows[row];
                    int col = 0;

                    foreach (char c in rowStr)
                    {
                        if (char.IsDigit(c))
                        {
                            // 数字表示空位
                            int emptyCount = int.Parse(c.ToString());
                            col += emptyCount;
                        }
                        else if (IsValidPiece(c))
                        {
                            // 棋子字符
                            board[row][col] = c;
                            col++;
                        }
                        else
                        {
                            // 无效字符
                            return false;
                        }
                    }

                    // 检查列数是否正确
                    if (col != 9)
                        return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"FEN转棋盘失败: {ex.Message}");
                return false;
            }
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 检查是否是有效的棋子字符
        /// </summary>
        private static bool IsValidPiece(char piece)
        {
            string validPieces = "KABNRCPkabnrcp";
            return validPieces.Contains(piece);
        }

        /// <summary>
        /// 从FEN字符串中提取走棋方信息
        /// </summary>
        /// <param name="fen">FEN字符串</param>
        /// <returns>true表示红走，false表示黑走，null表示信息不可用</returns>
        public static bool? GetToMove(string fen)
        {
            try
            {
                string[] parts = fen.Split(' ');
                if (parts.Length < 2)
                    return null;

                string moveChar = parts[1].ToLower();
                if (moveChar == "w")
                    return true;  // 红走
                else if (moveChar == "b")
                    return false; // 黑走
            }
            catch (Exception ex)
            {
                Console.WriteLine($"提取走棋方失败: {ex.Message}");
            }

            return null;
        }

        /// <summary>
        /// 获取棋盘的棋子部分（不含走棋方）
        /// </summary>
        public static string GetBoardPart(string fen)
        {
            try
            {
                string[] parts = fen.Split(' ');
                return parts.Length > 0 ? parts[0] : fen;
            }
            catch
            {
                return fen;
            }
        }

        /// <summary>
        /// 验证FEN字符串的有效性
        /// </summary>
        public static bool IsValidFen(string fen)
        {
            if (string.IsNullOrWhiteSpace(fen))
                return false;

            try
            {
                // 尝试解析棋盘部分
                string boardPart = GetBoardPart(fen);
                string[] rows = boardPart.Split('/');

                if (rows.Length != 10)
                    return false;

                foreach (string row in rows)
                {
                    int col = 0;
                    foreach (char c in row)
                    {
                        if (char.IsDigit(c))
                        {
                            col += int.Parse(c.ToString());
                        }
                        else if (IsValidPiece(c))
                        {
                            col++;
                        }
                        else
                        {
                            return false;
                        }
                    }

                    if (col != 9)
                        return false;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 统计棋盘上的棋子信息（用于调试）
        /// </summary>
        public static void PrintBoardInfo(char[][] board)
        {
            if (board == null || board.Length != 10)
                return;

            Console.WriteLine("\n=== 棋盘信息 ===");

            int redCount = 0, blackCount = 0;
            int[] pieceCounts = new int[256];

            for (int i = 0; i < 10; i++)
            {
                for (int j = 0; j < 9; j++)
                {
                    char piece = board[i][j];
                    if (piece != ' ')
                    {
                        pieceCounts[piece]++;
                        if (XiangqiUtils.IsRed(piece))
                            redCount++;
                        else
                            blackCount++;
                    }
                }
            }

            Console.WriteLine($"红方棋子数: {redCount}");
            Console.WriteLine($"黑方棋子数: {blackCount}");
            Console.WriteLine("各类棋子数量:");

            string pieceNames = "abcknrp";
            foreach (char c in pieceNames)
            {
                if (pieceCounts[c] > 0)
                    Console.WriteLine($"  黑{c}: {pieceCounts[c]}");
                if (pieceCounts[char.ToUpper(c)] > 0)
                    Console.WriteLine($"  红{char.ToUpper(c)}: {pieceCounts[char.ToUpper(c)]}");
            }

            Console.WriteLine($"\nFEN: {BoardToFen(board, null)}");
        }

        #endregion

        #region 单元测试方法

        /// <summary>
        /// 运行单元测试
        /// </summary>
        public static void RunTests()
        {
            Console.WriteLine("\n=== FEN转换器单元测试 ===\n");

            // 测试1: 初始局面
            Console.WriteLine("测试1: 初始局面转换");
            char[][] board = new char[10][];
            for (int i = 0; i < 10; i++)
                board[i] = new char[9];

            if (FenToBoard(INITIAL_FEN, board))
            {
                string fen = BoardToFen(board, true);
                Console.WriteLine($"✓ 初始FEN: {fen}");
                PrintBoardInfo(board);
            }
            else
            {
                Console.WriteLine("✗ 初始局面转换失败");
            }

            // 测试2: 有效性验证
            Console.WriteLine("\n测试2: FEN有效性验证");
            Console.WriteLine($"有效FEN: {IsValidFen(INITIAL_FEN)}");
            Console.WriteLine($"无效FEN: {IsValidFen("invalid")}");

            // 测试3: 走棋方提取
            Console.WriteLine("\n测试3: 走棋方提取");
            string fenWithMove = INITIAL_FEN + " w - - 0 1";
            bool? toMove = GetToMove(fenWithMove);
            Console.WriteLine($"走棋方: {(toMove == true ? "红" : toMove == false ? "黑" : "未知")}");

            // 测试4: 棋盘部分提取
            Console.WriteLine("\n测试4: 棋盘部分提取");
            string boardPart = GetBoardPart(fenWithMove);
            Console.WriteLine($"棋盘部分: {boardPart}");

            Console.WriteLine("\n=== 测试完成 ===\n");
        }

        #endregion
    }
}
