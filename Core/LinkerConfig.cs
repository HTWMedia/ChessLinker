using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace XiangqiLinker.Core
{
    /// <summary>
    /// 链接器配置
    /// </summary>
    public class LinkerConfig
    {
        /// <summary>
        /// 链接扫描时间间隔（毫秒）
        /// </summary>
        public int LinkScanTime { get; set; } = 100;

        /// <summary>
        /// 鼠标点击延迟（毫秒）
        /// </summary>
        public int MouseClickDelay { get; set; } = 50;

        /// <summary>
        /// 鼠标移动延迟（毫秒）
        /// </summary>
        public int MouseMoveDelay { get; set; } = 30;

        /// <summary>
        /// 是否使用后台模式
        /// </summary>
        public bool LinkBackMode { get; set; } = false;

        /// <summary>
        /// 是否启用动画检测
        /// </summary>
        public bool LinkAnimation { get; set; } = true;

        /// <summary>
        /// 自动对弈模式（引擎走双方）
        /// </summary>
        public bool AutoPlay { get; set; } = false;

        /// <summary>
        /// 顾问模式：只识别棋盘并打印引擎的最佳走棋建议，不自动点击。
        /// 适合自动点击无法生效时，由人工按建议手动走棋。
        /// </summary>
        public bool AdvisorMode { get; set; } = false;

        /// <summary>
        /// 加载配置
        /// </summary>
        public static LinkerConfig Load(string configPath)
        {
            if (string.IsNullOrEmpty(configPath) || !File.Exists(configPath))
            {
                return new LinkerConfig();
            }

            try
            {
                string json = File.ReadAllText(configPath);
                return JsonSerializer.Deserialize<LinkerConfig>(json) ?? new LinkerConfig();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"加载配置文件失败: {ex.Message}，使用默认配置");
                return new LinkerConfig();
            }
        }

        /// <summary>
        /// 保存配置
        /// </summary>
        public void Save(string configPath)
        {
            try
            {
                string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(configPath, json);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"保存配置文件失败: {ex.Message}");
            }
        }
    }
}
