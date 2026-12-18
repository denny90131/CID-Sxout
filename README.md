<p align="center">
  <img src="branding/icon-256.png" width="128" height="128" alt="CID Sxout 圖示">
</p>

<h1 align="center">CID Sxout</h1>

<p align="center">
  IEC 61850 變電站即時監測桌面程式：載入 CID 就能離線看到所有 Report 點位，連上 IED 後即時更新數值，並可做 DO/AO 下控。
</p>

<p align="center">
  <a href="https://github.com/denny90131/CID-Sxout/releases/latest"><b>⬇ 下載最新版</b></a>
  ·
  <a href="https://github.com/denny90131/CID-Sxout/actions/workflows/installers.yml"><img src="https://github.com/denny90131/CID-Sxout/actions/workflows/installers.yml/badge.svg" alt="安裝檔建置狀態"></a>
</p>

---

## 下載

到 **[最新 Release](https://github.com/denny90131/CID-Sxout/releases/latest)** 頁面，依作業系統下載對應的檔案（`<版本>` 為版本號，例如 `1.2.0`）：

| 作業系統 | 架構 | 檔案 | 說明 |
|---|---|---|---|
| Windows 10 / 11 | x64 | `CID-Sxout-<版本>-win-x64-setup.exe` | 一般電腦選這個 |
| Windows 11 | ARM64 | `CID-Sxout-<版本>-win-arm64-setup.exe` | Surface Pro X、Snapdragon 筆電等 |
| Ubuntu / Debian | x64 | `CID-Sxout-<版本>-linux-x64.deb` | |
| Ubuntu / Debian | ARM64 | `CID-Sxout-<版本>-linux-arm64.deb` | Raspberry Pi（64 位元系統）等 |
| 其他 Linux | x64 / ARM64 | `CID-Sxout-<版本>-linux-<架構>.tar.gz` | 免安裝，解壓縮即可執行 |

每個 Release 都附有 `SHA256SUMS.txt`，可用來核對下載的檔案是否完整。

> **macOS 目前不支援。** 通訊用的 libiec61850 套件沒有附 macOS 版的原生程式庫，程式雖能開啟，但無法連線 IED。

## 安裝

### Windows

1. 執行 `CID-Sxout-<版本>-win-x64-setup.exe`。
2. 安裝檔沒有程式碼簽章，Windows SmartScreen 可能顯示「Windows 已保護您的電腦」：點 **其他資訊** → **仍要執行**。
3. 預設安裝給目前使用者，不需要系統管理員權限；若要裝給這台電腦的所有使用者，在第一個畫面選擇即可。

升級時直接執行新版安裝檔，會覆蓋舊版並保留設定。解除安裝：Windows 設定 → 應用程式 → CID Sxout。

### Ubuntu / Debian

```bash
sudo apt install ./CID-Sxout-<版本>-linux-x64.deb
cid-sxout
```

安裝後也可以從應用程式選單開啟。介面為中文，系統若沒有中文字型會顯示方框，請安裝：

```bash
sudo apt install fonts-noto-cjk
```

### 其他 Linux（tar.gz）

```bash
tar -xzf CID-Sxout-<版本>-linux-x64.tar.gz
./CID-Sxout/CidSxout
```

需要系統已安裝 ICU（`libicu`）、X11 與 fontconfig；多數桌面發行版預設都有。

## 使用方式

畫面上方是一列設定：① CID 檔案 ｜ ② Report ｜ ③ 連線 IED；下方左側是點位導覽，中間是點位，右側是下控面板。

1. **載入 CID**：把 CID / SCD 檔拖進視窗、點「選擇 CID 檔案」，或把檔案拖到程式圖示上開啟。支援 ED1 / ED2 / ED2.1，載入後會顯示 edition、Report 數與可下控點位數。程式會離線展開每個 Report DataSet 的所有 DA 點位，並顯示 Trigger Options。
   也可以輸入設備 IP 後按「從設備下載 CID」，透過 MMS 檔案服務下載設備上的 CID 並自動載入（找不到設定檔時會列出設備檔案清單供手動選擇）。
2. **選擇 Report**：選要訂閱的 Report 與包號。
3. **連線 IED**：輸入 IP 後連線（CID 中設定的 IP 可一鍵套用）。連線最多等 20 秒，過程中可以取消；連上後點位會隨 Report 即時更新，數值有變化的點位會短暫亮起。
4. **找點位**：
   - 左側「點位導覽」依 LD → LN → DO 分層，點選節點只顯示其下的點位
   - 搜尋框、DA 快速篩選與關鍵字標籤可以再縮小範圍；「篩選」按鈕上的數字是目前生效的篩選條件數
   - 點位多時可切換成「清單」檢視
5. **DO / AO 下控**：在右側下控面板搜尋並選擇點位，面板會顯示該點位在目前 Report 中的狀態值。DO 選「分 OFF / OPEN」或「合 ON / CLOSE」，AO 輸入目標值；interlock-check、synchro-check、Test 在「進階選項」中（各選項附有說明）。按「下控…」後會跳出確認視窗（點位、動作、ctlModel、Check / Test、設備 IP），確認後才送出，按 Esc 取消。依 CID 的 ctlModel 自動走 direct / SBO、normal / enhanced security；結果與失敗診斷可以選取複製，並記錄在「下控紀錄」。

篩選規則：輸入框以空白分隔多個關鍵字時需全部符合，支援 `*`、`?` 萬用字元；關鍵字標籤之間為「或」。標籤儲存在 `%AppData%\CidSxout\keywords.json`（Linux 為 `~/.config/CidSxout/keywords.json`）。

### 下控失敗時

下控結果會顯示失敗的階段（Select / Operate / CommandTermination）與設備回報的 `LastApplError`。設備端找不到控制物件時，會再附上診斷：

- 設備上是否有該 LD；沒有時列出設備實際的 LD 名稱（多半是 CID 與設備不一致，可改用「從設備下載 CID」）
- `ctlModel`（FC=CF）能否讀取
- CO 底下是否有 `Oper`，以及 `Oper` 是否缺少 `ctlVal` / `T`

常見的拒絕原因（`addCause`）：`Blocked-by-interlocking`（聯鎖不允許）、`Blocked-by-synchrocheck`（同步條件不成立）、`Blocked-by-Mode`（設備模式與 Test 旗標不符，正常運轉時不要勾 Test）。

## 更新紀錄

### v1.2.0

- **DO / AO 下控**：依 CID 的 ctlModel 自動走 direct / SBO、normal / enhanced security，下控前必須確認
- **從設備下載 CID**：透過 MMS 檔案服務下載設備上的 CID 並自動載入
- **支援 ED1 / ED2 / ED2.1**，以及 Ed2 LDevice 的 `ldName`（functional naming）
- **下控失敗診斷**：找不到控制物件時說明原因（LD、ctlModel、Oper 結構）
- **介面改版**：一列式設定列、LD → LN → DO 樹狀導覽、卡片 / 清單檢視、數值變化高亮、右側下控面板與確認視窗、下控紀錄
- 可把 CID 拖到程式圖示上直接開啟

### v1.1.0

- CID 離線展開 Report 點位、DA / 關鍵字篩選、非同步連線與逾時取消
- 多平台安裝檔（Windows x64 / ARM64、Linux x64 / ARM64）

## 開發

需要 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)。

