using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace XiangqiLinker.Core
{
    /// <summary>
    /// 象棋动作 - 表示一个走棋动作
    /// </summary>
    public class ChessAction
    {
        /// <summary>
        /// 动作标志
        /// 1: 对方已走棋，需要同步到引擎
        /// 2: 引擎已走棋，需要同步到目标平台
        /// 3: 识别到新棋局
        /// 4: 可能识别到新棋局
        /// </summary>
        public int Flag { get; set; }

        /// <summary>
        /// 起始行坐标
        /// </summary>
        public int X1 { get; set; }

        /// <summary>
        /// 起始列坐标
        /// </summary>
        public int Y1 { get; set; }

        /// <summary>
        /// 目标行坐标
        /// </summary>
        public int X2 { get; set; }

        /// <summary>
        /// 目标列坐标
        /// </summary>
        public int Y2 { get; set; }

        public ChessAction(int flag)
        {
            Flag = flag;
        }

        public ChessAction(int flag, int x1, int y1, int x2, int y2)
        {
            Flag = flag;
            X1 = x1;
            Y1 = y1;
            X2 = x2;
            Y2 = y2;
        }

        public override string ToString()
        {
            return $"ChessAction{{ Flag={Flag}, X1={X1}, Y1={Y1}, X2={X2}, Y2={Y2} }}";
        }
    }
}
