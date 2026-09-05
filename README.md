# 61850SubstationMonitor

基於 Avalonia UI 與 MVVM 架構開發的 IEC 61850 變電站即時監控介面客戶端（Substation Monitor），支援跨平台運行，提供直觀的 IED 裝置連線管理與即時數據流卡片化呈現。

---

## 核心功能

* **IED 連線管理**：支援自訂 IED IP 與 通訊 Port（預設 MMS 102），具備連線狀態感知與防呆控制。
* **Report 數據流控制**：提供即時連線、中斷連線以及主動停止/訂閱 Report 數據流功能。
* **即時數據卡片面板**：透過動態流式排版（WrapPanel）呈現多通道量測數據，提供高對比度數值與最後更新時間戳記顯示。
* **狀態監控**：即時回饋通訊連線與資料接收狀態訊息。

---

## 技術架構

* **GUI 框架**：[Avalonia UI](https://avaloniaui.net/) (跨平台 XAML)
* **架構模式**：MVVM (Model-View-ViewModel) 編譯期型別安全綁定 (`x:DataType`)
* **通訊協定**：IEC 61850 MMS / Unbuffered & Buffered Reporting

---

## 介面結構 (UI Overview)

* **控制面板（頂部）**
  * `IED IP` / `Port` 設定輸入框
  * `連線` (`ConnectCommand`) / `斷線` (`DisconnectCommand`) 控制按鈕
  * `停讀 Report` (`StopReportCommand`) 傳輸控制按鈕
  * 連線與運作狀態提示字串 (`StatusMessage`)
* **即時數據展示區（下方）**
  * 支援捲動的卡片牆面 (`WrapPanel`)
  * 卡片顯示內容：
    * 通道/量測點名稱 (`DisplayName`)
    * 當前即時數值 (`DisplayValue`)
    * 最後數據更新時間 (`LastUpdateTime`)

---

## ViewModel 結構需求

若要擴充或對接後端驅動，主要 ViewModel 介面需實作以下屬性與命令：

### `MainViewModel`
```csharp
public partial class MainViewModel : ObservableObject
{
    public string Ip { get; set; }
    public int Port { get; set; }
    public bool IsConnected { get; }
    public string StatusMessage { get; }

    public ObservableCollection<ChannelViewModel> Channels { get; }

    public ICommand ConnectCommand { get; }
    public ICommand DisconnectCommand { get; }
    public ICommand StopReportCommand { get; }
}
