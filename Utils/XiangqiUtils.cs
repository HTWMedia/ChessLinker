using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace XiangqiLinker.Utils
{
    /// <summary>
    /// 象棋工具类 - 提供棋盘验证和走棋合法性检查
    /// </summary>
    public static class XiangqiUtils
    {
        /// <summary>
        /// 检查棋子是否为红方
        /// </summary>
        public static bool IsRed(char piece)
        {
            return piece >= 'A' && piece <= 'Z';
        }

        /// <summary>
        /// 检查棋子是否为黑方
        /// </summary>
        public static bool IsBlack(char piece)
        {
            return piece >= 'a' && piece <= 'z';
        }

        /// <summary>
        /// 验证棋盘的合法性
        /// </summary>
        public static bool ValidateChessBoard(char[][] board)
        {
            if (board == null || board.Length != 10)
                return false;

            int redKingCount = 0, blackKingCount = 0;

            for (int i = 0; i < 10; i++)
            {
                if (board[i].Length != 9)
                    return false;

                for (int j = 0; j < 9; j++)
                {
                    char piece = board[i][j];

                    // 验证字符有效性
                    if (piece != ' ' && !IsValidPiece(piece))
                        return false;

                    // 统计王数量
                    if (piece == 'K') redKingCount++;
                    if (piece == 'k') blackKingCount++;

                    // 王只能在宫内 (3x3区域)
                    if ((piece == 'K' || piece == 'k') && (j < 3 || j > 5))
                        return false;

                    // 士只能在宫内
                    if ((piece == 'A' || piece == 'a') && (j < 3 || j > 5))
                        return false;
                }
            }

            // 每方必须有且仅有一个王
            return redKingCount == 1 && blackKingCount == 1;
        }

        /// <summary>
        /// 检查棋子是否有效
        /// </summary>
        private static bool IsValidPiece(char piece)
        {
            string validPieces = "KABNRCPkabnrcp";
            return validPieces.Contains(piece);
        }

        /// <summary>
        /// 检查走棋是否合法
        /// </summary>
        public static bool CanGo(char[][] board, int fromX, int fromY, int toX, int toY)
        {
            if (fromX < 0 || fromX > 9 || fromY < 0 || fromY > 8 ||
                toX < 0 || toX > 9 || toY < 0 || toY > 8)
                return false;

            char piece = board[fromX][fromY];
            char targetPiece = board[toX][toY];

            // 源位置必须有棋子
            if (piece == ' ')
                return false;

            // 目标位置不能是己方棋子
            if (targetPiece != ' ' && ((IsRed(piece) && IsRed(targetPiece)) || (IsBlack(piece) && IsBlack(targetPiece))))
                return false;

            // 基于不同棋子类型检查走棋规则
            char pieceLower = char.ToLower(piece);
            return pieceLower switch
            {
                'k' => CanKingMove(board, fromX, fromY, toX, toY),
                'a' => CanAdvisorMove(fromX, fromY, toX, toY),
                'b' => CanElephantMove(board, fromX, fromY, toX, toY),
                'n' => CanHorseMove(board, fromX, fromY, toX, toY),
                'r' => CanChariotMove(board, fromX, fromY, toX, toY),
                'c' => CanCannonMove(board, fromX, fromY, toX, toY),
                'p' => CanPawnMove(board, fromX, fromY, toX, toY),
                _ => false
            };
        }

        /// <summary>
        /// 检查王的移动是否合法
        /// </summary>
        private static bool CanKingMove(char[][] board, int fromX, int fromY, int toX, int toY)
        {
            if (toY < 3 || toY > 5)
                return false;

            if (IsRed(board[fromX][fromY]))
            {
                if (toX < 7 || toX > 9) return false;
            }
            else
            {
                if (toX < 0 || toX > 2) return false;
            }

            return (System.Math.Abs(fromY - toY) == 1 && fromX == toX) ||
                   (System.Math.Abs(fromX - toX) == 1 && fromY == toY);
        }

        /// <summary>
        /// 检查士的移动是否合法
        /// </summary>
        private static bool CanAdvisorMove(int fromX, int fromY, int toX, int toY)
        {
            // 士只能在宫内斜向移动
            if (toY < 3 || toY > 5)
                return false;

            return System.Math.Abs(fromX - toX) == 1 && System.Math.Abs(fromY - toY) == 1;
        }

        /// <summary>
        /// 检查象的移动是否合法
        /// </summary>
        private static bool CanElephantMove(char[][] board, int fromX, int fromY, int toX, int toY)
        {
            if (System.Math.Abs(fromX - toX) != 2 || System.Math.Abs(fromY - toY) != 2)
                return false;

            // 象不能过河（红相在己方半场 5-9，黑象在己方半场 0-4）
            char piece = board[fromX][fromY];
            if (IsRed(piece) && toY < 5)
                return false;
            if (IsBlack(piece) && toY > 4)
                return false;

            // 检查象眼被堵
            int blockX = (fromX + toX) / 2;
            int blockY = (fromY + toY) / 2;
            return board[blockX][blockY] == ' ';
        }

        /// <summary>
        /// 检查马的移动是否合法
        /// </summary>
        private static bool CanHorseMove(char[][] board, int fromX, int fromY, int toX, int toY)
        {
            int dX = System.Math.Abs(fromX - toX);
            int dY = System.Math.Abs(fromY - toY);

            if (!((dX == 1 && dY == 2) || (dX == 2 && dY == 1)))
                return false;

            // 检查马脚是否被卡
            int blockX = dX == 2 ? fromX + (toX - fromX) / 2 : fromX;
            int blockY = dY == 2 ? fromY + (toY - fromY) / 2 : fromY;

            return board[blockX][blockY] == ' ';
        }

        /// <summary>
        /// 检查车的移动是否合法
        /// </summary>
        private static bool CanChariotMove(char[][] board, int fromX, int fromY, int toX, int toY)
        {
            // 车只能直线移动，路径必须清空
            if (fromX != toX && fromY != toY)
                return false;

            if (fromX == toX)
            {
                int minY = System.Math.Min(fromY, toY);
                int maxY = System.Math.Max(fromY, toY);
                for (int i = minY + 1; i < maxY; i++)
                {
                    if (board[fromX][i] != ' ')
                        return false;
                }
            }
            else
            {
                int minX = System.Math.Min(fromX, toX);
                int maxX = System.Math.Max(fromX, toX);
                for (int i = minX + 1; i < maxX; i++)
                {
                    if (board[i][fromY] != ' ')
                        return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 检查炮的移动是否合法
        /// </summary>
        private static bool CanCannonMove(char[][] board, int fromX, int fromY, int toX, int toY)
        {
            if (fromX != toX && fromY != toY)
                return false;

            int blockCount = 0;

            if (fromX == toX)
            {
                int minY = System.Math.Min(fromY, toY);
                int maxY = System.Math.Max(fromY, toY);
                for (int i = minY + 1; i < maxY; i++)
                {
                    if (board[fromX][i] != ' ')
                        blockCount++;
                }
            }
            else
            {
                int minX = System.Math.Min(fromX, toX);
                int maxX = System.Math.Max(fromX, toX);
                for (int i = minX + 1; i < maxX; i++)
                {
                    if (board[i][fromY] != ' ')
                        blockCount++;
                }
            }

            // 如果目标位置没有棋子，路径必须清空
            if (board[toX][toY] == ' ')
                return blockCount == 0;

            // 如果目标位置有棋子，必须恰好跳过一个棋子
            return blockCount == 1;
        }

        /// <summary>
        /// 检查兵/卒的移动是否合法
        /// </summary>
        private static bool CanPawnMove(char[][] board, int fromX, int fromY, int toX, int toY)
        {
            int dx = toX - fromX;
            int dy = toY - fromY;

            if (System.Math.Abs(dx) + System.Math.Abs(dy) != 1)
                return false;

            char piece = board[fromX][fromY];

            if (IsBlack(piece))
            {
                // 黑卒前进为行号增加（向下）
                if (dx == 1 && dy == 0) return true;
                // 过河后可以横走（fromX >= 5 表示已过河到红方半场）
                if (dx == 0 && System.Math.Abs(dy) == 1 && fromX >= 5) return true;
                return false;
            }
            else
            {
                // 红兵前进为行号减小（向上）
                if (dx == -1 && dy == 0) return true;
                // 过河后可以横走（fromX <= 4 表示已过河到黑方半场）
                if (dx == 0 && System.Math.Abs(dy) == 1 && fromX <= 4) return true;
                return false;
            }
        }
    }
}
