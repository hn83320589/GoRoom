# GoRoom 系統分析

> 狀態：已定案（2026-12-27）

## 1. 對局狀態機

```mermaid
stateDiagram-v2
    [*] --> Playing: 約局被接受
    Playing --> Playing: 落子／單次虛手／同意悔棋
    Playing --> Scoring: 連續兩次虛手
    Scoring --> Scoring: 更動死子標記（雙方確認取消）／單方確認
    Scoring --> Playing: 任一方選擇繼續對局
    Scoring --> Finished: 雙方確認，數子
    Playing --> Finished: 認輸／超時／斷線滿 3 分鐘／雙方同時斷線滿 3 分鐘（無勝負）
    Scoring --> Finished: 認輸／斷線滿 3 分鐘
    Finished --> [*]
```

約局：`Pending → Accepted | Declined | Expired（60 秒）| Cancelled`。約局只存在記憶體，伺服器重啟即失效。

## 2. 領域模型

```mermaid
classDiagram
    class Match {
      +Phase phase
      +long Revision
      +long TurnId
      +long MarksVersion
      +Play() Pass() Resign()
      +RequestUndo() RespondUndo()
      +ToggleDead() Confirm() Resume()
      +SetConnected() 連線狀態
      +Settle() 結算逾時
      +UntilNextDeadline()
      +Export() Restore() 保存與恢復
    }
    class GoGame { +規則判定與悔棋 }
    class Board { +ChainAt() +EveryChainHasLiberty() }
    class PositionHistory { +Contains() +Push() +Pop() }
    class PlayerClock { +After(elapsed) +Read(elapsed) }
    class AreaScorer
    class SgfWriter
    Match *-- GoGame
    GoGame *-- Board
    GoGame *-- PositionHistory
    Match *-- PlayerClock : 雙方各一
    Match ..> AreaScorer
    SgfWriter ..> Match : 設定、手順與結果
```

`Match` 是唯一能改變對局狀態的入口，為純粹的 C# 物件，不認識 SignalR 與資料庫。

## 3. 規則引擎

**落子判定順序**：對局階段 → 是否輪到 → 座標範圍 → 已有棋子 → 試放並提掉對方無氣的棋串 → 自己仍無氣則為禁入點 → 結果盤面曾出現則為全局同形。必須**先提子再算己方的氣**，「看似禁入但可提子」才會正確。

**氣**：從一子出發走訪相連同色棋子，收集相鄰空點，以集合去除重複。

**全局同形**：每個盤面算 64-bit Zobrist 雜湊，用來快速篩選；雜湊相同時再**逐點比對盤面**，因此不會因碰撞而誤判。歷史包含初始盤面（含讓子）。虛手不檢查也不新增紀錄。悔棋時移除對應紀錄。

**計分**：移除死子後，對每塊相連空點找出相鄰的顏色，只碰到一色才計入該方。雙活的共用氣同時碰到黑白，自然不計。白方加貼目，讓子不另還子。

## 4. 棋鐘

每回合只保存「基本時間、剩餘讀秒次數、本回合已耗時」。結算為純函式：

```text
若 耗時 < 基本時間：基本時間 -= 耗時，結束
溢出 = 耗時 - 基本時間；基本時間 = 0
剩餘次數 -= floor(溢出 / 每次讀秒)
剩餘次數 <= 0 → 超時負
```

- 當次未滿的讀秒在換手時捨棄，等同「重新計算」。
- 本回合截止點 = 基本時間 + 次數 × 每次讀秒。
- 同一程序內以 `TimeProvider.GetTimestamp()` 計算經過時間，不受系統校時影響。

**逾時不依賴計時器準時**：每個操作處理前都先以目前時間結算。若截止點已過，即使計時器尚未觸發，這一手也會被拒絕並判超時。多個截止點（棋鐘、黑方斷線、白方斷線）同時過期時，取**最早的截止點**決定結果，而不是取先被處理的那個。

## 5. 關鍵流程

### 5.1 落子與重送

```mermaid
sequenceDiagram
    participant C as 對局者
    participant H as GoHub
    participant A as GameRoom（鎖內逐一處理）
    participant D as SQLite
    participant O as 對手與觀戰者
    C->>H: Play(gameId, requestId, turnId, point)
    H->>A: 取得鎖
    A->>A: requestId 已成功處理過？是則直接回報成功
    A->>A: 結算時間 → 驗證身分與 turnId → 規則判定
    A->>D: 同一交易寫入手順、狀態、requestId
    A-->>C: 結果
    A-)O: GameChanged（revision）
```

先寫入再回應，所以玩家看到成功的那一手，重啟後一定還在。

三個版本號各有用途，不能共用一個：

