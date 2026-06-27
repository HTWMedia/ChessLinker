using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace XiangqiLinker.Core
{
    /// <summary>
    /// 链接器回调接口 - 与引擎通信的接口
    /// </summary>
    public interface ILinkerCallback
    {
        /// <summary>
        /// 链接器初始化棋盘
        /// </summary>
        void LinkerInitChessBoard(string fenCode, bool isReverse);

        /// <summary>
        /// 获取引擎棋盘状态
        /// </summary>
        char[][] GetEngineBoard();

        /// <summary>
        /// 检查引擎是否正在思考
        /// </summary>
        bool IsThinking();

        /// <summary>
        /// 检查是否处于分析模式
        /// </summary>
        bool IsWatchMode();

        /// <summary>
        /// 链接器报告走棋
        /// </summary>
        void LinkerMove(int x1, int y1, int x2, int y2);

        /// <summary>
        /// 启动引擎开始思考（用于自动对弈模式）
        /// </summary>
        void StartEngineThinking();

        /// <summary>
        /// 获取引擎最近一次 bestmove 的屏幕坐标走棋（x1,y1,x2,y2 列/行）。
        /// 调用后会清除挂起的走棋，避免重复执行。
        /// 若没有挂起的走棋则返回 null。
        /// </summary>
        (int x1, int y1, int x2, int y2)? TakePendingEngineMove();

        /// <summary>
        /// 获取引擎最近一次 bestmove 的原始字符串（如 "f1d3"）。
        /// 不会清除状态，适合顾问模式反复显示。若尚未产生走棋则返回 null。
        /// </summary>
        string PeekLastSuggestedMove();
    }
}
