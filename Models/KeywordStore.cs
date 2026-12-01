using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace SubstationMonitor.Models
{
    /// <summary>
    /// 關鍵字快速篩選標籤的本機儲存 (%AppData%\SubstationMonitor\keywords.json)。
    /// 讀寫失敗不影響主程式，只記錄到 Console。
    /// </summary>
    public static class KeywordStore
    {
        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SubstationMonitor",
            "keywords.json");

        public static List<string> Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return new List<string>();
                return JsonSerializer.Deserialize<List<string>>(File.ReadAllText(FilePath)) ?? new List<string>();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"關鍵字標籤讀取失敗: {ex.Message}");
                return new List<string>();
            }
        }

        public static void Save(IEnumerable<string> keywords)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(keywords, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"關鍵字標籤儲存失敗: {ex.Message}");
            }
        }
    }
}
