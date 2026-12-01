using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace CidSxout.Models
{
    /// <summary>
    /// 關鍵字快速篩選標籤的本機儲存 (%AppData%\CidSxout\keywords.json)。
    /// 新位置沒有檔案時，改讀改名前的 %AppData%\SubstationMonitor\keywords.json，下次儲存即寫入新位置。
    /// 讀寫失敗不影響主程式，只記錄到 Console。
    /// </summary>
    public static class KeywordStore
    {
        private static readonly string AppDataPath =
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        private static readonly string FilePath = Path.Combine(AppDataPath, "CidSxout", "keywords.json");

        private static readonly string LegacyFilePath = Path.Combine(AppDataPath, "SubstationMonitor", "keywords.json");

        public static List<string> Load()
        {
            try
            {
                string path = File.Exists(FilePath) ? FilePath : LegacyFilePath;
                if (!File.Exists(path)) return new List<string>();
                return JsonSerializer.Deserialize<List<string>>(File.ReadAllText(path)) ?? new List<string>();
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
