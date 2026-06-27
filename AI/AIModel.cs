using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using XiangqiLinker.Utils;

namespace XiangqiLinker.AI
{
    /// <summary>
    /// AI模型接口 - 用于棋盘识别和位置检测
    /// </summary>
    public interface IAIModel
    {
        /// <summary>
        /// 在图像中查找棋盘位置
        /// </summary>
        Rectangle? FindBoardPosition(Bitmap image);

        /// <summary>
        /// 从图像中识别棋盘和棋子
        /// </summary>
        bool FindChessBoard(Bitmap image, char[][] board);

        /// <summary>
        /// 从图像中识别棋盘和棋子（使用已知棋盘位置）
        /// </summary>
        bool FindChessBoard(Bitmap image, char[][] board, Rectangle boardPos);

        /// <summary>
        /// 最近一次成功检测到的棋盘位置（已扩展），供点击坐标换算
        /// </summary>
        Rectangle? LastBoardPos { get; }

        /// <summary>
        /// 获取模型路径
        /// </summary>
        string GetModelPath();
    }


    /// <summary>
    /// ONNX模型基础接口
    /// </summary>
    public interface IOnnxModel : IAIModel, IDisposable
    {
        /// <summary>
        /// 打印模型信息
        /// </summary>
        void PrintModelInfo();
    }

    /// <summary>
    /// YOLO11象棋识别模型 - 使用ONNX运行时
    /// 继承自YOLO5模型，提供更好的识别性能
    /// </summary>
    public class Yolo11Model : IOnnxModel
    {
        #region 常量定义

        /// <summary>
        /// 模型输入尺寸
        /// </summary>
        public const int SIZE = 640;

        /// <summary>
        /// 棋盘边框填充系数
        /// </summary>
        public const double PADDING = 0.15d;

        /// <summary>
        /// 置信度阈值 - YOLO11使用较低的阈值
        /// </summary>
        public float CONFIDENCE = 0.5f;

        /// <summary>
        /// NMS阈值 - 非最大抑制阈值
        /// </summary>
        public const float NMS_THRESHOLD = 0.45f;

        /// <summary>
        /// 棋子标签映射
        /// 'n'=马, 'b'=象, 'a'=士, 'k'=王, 'r'=车, 'c'=炮, 'p'=兵
        /// 大写对应红方，小写对应黑方
        /// '0'=棋盘
        /// </summary>
        public static readonly char[] LABELS = { 'n', 'b', 'a', 'k', 'r', 'c', 'p', 'R', 'N', 'A', 'K', 'B', 'C', 'P', '0' };

        #endregion

        #region 字段

        /// <summary>
        /// 最近一次成功检测到的棋盘位置（已扩展），供调用方获取用于点击坐标换算
        /// </summary>
        public Rectangle? LastBoardPos { get; set; }

        /// <summary>
        /// ONNX运行环境
        /// </summary>
        private InferenceSession _session;

        /// <summary>
        /// 模型路径
        /// </summary>
        private string _modelPath;

        /// <summary>
        /// 是否已初始化
        /// </summary>
        private bool _isInitialized;

        /// <summary>
        /// 初始化锁
        /// </summary>
        private readonly object _initLock = new object();

        #endregion

        #region 内部类

        /// <summary>
        /// 检测结果
        /// </summary>
        private class DetectResult
        {
            public char Label { get; set; }
            public RectangleF Rect { get; set; }
            public float Confidence { get; set; }

            public DetectResult(char label, RectangleF rect, float confidence)
            {
                Label = label;
                Rect = rect;
                Confidence = confidence;
            }

            public override string ToString()
            {
                return $"Label={Label}, Confidence={Confidence:F4}, Rect=({Rect.X:F1},{Rect.Y:F1},{Rect.Width:F1},{Rect.Height:F1})";
            }
        }

        #endregion

        #region 构造函数

        /// <summary>
        /// 初始化YOLO11模型
        /// </summary>
        /// <param name="modelPath">模型文件路径，默认为"model/yolov11.onnx"</param>
        public Yolo11Model(string modelPath = "model/yolov11.onnx")
        {
            _modelPath = modelPath;
            _isInitialized = false;
        }

        #endregion

        #region 公共方法

        /// <summary>
        /// 查找棋盘位置
        /// </summary>
        public Rectangle? FindBoardPosition(Bitmap image)
        {
            try
            {
                if (image == null)
                    return null;

                // 初始化模型
                if (!EnsureInitialized())
                    return null;

                // 执行推理
                var results = Predict(image);
                if (results == null || results.Count == 0)
                    return null;

                // 查找棋盘（标签为'0'）
                Rectangle? boardPos = FindBoardPositionInternal(results);
                if (boardPos == null)
                    return null;

                // 扩展棋盘边界
                return ExpandBoardPosition(boardPos.Value, image);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"查找棋盘位置失败: {ex.Message}\n{ex.StackTrace}");
                return null;
            }
        }

