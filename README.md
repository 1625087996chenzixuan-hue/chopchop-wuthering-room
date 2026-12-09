# Chop Chop + 《雨夜》室内探索原型

《呼啸山庄》室内探索玩法原型，开发于 **Chop Chop (Unity Open Project #1)** 工程内，Unity **2022.3.62f3**。

包含一条基础玩法链路：

**第三人称探索 → 鼠标观察 → 点击调查 → 获得线索 → 查看笔记 → 与 NPC 交流 → 触发新记忆**

## 仓库内容

| 路径 | 说明 |
| --- | --- |
| `Assets/WutheringPrototype/` | 场景、脚本、预制体、材质、房间数据库、UI |
| `Tools/DifyProxy/` | 本地 Dify 代理（凭据放 `.env.local`，不入库） |
| `Packages/` `ProjectSettings/` | 工程配置（URP） |

## 重要：不包含 Chop Chop 原版美术/音频

`Chop Chop` 原工程的模型、贴图、音频（约 1.8GB）**没有**放进本仓库：

- GitHub 单文件上限 100MB、仓库软上限 1GB，放不下；
- 这些资源属于 Unity Open Project 官方工程，应由使用者从官方仓库获取。

因此本仓库是**原型覆盖层**。要在另一台机器上运行：

1. 克隆本仓库；
2. 从 [UnityTechnologies/open-project-1](https://github.com/Unity-Technologies/open-project-1) 获取 Chop Chop 完整工程；
3. 用本仓库的 `Assets/WutheringPrototype`、`Tools/DifyProxy`、`Packages`、`ProjectSettings` 覆盖进去；
4. Unity 2022.3.62f3 打开，场景 `Assets/WutheringPrototype/Scenes/Room_Exploration_Test.unity`。

## 操作

| 操作 | 键位 |
| --- | --- |
| 移动 | `WASD` |
| 旋转/缩放镜头 | 鼠标右键拖动 / 滚轮 |
| 调查 / 交谈 | 鼠标左键点击 |
| 笔记 / 背包 | `Tab` / `B` |
| 导出调查状态 | `F8` |
| 切换 AI 提供方 | `F7` |

## Dify 代理

```bash
cd Tools/DifyProxy
copy .env.example .env.local   # 填入 DIFY_API_KEY=app-xxxx
node server.js                 # 默认 http://127.0.0.1:5199
```

没有密钥时代理会走 mock 上游，仍可验证 Unity ↔ 代理的 HTTP 往返。
