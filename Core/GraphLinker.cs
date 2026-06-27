using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace XiangqiLinker.Core
{
    public interface GraphLinker
    {
        /// <summary>
        /// 图形链接器接口 - 定义与外部象棋平台交互的核心功能
        /// </summary>
        public interface IGraphLinker
        {
            /// <summary>
            /// 启动链接器
            /// </summary>
            void Start();

            /// <summary>
            /// 停止链接器
            /// </summary>
            void Stop();

            /// <summary>
            /// 获取目标窗口ID
            /// </summary>
            void GetTargetWindowId();

            /// <summary>
            /// 获取目标窗口位置
            /// </summary>
            Rectangle GetTargetWindowPosition();

            /// <summary>
            /// 后台截图
            /// </summary>
            Bitmap ScreenshotByBack(Rectangle? windowPos);

            /// <summary>
            /// 前台截图
            /// </summary>
            Bitmap ScreenshotByFront(Rectangle windowPos);

            /// <summary>
            /// 前台点击
            /// </summary>
            void MouseClickByFront(Rectangle windowPos, Point p1, Point p2);

            /// <summary>
            /// 后台点击
            /// </summary>
            void MouseClickByBack(Point p1, Point p2);
        }
    }
}