| 版本號 | 何時增加 | 用途 |
|---|---|---|
| `revision` | 任何公開變動，含斷線通知；**悔棋申請除外**，否則觀戰者能從跳號得知 | 前端發現漏訊息時，重新取得快照 |
| `turnId` | 落子、虛手、悔棋、繼續對局 | 拒絕過期的落子。若用 revision，對手剛好斷線就會讓合法的一手被拒絕 |
| `marksVersion` | 死子標記變動 | 拒絕針對舊標記的確認 |

### 5.2 斷線與重連

1. 該使用者最後一條連線中斷 → 記錄起點、排定 3 分鐘截止點、通知對手。
2. 任何一條新連線建立 → 清除紀錄、通知對手。
3. 前端呼叫 `JoinGame` 取得快照：盤面、手順、提子數、剩餘時間、階段、死子標記、確認狀態；若為對局者，另含待回應的悔棋申請。

### 5.3 伺服器重啟

- 每次變動都存檔；另外**每秒**以單一交易記錄所有對局的「本回合已耗時、雙方已斷線時間」。
- 只存**經過的時間量**，不存「開始時刻」，停機時間因此天然不會被計入。
- 正常關閉時先凍結對局並存下精確值，再切斷連線；強制終止則使用最後一次的每秒紀錄。
- 啟動時載入進行中的對局、重放手順重建盤面與同形歷史，再從存下的時間量續走。雙方先視為斷線，並接續停機前已累計的斷線時間。

## 6. 資料模型

```mermaid
erDiagram
    Users ||--o{ Games : "執黑／執白"
    Games ||--o{ Moves : 手順
    Games ||--o{ ProcessedRequests : 去重
    Users {
      int Id PK
      string UserName UK
      string DisplayName
      string PasswordHash
    }
    Games {
      guid Id PK
      int BlackUserId FK
      int WhiteUserId FK
      int BoardSize
      int Handicap "貼目由此推得"
      TimeSpan MainTime "另有 Periods、PeriodTime"
      DateTime StartedAt "另有 EndedAt"
      string Phase
      long Revision "另有 TurnId、MarksVersion"
      int ResumedAtMove
      TimeSpan TurnElapsed "本回合已耗時"
      TimeSpan BlackMainLeft "雙方各有剩餘時間與次數"
      TimeSpan BlackDisconnected "雙方各有已斷線時間，在線為 null"
      string DeadStones "另有雙方確認狀態"
      string PendingUndoBy "另有雙方上次申請悔棋的回合"
      string Winner "另有 EndReason、Margin、雙方面積"
    }
    Moves {
      guid GameId PK
      int Number PK
      string Color
      int Point "虛手為 null"
      string Captured
    }
    ProcessedRequests {
      guid GameId PK
      int UserId PK
      guid RequestId PK
    }
```

- 悔棋會刪除 `Moves`，但**保留** `ProcessedRequests`，否則延遲抵達的重送會把已悔掉的一手再下一次。
- `ProcessedRequests` 只記錄成功的操作。被拒絕的操作重送時會重新判定，不會有副作用。
- `Moves.Captured` 記錄每手提掉的點。重播時前端只做增減，不必在 TypeScript 重寫一份規則。

## 7. SignalR 介面（單一 Hub：`/hubs/go`）

| 用戶端呼叫 | 重點參數 |
|---|---|
| `GetSession`／`JoinLobby`／`LeaveLobby` | 個人狀態與大廳快照 |
| `SendInvite`／`RespondInvite`／`CancelInvite` | 對象、棋盤、時限、黑白、讓子 |
| `JoinGame`／`LeaveGame` | 回傳依身分區分的快照 |
| `Play`／`Pass` | `requestId`、`turnId` |
| `RequestUndo`／`RespondUndo` | `requestId` |
| `ToggleDead`／`ConfirmScore`／`ResumePlay` | `requestId`；確認時附 `marksVersion` |
| `Resign` | `requestId` |

| 伺服器推送 | 對象 |
|---|---|
| `LobbyChanged` | 停留在大廳的社員 |
| `InvitesChanged`／`InviteClosed` | 約局雙方 |
| `GameStarted` | 對局雙方 |
| `GameChanged` | 對局者與觀戰者 |
| `UndoChanged` | **僅對局者群組** |

- 對局的公開變動只用 `GameChanged` 一種訊息，附上變動後的完整狀態（手順只附新的一手）。原本規劃為每種變動各一個訊息，實作時合併，因為前端的處理方式完全相同，種類越多越容易漏掉其中一種。
- 棋鐘不逐秒推送。狀態改變時附上剩餘時間，由前端自行倒數顯示，勝負仍由伺服器判定。
- 錯誤以代碼加中文訊息回傳，例如 `Occupied`／此處已有棋子、`Suicide`／禁入點、`Superko`／全局同形。

REST 只負責登入登出、已結束對局列表、棋譜與 SGF 下載。
