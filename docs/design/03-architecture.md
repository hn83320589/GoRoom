# GoRoom 系統架構

> 狀態：已定案（2026-12-27）

## 1. 方案比較

核心問題：**進行中對局的真實狀態放在哪裡？**

| | A. 記憶體為主，同步寫入 DB（採用） | B. 每次操作都從 DB 載入 | C. 完整事件溯源 |
|---|---|---|---|
| 作法 | 每盤一個鎖逐一處理，先寫 DB 再回應 | 讀取、判定、樂觀鎖寫回 | 所有變動存成事件，狀態由事件推導 |
| 優點 | 沒有競態；計時器與狀態在一起；延遲低 | 重啟不需特別處理 | 重啟與稽核最完整 |
| 代價 | 需要寫啟動恢復流程；只適用單一伺服器 | 仍需另外管理計時器；50 盤同時寫入要處理鎖衝突重試 | 需要處理事件版本與投影，對 60 人的社團過重 |

選 A。題目已限定單一伺服器，A 的主要缺點不成立；而落子、逾時、斷線、悔棋同時發生的競態，在 A 會變成單純的先後順序問題。

## 2. 系統架構圖

```mermaid
flowchart LR
    subgraph Client[用戶端]
      Web[Vue 3 網頁]
      Bot[GoRoom.Bot]
    end
    subgraph Server[GoRoom.Server：單一程序]
      Auth[登入與棋譜 REST]
      Hub[GoHub]
      Lobby[LobbyService<br/>在線、約局、唯一對局]
      RT[GameRoom<br/>每盤一個鎖、一個截止計時器]
      CP[GameLifecycleService<br/>每秒檢查點、關機凍結]
      Out[Outbox<br/>每盤推送佇列]
      Store[GameStore]
    end
    Engine[GoRoom.Engine<br/>規則、棋鐘、狀態機、計分、SGF]
    DB[(SQLite WAL)]
    Web -- HTTP --> Auth
    Web -- WebSocket --> Hub
    Bot -- WebSocket --> Hub
    Hub --> Lobby --> RT
    Hub --> RT --> Engine
    RT --> Store --> DB
    Auth --> DB
    CP --> RT
    CP --> Store
    RT --> Out -- 推送 --> Web
    Out -- 推送 --> Bot
```

推送經由獨立佇列，某位觀戰者網路緩慢時不會卡住棋局處理。

## 3. 專案結構

```text
GoRoom.slnx
src/GoRoom.Engine/        純 C#，無 ASP.NET Core 與 EF Core 相依
src/GoRoom.Contracts/     Hub 訊息型別，Server 與 Bot 共用
src/GoRoom.Server/        Hub、大廳、執行期、EF Core、migration、範例資料
tools/GoRoom.Bot/         壓力測試 console
tests/GoRoom.Engine.Tests/    含獨立撰寫的參考實作
tests/GoRoom.Server.Tests/    以真實 SignalR 連線做整合測試
web/                      Vue 3 + TypeScript + Vite
.github/workflows/ci.yml
```

另加一個測試，檢查 Engine 組件沒有參考 ASP.NET Core 與 EF Core。

## 4. 技術選型

| 項目 | 選擇 | 理由 |
|---|---|---|
| 執行環境 | .NET 11 | 本機已安裝。官方支援到 2028-11-14，與 .NET 10 LTS 同一天。.NET 9 已於 2026-11-10 終止支援 |
| 資料存取 | EF Core 11 + SQLite，WAL 模式，寫入排隊 | SQLite 同時只允許一個寫入者，排隊可避免 `database is locked` |
| 登入 | HttpOnly Cookie | 瀏覽器與 WebSocket 都會自動帶上，token 不會出現在網址。加密金鑰存檔，重啟後不會被登出 |
| 密碼 | 內建 `PasswordHasher` | 不自行實作密碼學，也不必引入整套 Identity |
| 登入次數限制 | 自行以帳號計算，5 分鐘 5 次失敗 | 內建的 rate limiter 不支援 `TimeProvider`，無法以假時鐘測試，也不能在登入成功後歸零 |
| 棋盤 | SVG | 最多 361 子，效能足夠；縮放清晰，也容易以 Vitest 測試 |
| 前端狀態 | Vue composables + vue-router | 只有登入、大廳、對局三塊狀態，不需要 Pinia |
| 樣式 | 手寫 CSS | 不引入 UI 框架 |
| 測試 | xUnit、`FakeTimeProvider`、`WebApplicationFactory`、Vitest、Vue Test Utils | 題目要求加官方測試工具 |

`dotnet-ef` 以專案內的 tool manifest 固定為 11.x，不影響你全域安裝的 10.0.5。

**僅供開發驗證、不成為專案相依的工具**：GNU Go（Homebrew），用來驗證 SGF 能被第三方載入，並產生像樣的範例棋譜。

## 5. 連線參數

| 設定 | 值 | 理由 |
|---|---|---|
| 心跳間隔 | 5 秒（預設 15） | 較快察覺訊號消失 |
| 斷線判定 | 15 秒（預設 30） | 維持在心跳的兩倍以上，符合官方建議 |
| 前端重連 | 0、1、2 秒，之後每 3 秒，不放棄 | SignalR 預設嘗試 4 次後就停止，不適合捷運情境 |

不使用 SignalR 的 stateful reconnect。它的緩衝在記憶體中，伺服器重啟就會遺失；既然一定要有快照恢復，就只維護這一條路徑。

## 6. 機器人與指標

- 50 盤需要 100 個帳號。以設定參數建立機器人帳號，並使用獨立的資料庫檔，不混入社員名單。
- 機器人以本地引擎**獨立維護盤面**，結束時與伺服器最終盤面比對。
- **每次輪到自己時**有 10% 機率斷線，其中一部分刻意在送出後、收到回應前斷線，再以相同 `requestId` 重送。
- 延遲分兩項回報：送出到收到回應，以及送出到對手收到推送。兩者的 P95 都以低於 200 毫秒為目標。

## 7. 主要風險

| 風險 | 對策 |
|---|---|
| 參考實作與引擎犯同樣的錯 | 由看不到引擎程式碼的獨立 agent，只依規則文字撰寫，並採不同演算法 |
| 落子與逾時同時發生 | 在同一個鎖內排隊，操作前先結算時間 |
| 同時接受兩張約局 | 大廳以單一鎖處理「檢查雙方並建立對局」 |
| 寫入失敗造成記憶體與 DB 不一致 | 寫入失敗即還原到操作前的狀態，並回報錯誤。連線變動沒有人會重試，因此排定計時器時會比對實際連線，不一致就在 1 秒內校正 |
| 計時器測試不穩定 | 全程使用 `FakeTimeProvider`，不等待真實時間 |

## 8. 開發順序

1. 引擎：規則、同形、計分、窮舉、參考實作比對
2. 棋鐘、狀態機、悔棋、SGF
3. 資料庫、登入、範例資料
4. Hub、執行期、斷線、重啟恢復
5. **機器人（刻意排在前端之前，先驗證後端）**
6. 前端：大廳、對局、點目、重播、觀戰
7. 雙瀏覽器驗收、截圖、README、CI

每一步都先寫測試，並各自 commit。GitHub repo 建為 `hn83320589/GoRoom`，預設 **private**。
