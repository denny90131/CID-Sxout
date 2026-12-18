# 專案指令

CID Sxout（程式碼 namespace／組件名稱為 `CidSxout`）：IEC 61850 變電站即時監測桌面程式，載入 CID/SCD 後離線展開 Report DataSet 的 DA 點位，連線 IED 後訂閱 BRCB/URCB 並即時更新數值。

## 技術棧與指令
- 框架：.NET 10 (`net10.0`) / C#（`Nullable` 啟用）/ Avalonia 12.1.2（Fluent Theme）/ CommunityToolkit.Mvvm 8.4.2
- 通訊：`Iec61850.Manager` 2.1.2（Report 訂閱 + DO/AO 下控 + MMS 檔案下載）（相依 `iec61850dotnet` 1.6.2，即 libiec61850 的 .NET 包裝）
- 套件管理：使用 `dotnet` CLI / NuGet（`dotnet add package`），不手動複製 DLL 到專案內
- 建置：`dotnet build`（修改後必須 0 錯誤，且不得新增 nullable 警告）
- 執行：`dotnet run`
- 測試：`tests/` 有 xUnit 測試專案（只測 Models 邏輯，用合成 ED1/ED2/ED2.1 CID，不拉 Avalonia 與 Iec61850.Manager）；`dotnet test tests/CidSxout.Tests.csproj`
- 檢查：提交前必跑 `dotnet build`；若之後加入測試專案，則一併跑 `dotnet test`

## 目錄與架構
- `Models/`：與 UI 無關的領域邏輯。`SclDocument.cs` 負責解析 CID/SCD（ReportControl、DataSet、DataTypeTemplates），把 FCDA 展開成 DA 點位
- `ViewModels/`：MVVM 的 ViewModel（`[ObservableProperty]`、`[RelayCommand]`）。`MainViewModel` 處理連線、Report 訂閱與數值解析；`ChannelViewModel` 是單一 DA 點位卡片
- `Views/`：Avalonia XAML 畫面，code-behind 只處理檔案選擇、拖放這類 UI 事件，不放業務邏輯
- `Assets/`：圖示等靜態資源
- `ViewLocator.cs`、`App.axaml`、`Program.cs`：Avalonia 範本產生的啟動程式碼
- 所有 IEC 61850 連線呼叫統一經過 `Iec61850ReportManager`，禁止在 View 直接操作 MMS 連線
- 下控邏輯在 `ViewModels/MainViewModel.Control.cs`；下控前必須有確認步驟（IsConfirmingControl），不可繞過
- SCL edition 判定與可下控點位盤點在 `Models/SclDocument.cs`（SclEdition / ControlPointInfo）

## 專案專屬注意事項
- Report 回呼在 libiec61850 的執行緒上執行；`MmsValue` 只在回呼期間有效，必須在回呼內轉成字串，再用 `Dispatcher.UIThread.Post` 更新 UI
- `parsedDict` 的鍵值推定為 `LD/LN.DO[.DA][FC]`（`MainViewModel.NormalizeFcdaReference` 也相容 `LD/LN$FC$DO$DA`）；更改點位對應前要先確認實際格式
- FC 結構的元素順序依 DOType 中 DA/SDO 的定義順序，且只包含該 FC 的成員；`DaPoint.ElementPath` 依賴這個規則
- RCB Reference 格式為 `{LD domain}/{LN}.{BR|RP}.{RCB名稱}{包號}`；`RptEnabled max = 1` 時不加包號
- LD domain（MMS domain 名稱）：LDevice 有 `ldName`（Ed2 functional naming）時用 `ldName`，否則為 `{IED名稱}{LD inst}`；Report、DA 點位與下控 Reference 一律經 `SclDocument.LdDomain()` 取得，不要自行拼接
- 測試用 CID 不要放進 repo（可能含客戶現場資訊）

## 禁止事項與停止條件
- 禁止使用 `any` 型別，改用明確介面或泛型（C# 中即禁止以 `dynamic`、無型別 `object` 傳遞資料取代明確型別）
- 禁止直接修改資料庫 migration 歷史檔或 `.env*` 檔案（含 `appsettings.*.json` 等環境設定檔）
- 遇到需求衝突、涉及刪除資料或需要外部權限時，先停下來詢問再執行