`Iec61850.Manager` 是自有套件，放在 GitHub Packages（private）。新電腦第一次建置前，先用具 `read:packages` 權限的 GitHub token 設定認證（只需一次，存在使用者層級設定，不會進 repo）：

```bash
dotnet nuget add source https://nuget.pkg.github.com/denny90131/index.json \
  --name github --username <GitHub 帳號> --password <token> --store-password-in-clear-text
```

```bash
dotnet build   # 建置
dotnet run     # 執行
```

| 技術 | 版本 |
|---|---|
| .NET / C# | `net10.0` |
| UI | Avalonia 12.1.2（Fluent Theme）+ CommunityToolkit.Mvvm 8.4.2 |
| IEC 61850 通訊 | `Iec61850.Manager` 2.1.2（`iec61850dotnet` 1.6.2，libiec61850 的 .NET 包裝） |

目錄架構與開發規範見 [CLAUDE.md](CLAUDE.md)。

### 圖示

原始檔為 [`branding/icon.svg`](branding/icon.svg)。修改後重新產生 PNG 與 ICO：

```bash
cd branding
dotnet run IconGen.cs -- icon.svg out
```

再把 `out/AppIcon.ico` 複製到 `Assets/`、`out/icon-256.png` 複製到 `branding/`。

## 發版流程

安裝檔由 GitHub Actions（[`.github/workflows/installers.yml`](.github/workflows/installers.yml)）自動產生，每個平台都會發佈、打包，並在 x64 上實際安裝與啟動測試。

| 時機 | 產出 | 版本號 | 取得方式 |
|---|---|---|---|
| 開 PR 到 `main` | 測試安裝檔 | `0.0.0-pr.<PR 編號>.<執行次數>` | PR 的 Checks → 該次執行 → **Artifacts**（保留 14 天） |
| 推送 Tag `vX.Y.Z` | 正式安裝檔 | `X.Y.Z` | 自動建立 GitHub Release |
| 推送 Tag `vX.Y.Z-rc.N` 等 | 預覽版安裝檔 | `X.Y.Z-rc.N` | 建立標示為 Pre-release 的 Release |

發布正式版：

```bash
git checkout main && git pull
git tag v1.2.0
git push origin v1.2.0
```

## 第三方元件與授權

- [libiec61850](https://github.com/mz-automation/libiec61850)（MZ Automation）：**GPLv3** 雙重授權（亦提供商業授權）。安裝檔內附其原生程式庫。目前使用的 `iec61850dotnet` 是非官方重新編譯的套件，若要對外散布本程式，請先確認授權條件。
- [Avalonia](https://github.com/AvaloniaUI/Avalonia)：MIT
- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet)：MIT
