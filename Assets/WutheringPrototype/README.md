# 《雨夜》室内探索功能原型 V0.1

在 **Chop Chop (Unity Open Project #1)** 工程内部新增的独立白模测试场景，用于验证一条完整的基础玩法链路：

**第三人称探索 → 鼠标观察 → 点击调查 → 获得线索 → 查看笔记 → 与 NPC 交流 → 触发新记忆**

不包含正式美术、正式《呼啸山庄》剧情，也不改动任何原有 Chop Chop 关卡。

---

## 1. 位置

| 内容 | 路径 |
| --- | --- |
| 测试场景 | `Assets/WutheringPrototype/Scenes/Room_Exploration_Test.unity` |
| 房间数据库（可编辑） | `Assets/WutheringPrototype/Data/RoomDatabase.asset` |
| 家具预制体 | `Assets/WutheringPrototype/Prefabs/*.prefab` |
| 材质 | `Assets/WutheringPrototype/Materials/*.mat` |
| 脚本 | `Assets/WutheringPrototype/Scripts/**` |

场景已加入 Build Settings（排在 `Initialization.unity` 之后），不影响原工程启动场景。

## 2. 启动方式

1. 用 Unity **2022.3.62f3** 打开 `D:\unity\ChopChop_WutheringRoom`（工程根目录，直接就是 Unity 工程，不再是子目录）
2. 打开 `Assets/WutheringPrototype/Scenes/Room_Exploration_Test.unity`
3. 点 Play

## 3. 操作

| 操作 | 键位 |
| --- | --- |
| 移动 | `WASD` |
| 旋转镜头 | 按住鼠标右键拖动 |
| 缩放镜头 | 鼠标滚轮 |
| 调查 / 交谈 | 鼠标左键点击物件或 NPC |
| 退出观察 / 对话 / 笔记 | `Esc` |
| 打开调查笔记 | `Tab` |
| 打开背包 | `B` |
| 恢复默认镜头 | `F` |
| 导出调查状态 JSON | `F8`（写入 `Application.persistentDataPath/wuthering_prototype_state.json`） |
| 切换 AI 提供方 Mock/HTTP | `F7` |

## 4. 结构约定（替换美术时不需要改代码）

家具预制体统一为：

```
InteractableRoot            <- Interactable 组件 + BoxCollider + InteractionPoint
└─ VisualModel              <- 只用基础几何体拼的白模，替换模型只动这里
```

- `Interactable.entryId` 指向数据库里的条目，**交互逻辑只认 id，不认模型名**。
- 替换模型：删掉 `VisualModel` 下的子物体，放入新模型，把 `Interactable.highlightRenderers` 重新指向新 Renderer 即可；必要时调整 `BoxCollider` 与 `InteractionPoint`。
- 固定家具不提供拖拽/摆放，避免引入装修玩法。

## 5. 数据驱动

`RoomDatabase.asset` 内含三张表：

- **entries**：物件 id、显示名、调查说明、线索 id/文本、拾取道具 id、记忆文本
- **items**：道具 id、名称、说明、图标字符（`iconGlyph`）与颜色
- **events**：触发条件（需要调查的物件 / 道具 / 线索 / 对话次数）与效果（目标文本、记忆字幕、解锁线索）

改文案、加物件、加事件都只需要改这个资产；脚本无需改动。

## 6. 事件系统

`InvestigationEventService` 在每次状态变化后评估 `events` 中的规则，条件满足即触发：

```csharp
事件效果 = 更新当前目标 + 解锁线索 + 显示记忆字幕 + 记录 eventId
```

当前内置两条：

1. `event_memory_first`：调查书桌 + 拾取笔记本 + 有 `clue_letter` + 与 NPC 对话 ≥1 次 → 触发「记忆片段 · 雨夜」
2. `event_room_surveyed`：调查床、衣柜、矮柜 → 解锁「房间被人刻意整理过」

## 7. AI 对话接口

```
AIDialogueService
 ├─ IAIDialogueProvider
 │   ├─ MockAIDialogueProvider   （默认，离线可跑）
 │   └─ HttpAIDialogueProvider   （Unity -> 本地安全代理 -> Dify）
 ├─ SessionId（每次打开对话生成）
 ├─ 超时（20s）/ 取消 / 失败回退到 Mock 文案
 └─ ApplyFocusResource(id)      （白名单校验）
```

- **客户端不含任何 API Key**；HTTP 模式只配置本地代理地址（默认 `http://127.0.0.1:56789/mcp`）。
- 请求体包含结构化调查状态：`scene_id / focus_entry_id / objective / npc_entry_id / investigation{ investigatedEntries, discoveredClues, inventoryItems, firedEvents, npcTalkCount, lastMemoryId }`。
- AI 返回的 `focus_object` 必须满足：① 在数据库中存在 ② 玩家已调查过；否则忽略并提示。AI 不能凭空创建事实或跳过任务条件。

接入 Dify 时只需实现一个返回 `{ "reply": "...", "focus_object": "desk_note" }` 的本地代理，把 `AIDialogueService.providerMode` 设为 `http`（或运行时按 `F7`）。

## 8. 复用与新增

- **未改动**任何 Chop Chop 原有脚本、场景、预制体、ProjectSettings 与 Packages。
- Chop Chop 的角色控制器是「SO 状态机 + Animator + Cinemachine + InputReader」的强耦合方案，无法直接放进白模房间独立运行；因此本原型新增了一套最小化的 `ExplorationPlayer`（CharacterController + 新输入系统），并在新的 `WutheringPrototype` 目录内自成体系。
- 输入使用工程已有的 **Input System** 包（工程为 Input System only），未启用旧版 Input Manager。

## 9. 自动化验证

`PlayModeProbe` 在检测到 `Application.persistentDataPath/proto_probe.flag`（或启动参数 `-protoProbe`）时自动执行 27 项断言，输出 `[Probe][PASS]/[FAIL]` 到 Console。

```powershell
# 触发一次自动验证
New-Item -ItemType File -Force "$env:USERPROFILE\AppData\LocalLow\Unity Technologies\Chop Chop\proto_probe.flag"
```

编辑器内也可用 `Temp/run_play.trigger` / `Temp/stop_play.trigger` 文件驱动 Play 模式（见 `PlayModeTrigger.cs`）。

## 10. 已知限制

- 全部为白模几何体，无正式材质/贴图/灯光设计。
- 角色为胶囊占位，无行走动画（用轻微位移起伏代替）。
- 背包为一维列表，未做格子/拖拽/丢弃。
- AI 目前为 Mock；HTTP 通道已实现但本机无可用代理，未验证真实 Dify 往返。
- 相机为简单的跟随 + 房间边界夹取，未做遮挡射线避让（用墙体淡出代替）。

---

## 11. AI 空间联动实验《被划掉的名字》V0.1

目标：玩家自然语言提问 → AI 理解调查意图 → Unity 关联物件/调整镜头 → 玩家重新调查 → 出现新记忆。

### 新增文件（与原有系统解耦）

| 文件 | 作用 |
| --- | --- |
| `Scripts/AI/AIActionProtocol.cs` | 动作协议：`focus_object` / `suggest_memory` / `none`，上下文结构 `AIContext` |
| `Scripts/AI/AIActionDispatcher.cs` | 唯一把 AI 建议变成游戏动作的地方，负责白名单与前置条件校验 |
| `Scripts/AI/MemoryResourceRegistry.cs` | 记忆资源注册表：可用性判定、锚定物件、播放与记录 |
| `Scripts/AI/InvestigationContextBuilder.cs` | 从真实游戏状态生成结构化上下文 |
| `Scripts/AI/DifyDialogueProvider.cs` | 只连本地代理，不直连 Dify |
| `Scripts/UI/AIExperimentDebugPanel.cs` | F9 调试面板：问题 / 状态 / 意图 / 执行结果 / 拒绝原因 |
| `Tools/DifyProxy/server.js` | 本地安全代理（Node，无依赖），持有 API Key，做意图解析 |
| `Tools/DifyProxy/.env.example` | 只有占位值的配置模板 |

修改：`PrototypeRoomDatabase`（新增 `memories` 表）、`PrototypeGameState`（viewedMemories / lastAction）、
`AIDialogueContracts`（actions / conversationId）、`AIDialogueProviders`（Mock 返回动作、HTTP 兼容）、
`AIDialogueService`（dify 模式、会话 ID、动作分发）、`PrototypeUI`（模式徽标、记忆入口按钮）、
`OrbitCameraRig`（`FocusBriefly`）、`PrototypeBootstrap`、`PlayModeProbe`、`Editor/RoomSceneBuilder`。

**未修改**原有两条事件的触发条件（`event_memory_first` / `event_room_surveyed`），新实验使用独立事件 `event_memory_revisit`。

### 记忆资源

`memory_desk_revisit`（笔记本的页角）：锚定 `desk_main`，需要已调查 `desk_main` + `desk_note`、
持有 `item_notebook`、拥有 `clue_letter`。视为虚构测试内容，字幕末尾会标注"不属于原著"。

### 启动代理

当前接入的 Dify 应用是 **Chatflow（对话型）**：`GET /v1/parameters` 返回 `opening_statement`
与 `suggested_questions`，因此走 `POST /v1/chat-messages`，并用 `conversation_id` 保持连续对话。

> 踩坑记录：Dify 应用 URL 里的 `/workflow` 只是编排画布，**不代表应用类型**。
> 判断依据是 `/v1/parameters`：有 `opening_statement` 的是对话型，只有 `user_input_form` 的才是 Workflow。

该应用没有自定义输入变量（`user_input_form: []`），所以代理把调查状态作为**受控上下文**
拼进 query 前缀再发给 NPC，不污染原有的人物设定与事实库。

```powershell
cd D:\unity\ChopChop_WutheringRoom\Tools\DifyProxy
node server.js          # 有 .env.local 里的 key 时直连 Dify，否则自动 mock
```

接真实 Dify：把 `.env.example` 复制成 **`.env.local`**（已被 .gitignore 忽略），填：

```
DIFY_APP_TYPE=workflow
DIFY_BASE_URL=https://api.dify.ai
DIFY_API_KEY=app-xxxx
DIFY_INPUT_QUERY=query
DIFY_INPUT_CONTEXT=context
```

代理启动时会自动读 `.env.local`；**Key 只存在于代理进程，Unity 端和仓库都看不到**。
变量名要和 Dify 编排里的输入变量一致，启动后可用 `GET http://127.0.0.1:5199/params`
查询该应用真实的输入变量表。

Unity 端：`PrototypeSystems > AIDialogueService` 的 `difyEndpoint` 默认 `http://127.0.0.1:5199/chat`，
运行时按 `F7` 在 Mock / 艾琳 / Dify(内莉) / HTTP 之间切换。

`PrototypeBootstrap.defaultProviderMode` 默认 `eileen`：进入场景即连《艾琳｜记忆房间测试 NPC》，
断网或被拒绝时自动回退到本地 Mock 文案，不影响继续试玩。

### 白名单

- 物件：`desk_main`、`desk_note`、`wardrobe_main`
- 记忆：`memory_desk_revisit`
- 其他 id、脚本名、坐标一律拒绝，并在调试面板记录原因
