# GoRoom 圍棋社線上對弈室

[![CI](https://github.com/hn83320589/GoRoom/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/hn83320589/GoRoom/actions/workflows/ci.yml)

約 60 人的圍棋社，在聚會以外的日子用手機、平板或電腦下棋。伺服器負責規則、棋鐘與勝負，前端只負責顯示與操作。

- 後端：.NET 11、ASP.NET Core SignalR、EF Core 11 + SQLite
- 前端：Vue 3、TypeScript、Vite，棋盤以 SVG 自行繪製
- 測試：xUnit、`FakeTimeProvider`、Vitest，共 265 個

| 大廳 | 對局中 |
|---|---|
| ![大廳](docs/screenshots/lobby.png) | ![對局中](docs/screenshots/playing.png) |
| **點目** | **重播** |
| ![點目](docs/screenshots/scoring.png) | ![重播](docs/screenshots/replay.png) |

手機直向（先預覽、可微調，按下確認才落子）：

<img src="docs/screenshots/playing-phone.png" width="280" alt="手機對局畫面">

## 啟動

需要 [.NET SDK 11](https://dotnet.microsoft.com/download) 與 Node.js 22.12 以上，不需要 Docker 或另外安裝資料庫。在專案根目錄開兩個終端機：

```bash
dotnet run --project src/GoRoom.Server
```

```bash
npm --prefix web start
```

開啟 <http://localhost:5173>。第一次啟動會自動建立資料庫並放入範例資料。要在同一台電腦扮演兩位社員，請用兩個不同的瀏覽器，或加開無痕視窗。

### 範例帳號

密碼一律是 `goroom123`。

| 帳號 | 姓名 | 帳號 | 姓名 |
|---|---|---|---|
| `lin` | 林文雄 | `liu` | 劉怡君 |
| `chen` | 陳美惠 | `tsai` | 蔡正豪 |
| `wang` | 王志明 | `wu` | 吳秀琴 |
| `huang` | 黃淑芬 | `hsu` | 許家豪 |
| `chang` | 張建國 | `cheng` | 鄭雅文 |

另有 5 盤已結束的棋譜：數子決勝三盤（其中一盤 19 路讓 4 子）、超時與認輸各一盤。

### 其他指令

| 目的 | 指令 |
|---|---|
| 後端測試 | `dotnet test` |
| 前端測試 | `npm --prefix web test` |
| 前端建置（含型別檢查） | `npm --prefix web run build` |
| 新增 migration | `dotnet tool restore`，再執行 `dotnet ef migrations add <名稱> --project src/GoRoom.Server --output-dir Data/Migrations` |
| 重設資料 | 停止後端，刪除 `src/GoRoom.Server/.data` |

## 系統架構

```mermaid
flowchart LR
    subgraph Client[用戶端]
      Web[Vue 3 網頁]
      Bot[GoRoom.Bot]
    end
    subgraph Server[GoRoom.Server：單一程序]
      Rest[登入與棋譜 REST]
      Hub[GoHub]
      Lobby[LobbyService<br/>在線、約局、每人一盤]
      Room[GameRoom<br/>每盤一個鎖、一個截止計時器]
      Life[GameLifecycleService<br/>每秒記錄時間、關機凍結]
      Out[Outbox<br/>每盤一個推送佇列]
      Store[GameStore]
    end
    Engine[GoRoom.Engine<br/>規則、棋鐘、狀態機、計分、SGF]
    DB[(SQLite)]
    Web -- HTTP --> Rest --> DB
    Web -- WebSocket --> Hub
    Bot -- WebSocket --> Hub
    Hub --> Lobby --> Room
    Hub --> Room --> Engine
    Room --> Store --> DB
    Life --> Room
    Room --> Out -- 推送 --> Web
    Out -- 推送 --> Bot
```

進行中的對局以記憶體為準，但每次變動都**先寫入 SQLite，才回應與推送**。因此玩家看到成功的那一手，伺服器重啟後一定還在。同一盤的落子、逾時、斷線、悔棋都在同一個鎖內逐一處理，「同時發生」只剩下先後順序的問題。

| 專案 | 內容 |
|---|---|
| `src/GoRoom.Engine` | 規則、棋鐘、對局狀態機、計分、SGF。純 C#，有測試確保不參考 ASP.NET Core 與 EF Core |
| `src/GoRoom.Contracts` | 伺服器與機器人共用的訊息型別 |
| `src/GoRoom.Server` | SignalR Hub、大廳、對局室、EF Core、migration、範例資料 |
| `tools/GoRoom.Bot` | 壓力測試機器人 |
| `web` | 前端 |
| `tests` | 引擎測試、伺服器整合測試 |

### 對局狀態機

```mermaid
stateDiagram-v2
    [*] --> Playing: 約局被接受
    Playing --> Playing: 落子／單次虛手／同意悔棋
    Playing --> Scoring: 連續兩次虛手
    Scoring --> Scoring: 更動死子標記（雙方確認取消）／單方確認
    Scoring --> Playing: 任一方選擇繼續對局
    Playing --> Finished: 認輸／超時／斷線滿 3 分鐘
    Scoring --> Finished: 雙方確認後數子／認輸／斷線滿 3 分鐘
    Finished --> [*]
```

需求、分析與方案取捨的完整討論在 [docs/design](docs/design)。

## 規則引擎

落子依序檢查：對局階段 → 是否輪到 → 座標範圍 → 是否已有棋子 → 提子 → 禁入點 → 全局同形。被拒絕時回傳對應的原因。

**氣的計算**：從一顆棋子出發，走訪所有相連的同色棋子，把相鄰的空點放進集合。同一個空點與多顆棋子相鄰時只算一口氣。落子後**先提掉對方沒有氣的棋串，再檢查自己有沒有氣**，所以「看似沒有氣、但能提掉對方」的一手是合法的；提子後仍沒有氣才是禁入點。

**全局同形（Positional Superko）**：落子並提子之後的盤面，若曾在本局出現過（不論當時輪到誰），這一手就不合法。

- 每個盤面計算 64 位元 Zobrist 雜湊用來快速篩選，雜湊相同時再**逐點比對**，不會因為碰撞而誤判。
- 歷史包含開局盤面（讓子局為擺好讓子的盤面）。
- 虛手不受限制，也不新增紀錄。
- 悔棋時一併移除對應的紀錄，因此悔棋前被同形禁止的點會正確恢復。

**計分（數子法）**：移除死子後，每塊相連的空點只碰到一種顏色才算該方的地。雙活的公氣同時碰到黑白，自然不計入任何一方。互先白方貼 7.5 目，讓子局貼 0.5 目，讓子不另還子。

**如何確認引擎正確**：

- 窮舉 2 路與 3 路棋盤所有盤面，合法數為 57 與 12,675，與已知數值相同。
- 以固定種子進行 1,200 盤隨機對局，每一手都與另一份獨立撰寫、採用不同演算法的參考實作比對。比對的是**整個棋盤每一點能不能下**，不只是所下的那一點。

## 棋鐘

每個回合只保存三個值：剩餘基本時間、剩餘讀秒次數、本回合已經過的時間。需要時一次算出結果，不逐秒扣減，因此不受計時器誤差影響：

```text
經過時間 < 基本時間            → 基本時間減去經過時間
否則 用掉的次數 = ⌊(經過時間 − 基本時間) ÷ 每次讀秒⌋
     剩餘次數 ≤ 0              → 超時判負
     其餘                      → 未滿一次的部分捨棄（該次讀秒重新計算）
```

以基本 1 分鐘、讀秒 3 次、每次 30 秒，同一手思考的時間為例：

| 思考時間 | 結果 |
|---|---|
| 60 秒 | 進入讀秒，剩 3 次 |
| 89.999 秒 | 剩 3 次 |
| 90 秒 | 剛好用完一次，剩 2 次 |
| 119 秒 | 剩 2 次 |
| 149.999 秒 | 剩 1 次 |
| 150 秒 | 剛好用完最後一次，**超時判負** |

- 沒有人操作時，伺服器的截止計時器會到點判負，並推送給雙方與觀戰者。
- 勝負不依賴計時器是否準時。每個操作執行前都先結算時間，截止點一過，即使計時器尚未觸發，這一手也會被拒絕。
- 棋鐘與斷線的截止點都已過時，以**最早的截止點**決定結果。
- 點目時棋鐘停止，選擇「繼續對局」後從剩餘時間續走。
- 等待對方回應悔棋時棋鐘照走。悔棋後若仍輪到同一方，當次讀秒繼續倒數，不能靠悔棋重新計算。
- 全部使用 `TimeProvider`，測試以假時鐘前進，不等待真實時間。

## 斷線、重連與重啟

**斷線**：同一位社員的所有連線都中斷才算斷線，手機換平板不受影響。棋鐘照走；連續斷線滿 3 分鐘判負，2 分 59 秒內回來就能繼續。雙方各自計算。伺服器每 5 秒送一次心跳，15 秒沒有回應視為斷線。

**重連**：前端在 0、1、2 秒後重試，之後每 3 秒一次，不會放棄。連上後呼叫 `JoinGame` 取得完整快照：盤面、手順、提子數、剩餘時間、階段、死子標記、確認狀態與待回應的悔棋申請。手機從背景切回前景時會主動試探連線，不必等心跳逾時。

**重送**：每個操作都有 `requestId`。斷線時不知道上一手是否成功，前端會以相同編號重送；伺服器在寫入棋步的同一個交易內記錄編號，因此重複送達只執行一次。悔棋與重啟都不會清掉這份紀錄。

**保存失敗**：操作視為沒有發生，還原到先前狀態並請使用者重試。上線與離線沒有人會重試，所以每次排定計時器時都會比對紀錄與實際連線，不一致就在 1 秒內重新校正。

**重啟**：資料庫只記錄「經過多久」，不記錄「何時開始」，停機時間因此不會計入棋鐘與斷線時間。

- 正常關閉時，在切斷連線之前先凍結並保存精確時間。
- 強制終止時，使用每秒一次的時間紀錄，最多差 1 秒，且對玩家有利。
- 啟動時重放手順，重建盤面與同形歷史。恢復後棋鐘立即續走，雙方視為斷線並接續先前累計的斷線時間，等待連回。

雙方斷線時間完全相同（例如重啟後都沒有回來）時，題目沒有定義勝負，本專案判為無勝負，SGF 記為 `RE[Void]`。

## SignalR 訊息格式

唯一的 Hub 位於 `/hubs/go`，使用 JSON，以登入 Cookie 驗證。欄位為 camelCase，列舉為字串。座標 `point` = `y × 路數 + x`，由左上角起算，`null` 代表虛手。型別定義在 [`src/GoRoom.Contracts`](src/GoRoom.Contracts) 與 [`web/src/lib/types.ts`](web/src/lib/types.ts)。

### 用戶端呼叫

| 方法 | 參數 | 回傳 |
|---|---|---|
| `GetSession` | | `{ me, activeGameId, invites }` |
| `JoinLobby`／`LeaveLobby` | | 大廳快照 `{ members, games }`／無 |
| `SendInvite` | `toUserId, options` | `CommandResult` |
| `RespondInvite` | `inviteId, accept` | `CommandResult` |
| `CancelInvite` | `inviteId` | `CommandResult` |
| `JoinGame`／`LeaveGame` | `gameId` | `{ result, snapshot }`／無 |
| `Play` | `gameId, requestId, turnId, point` | `CommandResult` |
| `Pass` | `gameId, requestId, turnId` | `CommandResult` |
| `Resign`、`RequestUndo`、`ResumePlay` | `gameId, requestId` | `CommandResult` |
| `RespondUndo` | `gameId, requestId, accept` | `CommandResult` |
| `MarkDead` | `gameId, requestId, point, dead` | `CommandResult` |
| `ConfirmScore` | `gameId, requestId, marksVersion` | `CommandResult` |

`SendInvite` 的 `options`：

```json
{ "boardSize": 19, "handicap": 4, "color": "black",
  "time": { "mainSeconds": 600, "periods": 3, "periodSeconds": 30 } }
```

`CommandResult` 在被拒絕時附上代碼與說明：

```json
{ "ok": false, "code": "Superko", "message": "全局同形" }
```

### 伺服器推送

| 訊息 | 內容 | 對象 |
|---|---|---|
| `LobbyChanged` | 大廳快照，最多每 250 毫秒一次 | 停留在大廳的人 |
| `InvitesChanged` | 與自己有關的全部約局 | 約局雙方 |
| `InviteClosed` | 約局結束的原因 | 約局雙方 |
| `GameStarted` | `gameId` | 對局雙方 |
| `GameChanged` | 對局的公開變動 | 對局雙方與觀戰者 |
| `UndoChanged` | `{ gameId, pendingUndoBy, declined }` | **只有對局雙方** |

`GameChanged` 涵蓋落子、虛手、悔棋、點目、斷線與終局。收到後把手順截到 `moveCount`，有 `move` 時再加上這一手：

```json
{
  "gameId": "a7132143-…", "revision": 12, "moveCount": 9,
  "move": { "number": 9, "color": "black", "point": 40, "captured": [41] },
  "state": {
    "phase": "playing", "toPlay": "white", "turnId": 9, "marksVersion": 0,
    "black": { "clock": { "mainMs": 541200, "periods": 3, "periodLeftMs": 30000 },
               "captures": 1, "connected": true, "confirmed": false },
    "white": { "clock": { "mainMs": 0, "periods": 2, "periodLeftMs": 30000 },
               "captures": 0, "connected": true, "confirmed": false },
    "deadStones": [], "score": null, "result": null
  }
}
```

棋鐘不逐秒推送。每則訊息附上當下的剩餘時間，由前端自行倒數顯示。三個版本號各有用途：

| 欄位 | 何時增加 | 用途 |
|---|---|---|
| `revision` | 任何公開變動 | 前端發現跳號代表漏了訊息，重新取得快照 |
| `turnId` | 落子、虛手、悔棋、繼續對局 | 拒絕依舊盤面送出的一手 |
| `marksVersion` | 死子標記更動 | 拒絕針對舊標記的確認 |

悔棋申請不會增加 `revision`，觀戰者因此無法從跳號推測有人申請悔棋。

REST 只用於登入（`/api/auth/login`、`logout`、`me`）與棋譜（`/api/games`、`/api/games/{id}`、`/api/games/{id}/sgf`）。

**登入保護**：同一帳號 5 分鐘內失敗 5 次就暫停登入，回應 429 與 `Retry-After`，到期前即使密碼正確也不受理；登入成功則重新計算。不存在的帳號也計算次數，並以相同強度計算一次密碼雜湊，因此從回應內容、次數限制或回應時間都分不出帳號是否存在。

## 壓力測試

機器人與社員走相同的登入與 SignalR 路徑，並以本地引擎獨立維護盤面，結束時與伺服器比對。每次輪到自己時有 10% 機率斷線，其中約一半刻意在送出之後、收到回應之前斷線，再以相同的 `requestId` 重送。

```bash
dotnet run -c Release --project src/GoRoom.Server -- --urls http://localhost:5090 --Storage:Directory=.data-bots --Seed:Bots=100
```

```bash
dotnet run -c Release --project tools/GoRoom.Bot -- --url http://localhost:5090 --games 50 --drop 0.1
```

2026-12-27 的結果。環境為 Apple M4 Pro（12 核心）、macOS 27.3，伺服器與機器人在同一台電腦：

| | 每手思考 0–200 毫秒 | 完全不思考（`--think 0 --seed 2`） |
|---|---|---|
| 完成局數 | 50／50 | 50／50 |
| 錯誤數 | 0 | 0 |
| 雙方與伺服器盤面一致 | 是 | 是 |
| 總手數 | 5,446 | 5,623 |
| 斷線重連（其中送出後斷線並重送） | 551 次（266 次） | 549 次（270 次） |
| 落子延遲：送出到收到回應 | 中位數 0.8、**P95 2.1 毫秒** | 中位數 12.1、**P95 19.8 毫秒** |
| 落子延遲：送出到對手收到 | 中位數 0.8、**P95 9.2 毫秒** | 中位數 12.4、**P95 20.7 毫秒** |

延遲不含真實網路的傳輸時間。

## SGF 相容性

以 GNU Go 3.8 與 Python 套件 sgfmill 載入全部 5 盤範例棋譜。棋盤大小、貼目、讓子、手數、終局盤面都與系統一致；把棋士改名為 `林]文\雄` 與 `陳[美;惠]\` 後匯出，檔案仍可開啟，名稱也能正確讀回。

## 已知限制

- 只支援單一伺服器程序，進行中的對局狀態在記憶體內，不能水平擴充。
- 本專案以開發模式啟動前端，沒有附正式環境的部署設定。對外開放前需要加上 HTTPS。
- 沒有註冊、改密碼功能。
- 登入次數以帳號計算，不看 IP：社員常在同一個網路，經過代理時也會是同一個 IP，容易一起被擋。代價是有人故意輸錯密碼時，該帳號會暫時無法登入（已登入的裝置不受影響），也擋不住拿同一組密碼嘗試許多帳號。次數只存在記憶體，伺服器重啟後重新計算。
- 登入 Cookie 的加密金鑰以明文存放在 `.data/keys`，啟動時會有一則對應的警告。請限制該目錄的存取權限。
- 關閉網頁會立即偵測為斷線；訊號突然消失則要等心跳逾時，最多約晚 15 秒才開始計算 3 分鐘。
- 伺服器重啟後棋鐘立即續走，沒有緩衝時間，而前端最久 3 秒才重試一次連線。最後一次讀秒只剩兩三秒的人，可能還沒連上就超時。
- 資料庫持續無法寫入時，棋鐘與斷線時間仍會繼續計算。若有人在這段期間連回，而寫入直到原本的 3 分鐘期限過後才恢復，仍會判斷線負。
- 未回應的約局只存在記憶體，伺服器重啟後失效。
- 點目沒有時限。對方在線但遲遲不確認時，可選擇「繼續對局」讓棋鐘重新走動。
- 死子由雙方自行標記，系統不判斷死活。
- 規則採數子法與全局同形禁止，與日本規則的數目法結果可能相差一目。

## 授權

[MIT](LICENSE)
