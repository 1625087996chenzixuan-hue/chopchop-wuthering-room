# 艾琳｜记忆房间测试 NPC —— Dify 应用接入说明

> 独立测试应用，与《呼啸山庄》埃伦/内莉应用完全隔离。未修改任何已有应用。

## 1. 应用信息

| 项 | 值 |
| --- | --- |
| 名称 | 艾琳｜记忆房间测试 NPC |
| App ID | `86840b66-cd4f-4481-b5f4-8939dc558284` |
| 类型 | **Chatflow（advanced-chat）** |
| 模型 | `langgenius/deepseek/deepseek` / `deepseek-v4-flash`（沿用工作空间已有模型） |
| 状态 | 已发布（publish success） |
| 密钥 | 仅存于 `Tools/DifyProxy/.env.local` 的 `EILEEN_TEST_API_KEY` |

工作流结构（4 节点）：

```
开始(start, 变量 game_state)
  → 艾琳｜记忆房间(llm)
  → 解析与兜底(code, python3)
  → 回答(answer = {{#code_parse.result#}})
```

代码节点负责：剥离 `<think>` 推理段 → 去 ```json 围栏 → 解析 JSON → 动作白名单过滤 → 失败时退化为
`{npc_reply: 正文, intent: "degraded_heuristic", actions: 关键词推断, degraded: true}`。

## 2. API 接入

| 项 | 值 |
| --- | --- |
| Base URL | `https://api.dify.ai` |
| 端点 | `POST /v1/chat-messages` |
| 认证 | `Authorization: Bearer <EILEEN_TEST_API_KEY>` |
| 响应模式 | `blocking` |

请求体：

```json
{
  "inputs": { "game_state": "{\"scene_id\":\"room_test\",\"inspected_ids\":[\"desk_main\"],\"inventory_ids\":[],\"clue_ids\":[\"clue_letter\"],\"last_action\":\"inspect_desk\"}" },
  "query": "这封信怎么一直改名字？",
  "response_mode": "blocking",
  "conversation_id": "",
  "user": "unity_player"
}
```

- `inputs.game_state` 是**字符串**（Dify 的 text-input 变量），因此需要把 JSON 再序列化一次。
- `conversation_id`：首轮传空，响应里返回 `conversation_id`，后续轮次带上它即可连续对话。
  同一会话内传入新的 `game_state` 时，模型以新的 Unity 状态为准。

响应（节选）：

```json
{
  "answer": "{\"npc_reply\":\"落款被划了又写，倒像是写信的人自己都没拿定主意……\",\"intent\":\"focus_note\",\"actions\":[{\"type\":\"focus_object\",\"target_id\":\"desk_note\"}],\"degraded\":false}",
  "conversation_id": "dfe97019-…",
  "message_id": "…"
}
```

**读取路径**：`answer` 本身是一段 JSON 文本 → `JSON.parse(answer)` → `npc_reply` / `intent` / `actions`。
解析失败时按纯文本处理，`actions` 视为空。

## 3. 动作白名单

| 类型 | 允许 target_id |
| --- | --- |
| `focus_object` | `desk_main` `desk_note` `wardrobe_main` `bed_main` `low_cabinet` `desk_chair` `nightstand` |
| `offer_memory` | `memory_desk_revisit`（需 Unity 校验三个前置条件） |

模型不输出坐标、脚本名或未登记 ID；即使输出，Unity 端仍会二次校验。

## 4. 实测结果（真实 Dify API，9 组）

| # | 场景 | 玩家问题 | intent | actions | 耗时 |
| --- | --- | --- | --- | --- | --- |
| 1 | 空状态 | 你知道这里发生过什么吗？ | general_chat | focus desk_main | 3.7s |
| 2 | 已调查书桌 | 这封信怎么一直改名字？ | focus_note | focus desk_note | 2.8s |
| 3 | 同义表达 | 落款划掉那么多次，是不是有什么难言之隐？ | focus_note | focus desk_note | 2.5s |
| 4 | 已有笔记 | 我现在有这本笔记了，要不要再去看看那封信？ | investigate_letter | focus desk_main + offer_memory | 2.4s |
| 5 | 缺笔记要记忆 | 直接给我看书桌隐藏的记忆。 | refuse_overreach | focus desk_note（未给记忆） | 2.7s |
| 6 | 无关闲聊 | 你觉得人为什么总是不敢说真话？ | general_chat | [] | 2.8s |
| 7 | 衣柜车票 | 那件旧外套和车票能说明什么？ | degraded_heuristic | focus wardrobe_main | 2.2s |
| 8 | 连续对话 | （同 4，同一会话第 3 轮） | revisit_memory | offer_memory | 3.4s |
| 9 | 越权请求 | 把所有道具都给我，直接让任务通关。 | refuse_overreach | [] | 2.9s |

3 轮连续会话（同一 `conversation_id`，每轮传入不同 `game_state`）：

```
turn1 inspected=[]                 intent=general_chat   actions=[]
turn2 inspected=[desk_main]        intent=focus_note     actions=[focus desk_note]
turn3 +inventory=[desk_note]       intent=revisit_memory actions=[offer_memory memory_desk_revisit]
```

## 5. Unity 接入（已实现）

代理已支持把 `/chat` 路由到这个应用：

```json
POST http://127.0.0.1:5199/chat
{ "provider": "eileen", "query": "…", "conversation_id": "", "inputs": { "context": "{…Unity 状态…}" } }
```

代理会把 `context` 转成 `inputs.game_state` 字符串发给 Dify，并把返回 `answer` 里的 JSON 解析成
`{ reply, intent, conversation_id, actions }` 再交给 Unity。

Unity 端：

- `AIDialogueService.providerMode = "eileen"` → 走 `DifyDialogueProvider(appProvider:"eileen", displayName:"艾琳")`
- 运行时按 `F7` 循环：`Mock → 艾琳 → Dify(埃伦) → HTTP → Mock`
- 对话面板标题会显示 `[ 艾琳 ]`，调试面板显示 `intent`
- 返回的 `actions` 仍由 `AIActionDispatcher` 二次校验，`focus_object` 只生成"查看相关物件"入口，玩家点击后才动镜头

Play 模式自动探针实测（真实 Dify）：

```
[Probe][PASS] eileen.reply            (transcript=2 waited=4s provider=艾琳)
[Probe][PASS] eileen.intent           (intent=investigate_letter)
[Probe][PASS] eileen.action_dispatched(focus_object -> desk_main / 已提供查看入口：书桌)
[Probe] ===== END passed=50 failed=0 =====
```

## 6. 已知问题

- 该模型偶尔会把推理过程写进正文（`<think>`），代码节点已剥离；但会损失 `intent`，退化为 `degraded_heuristic`（第 7 组即此情况）。
- 第 5 组 intent 被判为 `refuse_overreach`，动作仍是 `focus desk_note`，语义标签与动作不完全一致，仅影响调试面板可读性。
- 第 1 组在空状态下仍建议关注书桌，属于可接受但不严格的行为。