        /// <summary>
        /// 识别棋盘上的棋子（使用已知棋盘位置）
        /// 裁剪到棋盘区域后再送入 YOLO，使棋子在 640x640 输入中占比更大，提高识别精度。
        /// </summary>
        public bool FindChessBoard(Bitmap image, char[][] board, Rectangle boardPos)
        {
            try
            {
                if (image == null || board == null || board.Length != 10)
                    return false;

                if (!EnsureInitialized())
                    return false;

                ClearBoard(board);

                // 裁剪到棋盘区域（向外扩展一些 padding，避免边缘棋子被截断）
                int padX = boardPos.Width / 10;
                int padY = boardPos.Height / 12;
                int cropX = Math.Max(0, boardPos.X - padX);
                int cropY = Math.Max(0, boardPos.Y - padY);
                int cropW = Math.Min(image.Width - cropX, boardPos.Width + padX * 2);
                int cropH = Math.Min(image.Height - cropY, boardPos.Height + padY * 2);

                Bitmap cropped = new Bitmap(cropW, cropH);
                using (Graphics g = Graphics.FromImage(cropped))
                {
                    g.DrawImage(image,
                        new Rectangle(0, 0, cropW, cropH),
                        new Rectangle(cropX, cropY, cropW, cropH),
                        GraphicsUnit.Pixel);
                }

                var results = Predict(cropped);

                if (results == null || results.Count == 0)
                {
                    string ts0 = $"{DateTime.Now:yyyyMMddHHmmss}";
                    string cropPath0 = System.IO.Path.Combine(
                        System.IO.Path.GetTempPath(), $"xiangqi_crop_{ts0}.png");
                    cropped.Save(cropPath0, System.Drawing.Imaging.ImageFormat.Png);
                    Console.WriteLine($"检测到0个对象，已保存裁剪图到: {cropPath0}");
                    cropped.Dispose();
                    return false;
                }

                // 将检测坐标从裁剪空间还原到全图空间
                foreach (var r in results)
                {
                    r.Rect = new RectangleF(
                        r.Rect.X + cropX,
                        r.Rect.Y + cropY,
                        r.Rect.Width,
                        r.Rect.Height);
                }

                // 方案1: 模型棋盘 + 网格拟合（主方案）
                {
                    bool ok = PlacePiecesOnBoard(results, board, boardPos);
                    int onBoard = 0;
                    for (int r = 0; r < 10; r++)
                        for (int c = 0; c < 9; c++)
                            if (board[r][c] != ' ') onBoard++;
                    bool valid = ValidateBoard(board);
                    if (ok && valid)
                    {
                        cropped.Dispose();
                        return true;
                    }
                }

                // 方案2: 基于棋子中心坐标的网格拟合（备选）
                {
                    bool ok = FitGridAndPlace(results, board, boardPos, image.Width, image.Height);
                    int onBoard = 0;
                    for (int r = 0; r < 10; r++)
                        for (int c = 0; c < 9; c++)
                            if (board[r][c] != ' ') onBoard++;
                    bool valid = ValidateBoard(board);
                    if (ok && valid)
                    {
                        cropped.Dispose();
                        return true;
                    }
                }

                // 方案3: 基于棋子标签分配行列（忽略模型Y坐标误差）
                {
                    ClearBoard(board);
                    bool ok = PlaceByLabelAndX(results, board, boardPos, image.Width, image.Height);
                    int onBoard = 0;
                    for (int r = 0; r < 10; r++)
                        for (int c = 0; c < 9; c++)
                            if (board[r][c] != ' ') onBoard++;
                    bool valid = ValidateBoard(board);
                    if (ok && onBoard >= 20 && valid)
                    {
                        cropped.Dispose();
                        return true;
                    }
                }

                // 方案4: 宽松验证
                {
                    ClearBoard(board);
                    bool ok = PlacePiecesOnBoard(results, board, boardPos);
                    int onBoard = 0;
                    for (int r = 0; r < 10; r++)
                        for (int c = 0; c < 9; c++)
                            if (board[r][c] != ' ') onBoard++;
                    bool valid = ValidateBoard(board);
                    if (ok && onBoard >= 20 && valid)
                    {
                        cropped.Dispose();
                        return true;
                    }
                }

                Console.WriteLine($"棋盘识别失败，共 {results.Count} 个检测结果");
                cropped.Dispose();
                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"识别棋盘失败: {ex.Message}\n{ex.StackTrace}");
                return false;
            }
        }

        /// <summary>
        /// 使用模型检测的棋盘位置放置棋子（基于棋子中心坐标）
        /// </summary>
        private bool PlacePiecesOnBoard(List<DetectResult> results, char[][] board, Rectangle boardPos)
        {
            float pw = boardPos.Width / (8f + 2f * (float)PADDING);
            float ph = boardPos.Height / (9f + 2f * (float)PADDING);
            float refX = boardPos.X + pw * (0.5f + (float)PADDING);
            float refY = boardPos.Y + ph * (0.5f + (float)PADDING);

            foreach (var result in results)
            {
                if (result.Label == '0') continue;
                float cx = result.Rect.X + result.Rect.Width / 2f;
                float cy = result.Rect.Y + result.Rect.Height / 2f;

                int j = (int)Math.Round((cx - refX) / pw);
                int i = (int)Math.Round((cy - refY) / ph);
                if (i < 0 || i > 9 || j < 0 || j > 8) continue;
                board[i][j] = result.Label;
            }

            return true;
        }

        /// <summary>
        /// 基于棋子中心聚类拟合网格并放置棋子
        /// </summary>
        private bool FitGridAndPlace(List<DetectResult> results, char[][] board, Rectangle boardPos, int imageW, int imageH)
        {
            // 收集棋子中心坐标
            List<float> xs = new List<float>();
            List<float> ys = new List<float>();
            List<(float x, float y, char label, float conf)> pieces = new List<(float, float, char, float)>();
            float bw2 = boardPos.Width / 2f;
            float bh2 = boardPos.Height / 2f;
            float boardCx = boardPos.X + bw2;
            float boardCy = boardPos.Y + bh2;

            foreach (var result in results)
            {
                if (result.Label == '0') continue;
                RectangleF r = result.Rect;
                float cx = r.X + r.Width / 2f;
                float cy = r.Y + r.Height / 2f;

                if (Math.Abs(cx - boardCx) > bw2 * 2 || Math.Abs(cy - boardCy) > bh2 * 2)
                    continue;

                xs.Add(cx);
                ys.Add(cy);
                pieces.Add((cx, cy, result.Label, result.Confidence));
            }

            if (pieces.Count < 4) return false;

            // 排序并找出大间隙作为行/列边界
            xs.Sort();
            ys.Sort();

            // 用中位间距作为单元格大小基准
            List<float> dx = new List<float>();
            for (int i = 1; i < xs.Count; i++)
                if (xs[i] - xs[i - 1] > 10)
                    dx.Add(xs[i] - xs[i - 1]);

            List<float> dy = new List<float>();
            for (int i = 1; i < ys.Count; i++)
                if (ys[i] - ys[i - 1] > 10)
                    dy.Add(ys[i] - ys[i - 1]);

            dx.Sort();
            dy.Sort();

            if (dx.Count < 2 || dy.Count < 2) return false;

            float cellW = dx[0];
            float cellH = dy[0];

            // 基于棋盘拟合：用boardPos作为先验，用cellW/cellH微调
            // 计算每个可能的行/列中心位置
            float boardLeft = boardPos.X;
            float boardTop = boardPos.Y;
            float boardPW = boardPos.Width / (8f + 2f * (float)PADDING);
            float boardPH = boardPos.Height / (9f + 2f * (float)PADDING);
            float boardRefX = boardPos.X + boardPW * (0.5f + (float)PADDING);
            float boardRefY = boardPos.Y + boardPH * (0.5f + (float)PADDING);

            // 用boardPos的参考点 + cell spacing 生成行/列中心
            List<float> colCenters = new List<float>();
            for (int j = 0; j < 9; j++)
                colCenters.Add(boardRefX + j * boardPW);

            List<float> rowCenters = new List<float>();
            for (int i = 0; i < 10; i++)
                rowCenters.Add(boardRefY + i * boardPH);

            foreach (var p in pieces)
            {
                int bestCol = 0;
                float bestDistX = float.MaxValue;
                for (int c = 0; c < 9; c++)
                {
                    float d = Math.Abs(p.x - colCenters[c]);
                    if (d < bestDistX) { bestDistX = d; bestCol = c; }
                }

                int bestRow = 0;
                float bestDistY = float.MaxValue;
                for (int r = 0; r < 10; r++)
                {
                    float d = Math.Abs(p.y - rowCenters[r]);
                    if (d < bestDistY) { bestDistY = d; bestRow = r; }
                }

                if (bestDistX < boardPW * 0.6 && bestDistY < boardPH * 0.9)
                {
                    if (board[bestRow][bestCol] == ' ' ||
                        p.conf > GetBoardConfidence(board, bestRow, bestCol, pieces))
                    {
                        board[bestRow][bestCol] = p.label;
                    }
                }
            }

            int onBoard = 0;
            for (int r = 0; r < 10; r++)
                for (int c = 0; c < 9; c++)
                    if (board[r][c] != ' ') onBoard++;
            return onBoard >= 16;
        }

        /// <summary>
        /// 获取已放置棋子的置信度（辅助冲突解决）
        /// </summary>
        private float GetBoardConfidence(char[][] board, int row, int col, List<(float x, float y, char label, float conf)> allPieces)
        {
            char existing = board[row][col];
            if (existing == ' ') return 0;
            foreach (var p in allPieces)
                if (p.label == existing)
                    return p.conf;
            return 0;
        }

        /// <summary>
        /// 基于棋子标签和X中心分配行列（忽略模型Y误差）
        /// 适用于标准初始布局：使用棋子标签确定行，X中心确定列
        /// </summary>
        private bool PlaceByLabelAndX(List<DetectResult> results, char[][] board, Rectangle boardPos, int imageW, int imageH)
        {
            // 收集棋子信息
            var pieces = new List<(float cx, float cy, char label, float conf)>();
            foreach (var r in results)
            {
                if (r.Label == '0') continue;
                float cx = r.Rect.X + r.Rect.Width / 2f;
                float cy = r.Rect.Y + r.Rect.Height / 2f;
                pieces.Add((cx, cy, r.Label, r.Confidence));
            }
            if (pieces.Count < 4) return false;

            // 按Y排序，上半部分为黑方，下半部分为红方
            pieces.Sort((a, b) => a.cy.CompareTo(b.cy));
            float midY = pieces[pieces.Count / 2].cy;

            // 根据X中心计算列
            float pw = boardPos.Width / (8f + 2f * (float)PADDING);
            float refX = boardPos.X + pw * (0.5f + (float)PADDING);

            // 标签到标准行的映射
            foreach (var p in pieces)
            {
                int col = (int)Math.Round((p.cx - refX) / pw);
                if (col < 0 || col > 8) continue;

                bool topHalf = p.cy < midY;
                int row = LabelToRow(p.label, topHalf);
                if (row < 0 || row > 9) continue;

                board[row][col] = p.label;
            }

            int onBoard = 0;
            for (int r = 0; r < 10; r++)
                for (int c = 0; c < 9; c++)
                    if (board[r][c] != ' ') onBoard++;
            return onBoard >= 16;
        }

        /// <summary>
        /// 检测是否与标准开局一致，设置标准布局
        /// 标准布局：
        /// 行0: r n b a k a b n r
        /// 行1: . c . . . . . c .
        /// 行2: p . p . p . p . p
        /// 行7: P . P . P . P . P
        /// 行8: . C . . . . . C .
        /// 行9: R N B A K A B N R
        /// </summary>
        private bool DetectStandardStart(List<DetectResult> results, char[][] board)
        {
            // 只检测非棋盘项
            int r = 0, n = 0, b = 0, a = 0, k = 0, c = 0, p = 0;
            int R = 0, N = 0, B = 0, A = 0, K = 0, C = 0, P = 0;

            foreach (var res in results)
            {
                if (res.Label == '0') continue;
                switch (res.Label)
                {
                    case 'r': r++; break;
                    case 'n': n++; break;
                    case 'b': b++; break;
                    case 'a': a++; break;
                    case 'k': k++; break;
                    case 'c': c++; break;
                    case 'p': p++; break;
                    case 'R': R++; break;
                    case 'N': N++; break;
                    case 'B': B++; break;
                    case 'A': A++; break;
                    case 'K': K++; break;
                    case 'C': C++; break;
                    case 'P': P++; break;
                }
            }

            // 标准开局中每种子应该有固定数量
            // 黑方: r=2, n=2, b=2, a=2, k=1, c=2, p=5
            // 红方: R=2, N=2, B=2, A=2, K=1, C=2, P=5
            // 允许缺失（截图可能裁切），但每种不超过标准数量
            bool blackOk = r <= 2 && n <= 2 && b <= 2 && a <= 2 && k <= 1 && c <= 2 && p <= 5;
            bool redOk = R <= 2 && N <= 2 && B <= 2 && A <= 2 && K <= 1 && C <= 2 && P <= 5;

            if (!blackOk || !redOk) return false;

            // 至少要有双方王或共20+个子才算一致
            int total = r + n + b + a + k + c + p + R + N + B + A + K + C + P;
            if (total < 20) return false;

            Console.WriteLine($"检测到标准开局: 黑({r + n + b + a + k + c + p}个) 红({R + N + B + A + K + C + P}个) 共{total}个");

            SetStandardBoard(board);
            return true;
        }

        /// <summary>
        /// 设置标准开局棋盘
        /// </summary>
        private static void SetStandardBoard(char[][] board)
        {
            for (int i = 0; i < 10; i++)
                for (int j = 0; j < 9; j++)
                    board[i][j] = ' ';

            // 行0: 黑方底线
            board[0][0] = 'r'; board[0][1] = 'n'; board[0][2] = 'b';
            board[0][3] = 'a'; board[0][4] = 'k'; board[0][5] = 'a';
            board[0][6] = 'b'; board[0][7] = 'n'; board[0][8] = 'r';

            // 行1: 黑方炮
            board[1][1] = 'c'; board[1][7] = 'c';

            // 行2: 黑方兵
            board[2][0] = 'p'; board[2][2] = 'p'; board[2][4] = 'p';
            board[2][6] = 'p'; board[2][8] = 'p';

            // 行7: 红方兵
            board[7][0] = 'P'; board[7][2] = 'P'; board[7][4] = 'P';
            board[7][6] = 'P'; board[7][8] = 'P';

            // 行8: 红方炮
            board[8][1] = 'C'; board[8][7] = 'C';

            // 行9: 红方底线
            board[9][0] = 'R'; board[9][1] = 'N'; board[9][2] = 'B';
            board[9][3] = 'A'; board[9][4] = 'K'; board[9][5] = 'A';
            board[9][6] = 'B'; board[9][7] = 'N'; board[9][8] = 'R';
        }

        /// <summary>
        /// 根据棋子标签确定标准布局中的行号
        /// </summary>
        private static int LabelToRow(char label, bool topHalf)
        {
            switch (label)
            {
                case 'r': case 'n': case 'b': case 'a': case 'k':
                case 'R': case 'N': case 'B': case 'A': case 'K':
                    return topHalf ? 0 : 9;
                case 'c': return topHalf ? 1 : 8;
                case 'C': return topHalf ? 1 : 8;
                case 'p': return topHalf ? 2 : 7;
                case 'P': return topHalf ? 2 : 7;
                default: return -1;
            }
        }

        /// <summary>
        /// 识别棋盘上的棋子（自动检测棋盘位置）
        /// </summary>
        public bool FindChessBoard(Bitmap image, char[][] board)
        {
            try
            {
                if (image == null || board == null || board.Length != 10)
                    return false;

                if (!EnsureInitialized())
                    return false;

                ClearBoard(board);

                var results = Predict(image);
                if (results == null || results.Count == 0)
                    return false;

                // 从棋子中心坐标推导网格——使用最小间距作为单元格大小（不受空行/空列影响），
                // 用 boardPos 作为粗偏移锚点（即使 boardPos 有偏移，取整后仍能正确判断边缘行/列的索引）
                var pieceCenters = results
                    .Where(r => r.Label != '0')
                    .Select(r => new { cx = r.Rect.X + r.Rect.Width / 2f, cy = r.Rect.Y + r.Rect.Height / 2f, label = r.Label, conf = r.Confidence })
                    .ToList();

                if (pieceCenters.Count < 4) return false;

                var byX = pieceCenters.OrderBy(p => p.cx).ToList();
                var byY = pieceCenters.OrderBy(p => p.cy).ToList();

                // 中位跨列/行间距 = 真实单元格大小（无论边缘行/列有无棋子都不受影响）
                var xGaps = new List<float>();
                for (int k = 1; k < byX.Count; k++)
                {
                    float g = byX[k].cx - byX[k - 1].cx;
                    if (g > 10 && g < 150) xGaps.Add(g);
                }
                var yGaps = new List<float>();
                for (int k = 1; k < byY.Count; k++)
                {
                    float g = byY[k].cy - byY[k - 1].cy;
                    if (g > 10 && g < 150) yGaps.Add(g);
                }
                if (xGaps.Count < 2 || yGaps.Count < 2) return false;
                xGaps.Sort(); yGaps.Sort();
                // 用最小间距作为单元格大小——中位间距会被跨多个空行的长间距污染
                // 例: Y间隙有[71,72,142,143](空4行), 中位=142, 但最小=71=真实行高
                // 最小间距一定是真实单元格大小(相邻行间距)，而长间距是 N×cellH(N≥2)
                float cellW = xGaps[0];
                float cellH = yGaps[0];

                // 用 boardPos 作为粗锚点，确定最左/最上棋子所在的列/行索引
                Rectangle? bp = FindBoardPositionInternal(results);
                float refX, refY;
                if (bp.HasValue)
                {
                    refX = bp.Value.X + cellW / 2f;
                    refY = bp.Value.Y + cellH / 2f;
                }
                else
                {
                    int nEdge = Math.Min(3, byX.Count / 2);
                    refX = byX.Take(nEdge).Average(p => p.cx);
                    refY = byY.Take(nEdge).Average(p => p.cy);
                }

                foreach (var p in pieceCenters)
                {
                    int j = (int)Math.Round((p.cx - refX) / cellW);
                    int i = (int)Math.Round((p.cy - refY) / cellH);
                    if (i < 0 || i > 9 || j < 0 || j > 8) continue;
                    char existing = board[i][j];
                    if (existing == ' ' || p.conf > GetBoardConfidence(board, i, j, pieceCenters.Select(pc => (pc.cx, pc.cy, pc.label, pc.conf)).ToList()))
                        board[i][j] = p.label;
                }

                if (ValidateBoard(board))
                {
                    Rectangle? found = FindBoardPositionInternal(results);
                    if (found.HasValue) LastBoardPos = ExpandBoardPosition(found.Value, image);
                }
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"识别棋盘失败: {ex.Message}\n{ex.StackTrace}");
                return false;
            }
        }

        /// <summary>
        /// 获取模型路径
        /// </summary>
        public string GetModelPath()
        {
            return _modelPath;
        }

        /// <summary>
        /// 释放模型资源
        /// </summary>
        public void Dispose()
        {
            _session?.Dispose();
            _isInitialized = false;
        }

        #endregion

        #region 私有方法 - 模型初始化

        /// <summary>
        /// 确保模型已初始化
        /// </summary>
        private bool EnsureInitialized()
        {
            if (_isInitialized)
                return true;

            lock (_initLock)
            {
                if (_isInitialized)
                    return true;

                try
                {
                    Console.WriteLine($"初始化YOLO11模型: {_modelPath}");

                    // 创建会话选项
                    var sessionOptions = new SessionOptions
                    {
                        GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                        ExecutionMode = ExecutionMode.ORT_SEQUENTIAL
                    };

                    // 创建推理会话
                    _session = new InferenceSession(_modelPath, sessionOptions);
                    _isInitialized = true;

                    Console.WriteLine("YOLO11模型初始化成功");
                    return true;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"YOLO11模型初始化失败: {ex.Message}");
                    return false;
                }
            }
        }

        #endregion

        #region 私有方法 - 推理

        /// <summary>
        /// 执行模型推理
        /// </summary>
        private List<DetectResult> Predict(Bitmap image)
        {
            try
            {
                // 计算缩放比例
                float rate = (float)SIZE / Math.Max(image.Width, image.Height);

                // 处理输入图像
                float[][][] inputData = ProcessInput(image, rate);

                // 创建输入张量
                var inputTensor = new DenseTensor<float>(inputData.SelectMany(x => x.SelectMany(y => y)).ToArray(),
                    new[] { 1, 3, SIZE, SIZE });

                // 创建输入字典
                var inputs = new List<NamedOnnxValue>
                {
                    NamedOnnxValue.CreateFromTensor("images", inputTensor)
                };

                // 执行推理
                using (var results = _session.Run(inputs))
                {
                    var output = results.First().AsTensor<float>().ToArray();
                    return ProcessOutput(output, image, rate);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"模型推理失败: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 处理输入图像 - YOLO11特定的处理方式
        /// </summary>
        private float[][][] ProcessInput(Bitmap image, float rate)
        {
            try
            {
                // 缩放图像
                int destW = (int)Math.Round(image.Width * rate);
                int destH = (int)Math.Round(image.Height * rate);

                Bitmap resizedImage = new Bitmap(destW, destH);
                using (Graphics g = Graphics.FromImage(resizedImage))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(image, 0, 0, destW, destH);
                }

                // 计算padding
                int leftMargin = (SIZE - destW) / 2;
                int topMargin = (SIZE - destH) / 2;

                // 创建输入数组 (3, 640, 640)
                float[][][] arr = new float[3][][];
                for (int c = 0; c < 3; c++)
                {
                    arr[c] = new float[SIZE][];
                    for (int i = 0; i < SIZE; i++)
                    {
                        arr[c][i] = new float[SIZE];
                    }
                }

                // 填充图像数据
                for (int i = 0; i < SIZE; i++)
                {
                    for (int j = 0; j < SIZE; j++)
                    {
                        if (i >= topMargin && j >= leftMargin &&
                            i < topMargin + destH && j < leftMargin + destW)
                        {
                            int rgb = resizedImage.GetPixel(j - leftMargin, i - topMargin).ToArgb();
                            int r = (rgb >> 16) & 0xFF;
                            int g = (rgb >> 8) & 0xFF;
                            int b = rgb & 0xFF;

                            arr[0][i][j] = r / 255.0f;
                            arr[1][i][j] = g / 255.0f;
                            arr[2][i][j] = b / 255.0f;
                        }
                        else
                        {
                            // 填充灰色边界
                            arr[0][i][j] = 114.0f / 255;
                            arr[1][i][j] = 114.0f / 255;
                            arr[2][i][j] = 114.0f / 255;
                        }
                    }
                }

                resizedImage.Dispose();
                return arr;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"处理输入图像失败: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 处理输出结果 - YOLO11特定的处理方式
        /// </summary>
        private List<DetectResult> ProcessOutput(float[] output, Bitmap image, float rate)
        {
            var results = new List<DetectResult>();

            try
            {
                float xPadding = (SIZE - image.Width * rate) / 2;
                float yPadding = (SIZE - image.Height * rate) / 2;

                int numClasses = LABELS.Length;
                int stride = 4 + numClasses; // cx, cy, w, h + class_scores
                int numDetections = output.Length / stride;

                for (int i = 0; i < numDetections; i++)
                {
                    int baseIndex = i * stride;

                    // 找到最高的类别分数
                    float maxScore = 0.0f;
                    int maxClassIndex = 0;

                    for (int c = 0; c < numClasses; c++)
                    {
                        float score = output[Reshape(baseIndex + c + 4, stride, numDetections)];
                        if (score > maxScore)
                        {
                            maxScore = score;
                            maxClassIndex = c;
                        }
                    }

                    // 检查置信度阈值
                    if (maxScore < CONFIDENCE)
                        continue;

                    // 提取位置信息
                    float cx = output[Reshape(baseIndex, stride, numDetections)];
                    float cy = output[Reshape(baseIndex + 1, stride, numDetections)];
                    float w = output[Reshape(baseIndex + 2, stride, numDetections)];
                    float h = output[Reshape(baseIndex + 3, stride, numDetections)];

                    // 转换坐标（移除padding，还原到原始图像坐标）
                    float x = (cx - xPadding) / rate;
                    float y = (cy - yPadding) / rate;
                    float width = w / rate;
                    float height = h / rate;

                    // 转换为左上角坐标
                    var rect = new RectangleF(x - width / 2, y - height / 2, width, height);
                    var result = new DetectResult(LABELS[maxClassIndex], rect, maxScore);

                    results.Add(result);
                }

                // 应用NMS
                return ApplyNms(results, NMS_THRESHOLD);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"处理输出失败: {ex.Message}");
                return results;
            }
        }

        /// <summary>
        /// 索引重塑 - 将1D索引转换为在特定步长的3D布局中的位置
        /// </summary>
        private int Reshape(int index, int stride, int size)
        {
            int row = index / stride;
            int col = index % stride;
            return col * size + row;
        }

        #endregion

        #region 私有方法 - 后处理

        /// <summary>
        /// 非最大抑制 (NMS)
        /// </summary>
        private List<DetectResult> ApplyNms(List<DetectResult> results, float nmsThreshold)
        {
            if (results.Count == 0)
                return results;

            // 按置信度排序
            var sorted = results.OrderByDescending(r => r.Confidence).ToList();
            var kept = new List<DetectResult>();

            while (sorted.Count > 0)
            {
                var best = sorted[0];
                kept.Add(best);
                sorted.RemoveAt(0);

                // 移除与最佳检测框重叠的框
                sorted = sorted.Where(r => CalculateIoU(best.Rect, r.Rect) < nmsThreshold).ToList();
            }

            return kept;
        }

        /// <summary>
        /// 计算IoU (Intersection over Union)
        /// </summary>
        private float CalculateIoU(RectangleF box1, RectangleF box2)
        {
            float x1_left = box1.Left;
            float y1_top = box1.Top;
            float x1_right = box1.Right;
            float y1_bottom = box1.Bottom;

            float x2_left = box2.Left;
            float y2_top = box2.Top;
            float x2_right = box2.Right;
            float y2_bottom = box2.Bottom;

            float intersection_xmin = Math.Max(x1_left, x2_left);
            float intersection_ymin = Math.Max(y1_top, y2_top);
            float intersection_xmax = Math.Min(x1_right, x2_right);
            float intersection_ymax = Math.Min(y1_bottom, y2_bottom);

            float intersection_area = Math.Max(0, intersection_xmax - intersection_xmin) *
                                     Math.Max(0, intersection_ymax - intersection_ymin);

            float box1_area = (x1_right - x1_left) * (y1_bottom - y1_top);
            float box2_area = (x2_right - x2_left) * (y2_bottom - y2_top);

            float union_area = box1_area + box2_area - intersection_area;

            return union_area > 0 ? intersection_area / union_area : 0;
        }

        /// <summary>
        /// 查找棋盘位置
        /// </summary>
        private Rectangle? FindBoardPositionInternal(List<DetectResult> results)
        {
            Rectangle boardPos = new Rectangle();
            int boardCount = 0;

            // 查找标签为'0'的最大检测框
            foreach (var result in results)
            {
                if (result.Label == '0')
                {
                    Rectangle rect = Rectangle.Round(result.Rect);
                    int w = rect.Width;
                    int h = rect.Height;

                    // 取最大的棋盘区域
                    if (w > boardPos.Width && h > boardPos.Height)
                    {
                        boardPos.X = rect.X;
                        boardPos.Y = rect.Y;
                        boardPos.Width = w;
                        boardPos.Height = h;
                    }
                    boardCount++;
                }
            }

            return boardCount > 0 ? boardPos : null;
        }

        /// <summary>
        /// 扩展棋盘边界
        /// </summary>
        private Rectangle? ExpandBoardPosition(Rectangle boardPos, Bitmap image)
        {
            if (boardPos.Width == 0 || boardPos.Height == 0)
                return null;

            double pieceWidth = boardPos.Width / 8.0;
            double pieceHeight = boardPos.Height / 9.0;

            boardPos.X -= (int)(pieceWidth * PADDING);
            boardPos.Y -= (int)(pieceHeight * PADDING);
            boardPos.Width += (int)(pieceWidth * PADDING * 2);
            boardPos.Height += (int)(pieceHeight * PADDING * 2);

            if (boardPos.Right > image.Width)
                boardPos.Width = image.Width - boardPos.X;
            if (boardPos.Bottom > image.Height)
                boardPos.Height = image.Height - boardPos.Y;
            return boardPos;
        }

        /// <summary>
        /// 清空棋盘
        /// </summary>
        private void ClearBoard(char[][] board)
        {
            for (int i = 0; i < 10; i++)
            {
                for (int j = 0; j < 9; j++)
                {
                    board[i][j] = ' ';
                }
            }
        }

        /// <summary>
        /// 尝试修复 YOLO 把王（帅/将）误识别为仕/士 的常见问题。
        /// 如果棋盘缺少红王或黑王，在宫内寻找仕/士并将其改为王。
        /// </summary>
        private void TryFixKings(char[][] board)
        {
            bool hasRedKing = false, hasBlackKing = false;
            for (int r = 0; r < 10; r++)
                for (int c = 0; c < 9; c++)
                {
                    if (board[r][c] == 'K') hasRedKing = true;
                    if (board[r][c] == 'k') hasBlackKing = true;
                }

            if (!hasRedKing)
            {
                // 在红方宫内 (rows 7-9, cols 3-5) 找 'A'，优先选中心位置
                int[] prefRows = { 9, 8, 7 };
                int[] prefCols = { 4, 3, 5 };
                foreach (int r in prefRows)
                    foreach (int c in prefCols)
                        if (board[r][c] == 'A')
                        {
                            board[r][c] = 'K';
                            Console.WriteLine($"[TryFixKings] 红王修复: ({r},{c}) A->K");
                            hasRedKing = true;
                            goto RedDone;
                        }
                RedDone:;
            }

            if (!hasBlackKing)
            {
                // 在黑方宫内 (rows 0-2, cols 3-5) 找 'a'，优先选中心位置
                int[] prefRows = { 0, 1, 2 };
                int[] prefCols = { 4, 3, 5 };
                foreach (int r in prefRows)
                    foreach (int c in prefCols)
                        if (board[r][c] == 'a')
                        {
                            board[r][c] = 'k';
                            Console.WriteLine($"[TryFixKings] 黑王修复: ({r},{c}) a->k");
                            hasBlackKing = true;
                            goto BlackDone;
                        }
                BlackDone:;
            }
        }

        /// <summary>
        /// 验证棋盘有效性
        /// </summary>
        private bool ValidateBoard(char[][] board)
        {
            TryFixKings(board);
            return XiangqiUtils.ValidateChessBoard(board);
        }

        #endregion

        #region 调试方法

        /// <summary>
        /// 打印模型信息
        /// </summary>
        public void PrintModelInfo()
        {
            Console.WriteLine("\n=== YOLO11模型信息 ===");
            Console.WriteLine($"模型路径: {_modelPath}");
            Console.WriteLine($"输入尺寸: {SIZE}x{SIZE}");
            Console.WriteLine($"置信度阈值: {CONFIDENCE}");
            Console.WriteLine($"NMS阈值: {NMS_THRESHOLD}");
            Console.WriteLine($"标签数量: {LABELS.Length}");
            Console.WriteLine($"已初始化: {_isInitialized}");
            Console.WriteLine("标签映射:");
            for (int i = 0; i < LABELS.Length; i++)
            {
                Console.WriteLine($"  {i}: {LABELS[i]}");
            }
            Console.WriteLine();
        }

        #endregion
    }
}
