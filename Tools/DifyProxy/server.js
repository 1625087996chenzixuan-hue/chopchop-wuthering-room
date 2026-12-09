/**
 * 本地安全代理：Unity -> 本代理 -> Dify
 *
 * 两层分离：
 *   /chat  -> 埃伦（人物对话层），只返回台词与会话 ID，永远不产生场景动作
 *   /route -> 场景调度层（Scene Router），只返回结构化动作建议，不扮演任何角色
 *
 * 两个应用各自独立密钥：ELLEN_API_KEY / SCENE_ROUTER_API_KEY（只在服务端）。
 * 没有 SCENE_ROUTER_API_KEY 时 /route 使用本地 Mock 路由器（语义线索打分，不是纯字符串匹配）。
 */
'use strict';

const http = require('http');
const https = require('https');
const fs = require('fs');
const path = require('path');

function loadEnvLocal() {
  try {
    const file = path.join(__dirname, '.env.local');
    if (!fs.existsSync(file)) return;
    for (const line of fs.readFileSync(file, 'utf8').split(/\r?\n/)) {
      const m = line.match(/^\s*([A-Za-z0-9_]+)\s*=\s*(.*?)\s*$/);
      if (!m) continue;
      if (!process.env[m[1]]) process.env[m[1]] = m[2].replace(/^["']|["']$/g, '');
    }
  } catch (e) { /* ignore */ }
}
loadEnvLocal();

const PORT = parseInt(process.env.PROXY_PORT || '5199', 10);

const DIFY_BASE_URL = (process.env.DIFY_BASE_URL || 'https://api.dify.ai').replace(/\/+$/, '');

const ELLEN_API_KEY = process.env.ELLEN_API_KEY || process.env.DIFY_API_KEY || '';
const ELLEN_BASE_URL = (process.env.ELLEN_BASE_URL || DIFY_BASE_URL).replace(/\/+$/, '');
const ELLEN_APP_TYPE = (process.env.ELLEN_APP_TYPE || 'chat').toLowerCase();

const ROUTER_API_KEY = process.env.SCENE_ROUTER_API_KEY || '';
const ROUTER_BASE_URL = (process.env.SCENE_ROUTER_BASE_URL || DIFY_BASE_URL).replace(/\/+$/, '');
const ROUTER_APP_TYPE = (process.env.SCENE_ROUTER_APP_TYPE || 'chat').toLowerCase();

// 独立测试女管家（Dify 新应用《艾琳｜记忆房间测试 NPC》），自带 game_state 输入与结构化输出
const EILEEN_API_KEY = process.env.EILEEN_TEST_API_KEY || '';

const FORCE_MOCK = process.env.MOCK_UPSTREAM === '1';

const ALLOWED_OBJECTS = ['desk_main', 'desk_note', 'wardrobe_main'];
const ALLOWED_MEMORIES = ['memory_desk_revisit'];

function log(...args) { console.log(`[${new Date().toISOString()}]`, ...args); }

// ---------------------------------------------------------------- helpers

function pickText(outputs) {
  if (!outputs || typeof outputs !== 'object') return '';
  for (const k of ['text', 'answer', 'reply', 'npc_reply', 'result', 'output']) {
    if (typeof outputs[k] === 'string' && outputs[k].trim()) return outputs[k];
  }
  for (const k of Object.keys(outputs)) {
    if (typeof outputs[k] === 'string' && outputs[k].trim()) return outputs[k];
  }
  return '';
}

function httpsRequest(method, baseUrl, urlPath, bodyObj, apiKey, timeoutMs) {
  return new Promise((resolve, reject) => {
    const url = new URL(baseUrl + urlPath);
    const body = bodyObj ? JSON.stringify(bodyObj) : null;
    const req = https.request({
      hostname: url.hostname,
      port: url.port || 443,
      path: url.pathname,
      method,
      headers: Object.assign(
        { 'Authorization': 'Bearer ' + apiKey },
        body ? { 'Content-Type': 'application/json', 'Content-Length': Buffer.byteLength(body) } : {}
      ),
      timeout: timeoutMs || 60000
    }, res => {
      let data = '';
      res.on('data', c => { data += c; });
      res.on('end', () => {
        if (res.statusCode >= 200 && res.statusCode < 300) {
          try { resolve(JSON.parse(data)); } catch (e) { reject(new Error('Dify 返回不是 JSON: ' + data.slice(0, 200))); }
        } else {
          reject(new Error(`Dify HTTP ${res.statusCode}: ${data.slice(0, 300)}`));
        }
      });
    });
    req.on('timeout', () => req.destroy(new Error('Dify 请求超时')));
    req.on('error', reject);
    if (body) req.write(body);
    req.end();
  });
}

function readBody(req) {
  return new Promise((resolve, reject) => {
    let data = '';
    req.on('data', c => { data += c; if (data.length > 2e6) req.destroy(); });
    req.on('end', () => resolve(data));
    req.on('error', reject);
  });
}

function normalise(s) {
  return (s || '').replace(/\s+/g, '').toLowerCase();
}

// ---------------------------------------------------------------- Ellen (character layer)

async function callEllen(query, context, conversationId) {
  const stateLine = [
    '【当前房间状态·仅供你知情范围参考，不要逐条复述】',
    `已调查：${(context.observed_objects || []).join(',') || '无'}`,
    `背包：${(context.inventory || []).join(',') || '空'}`,
    '【玩家的话】',
    query
  ].join('\n');

  const res = await httpsRequest('POST', ELLEN_BASE_URL, '/v1/chat-messages', {
    inputs: {},
    query: stateLine,
    response_mode: 'blocking',
    conversation_id: conversationId || '',
    user: 'prototype_player'
  }, ELLEN_API_KEY);

  return { reply: res.answer || '', conversationId: res.conversation_id || conversationId || '' };
}

// ---------------------------------------------------------------- Eileen (combined test NPC)

async function callEileen(query, context, conversationId) {
  const res = await httpsRequest('POST', DIFY_BASE_URL, '/v1/chat-messages', {
    inputs: { game_state: JSON.stringify(context) },
    query,
    response_mode: 'blocking',
    conversation_id: conversationId || '',
    user: 'unity_player'
  }, EILEEN_API_KEY);

  const raw = res.answer || '';
  const parsed = extractJson(raw);
  if (parsed) {
    return {
      reply: parsed.npc_reply || raw,
      intent: parsed.intent || '',
      actions: Array.isArray(parsed.actions) ? parsed.actions : [],
      conversationId: res.conversation_id || conversationId || ''
    };
  }
  return { reply: raw, intent: 'unparsed', actions: [], conversationId: res.conversation_id || conversationId || '' };
}

// ---------------------------------------------------------------- Scene Router (scheduling layer)

const CUE = {
  desk_note: ['笔记本', '笔记', '本子', '那本', '本册', '字迹', '页角', '翻到', '记下', '写字的本'],
  desk_main: ['书桌', '桌子', '抽屉', '信纸', '那封信', '署名', '划掉', '信'],
  wardrobe_main: ['衣柜', '衣橱', '衣服', '外套', '柜子里的']
};

const FOLLOWUP = ['还有', '旁边', '相关', '关联', '值得', '能说明', '联系', '别的', '其他'];
const MEMORY_INTENT = ['名字', '谁写', '谁留', '身份', '重访', '再看一次', '记忆'];

function mockRoute(query, context) {
  const q = normalise(query);
  const inventory = context.inventory || context.inventory_ids || [];
  const inspected = context.observed_objects || context.inspected_ids || [];

  const has = (list) => list.some(w => q.indexOf(normalise(w)) >= 0);

  // 闲聊 / 无关问题
  if (/天气|下雨吗|你好|你是谁|吃了吗|几点了/.test(q)) {
    return { intent: 'small_talk', actions: [{ type: 'none', target_id: '' }], source: 'mock-router' };
  }

  const noteCue = has(CUE.desk_note);
  const letterCue = has(['书桌', '桌子', '抽屉', '信纸', '那封信', '署名', '划掉']);
  const wardrobeCue = has(CUE.wardrobe_main);
  const followUp = has(FOLLOWUP);
  const wantsMemory = has(MEMORY_INTENT);

  const memoryReady = inventory.indexOf('item_notebook') >= 0 &&
                      inspected.indexOf('desk_main') >= 0 &&
                      inspected.indexOf('desk_note') >= 0;

  if (wantsMemory) {
    return memoryReady
      ? { intent: 'revisit_memory', actions: [{ type: 'offer_memory', target_id: 'memory_desk_revisit' }], source: 'mock-router' }
      : { intent: 'insufficient_evidence', actions: [{ type: 'none', target_id: '' }], source: 'mock-router' };
  }

  // “信纸旁边还有什么值得看”这类追问，指向的其实是笔记本，而不是书桌本身
  if (noteCue || (followUp && letterCue)) {
    return { intent: 'focus_desk_note', actions: [{ type: 'focus_object', target_id: 'desk_note' }], source: 'mock-router' };
  }
  if (letterCue) {
    return { intent: 'focus_desk_main', actions: [{ type: 'focus_object', target_id: 'desk_main' }], source: 'mock-router' };
  }
  if (wardrobeCue) {
    return { intent: 'focus_wardrobe_main', actions: [{ type: 'focus_object', target_id: 'wardrobe_main' }], source: 'mock-router' };
  }

  return { intent: 'none', actions: [{ type: 'none', target_id: '' }], source: 'mock-router' };
}

async function callRouterDify(query, context) {
  const instruction = [
    '你是场景调度器，不扮演任何角色，只做意图识别与资源选择。',
    '只输出一个 JSON，不要多余文字。格式：',
    '{"intent":"简短意图","actions":[{"type":"focus_object|offer_memory|none","target_id":"ID"}]}',
    '可用物件 ID：desk_main, desk_note, wardrobe_main',
    '可用记忆 ID：memory_desk_revisit',
    `调查状态：${JSON.stringify(context)}`,
    `玩家问题：${query}`
  ].join('\n');

  let text = '';
  if (ROUTER_APP_TYPE === 'workflow') {
    const res = await httpsRequest('POST', ROUTER_BASE_URL, '/v1/workflows/run', {
      inputs: { query: instruction, context: JSON.stringify(context) },
      response_mode: 'blocking',
      user: 'scene_router'
    }, ROUTER_API_KEY);
    text = pickText((res.data || {}).outputs);
  } else {
    const res = await httpsRequest('POST', ROUTER_BASE_URL, '/v1/chat-messages', {
      inputs: {},
      query: instruction,
      response_mode: 'blocking',
      conversation_id: '',
      user: 'scene_router'
    }, ROUTER_API_KEY);
    text = res.answer || '';
  }

  const parsed = extractJson(text);
  if (!parsed) return { intent: 'unparsed', actions: [{ type: 'none', target_id: '' }], source: 'dify-router', raw: text };
  return {
    intent: parsed.intent || 'unknown',
    actions: Array.isArray(parsed.actions) ? parsed.actions : [{ type: 'none', target_id: '' }],
    source: 'dify-router',
    raw: text
  };
}

function extractJson(text) {
  if (!text) return null;
  const start = text.indexOf('{');
  const end = text.lastIndexOf('}');
  if (start < 0 || end <= start) return null;
  try { return JSON.parse(text.slice(start, end + 1)); } catch (e) { return null; }
}

/** 白名单 + 类型校验，Unity 还会再做一次前置条件校验。 */
function whitelistActions(actions) {
  return (actions || []).filter(a => {
    if (!a || typeof a !== 'object') return false;
    if (a.type === 'none') return true;
    if (a.type === 'focus_object') return ALLOWED_OBJECTS.indexOf(a.target_id) >= 0;
    if (a.type === 'offer_memory' || a.type === 'suggest_memory') return ALLOWED_MEMORIES.indexOf(a.target_id) >= 0;
    return false;
  }).map(a => ({ type: a.type === 'suggest_memory' ? 'offer_memory' : a.type, target_id: a.target_id || '' }));
}

// ---------------------------------------------------------------- server

const server = http.createServer(async (req, res) => {
  const send = (code, obj) => {
    const body = JSON.stringify(obj);
    res.writeHead(code, { 'Content-Type': 'application/json; charset=utf-8', 'Content-Length': Buffer.byteLength(body) });
    res.end(body);
  };

  if (req.method === 'GET' && req.url === '/health') {
    return send(200, {
      ok: true,
      ellen: { hasKey: !!ELLEN_API_KEY, appType: ELLEN_APP_TYPE },
      eileen: { hasKey: !!EILEEN_API_KEY },
      router: { hasKey: !!ROUTER_API_KEY, mode: ROUTER_API_KEY && !FORCE_MOCK ? 'dify' : 'mock', appType: ROUTER_APP_TYPE },
      port: PORT
    });
  }

  let payload;
  if (req.method === 'POST') {
    try { payload = JSON.parse(await readBody(req) || '{}'); }
    catch (e) { return send(400, { error: 'invalid json' }); }
  }

  // ---- 埃伦：只说话 ----
  if (req.method === 'POST' && req.url === '/chat') {
    const query = payload.query || '';
    const conversationId = payload.conversation_id || '';
    const provider = (payload.provider || 'ellen').toLowerCase();
    const context = typeof payload.inputs?.context === 'string'
      ? safeParse(payload.inputs.context) : (payload.inputs?.context || {});

    if (provider === 'eileen') {
      if (!EILEEN_API_KEY) return send(502, { error: 'EILEEN_TEST_API_KEY not configured on proxy', reply: '', actions: [] });
      try {
        const out = await callEileen(query, context, conversationId);
        out.actions = whitelistActions(out.actions);
        log(`eileen q="${query}" intent=${out.intent} actions=${JSON.stringify(out.actions)}`);
        return send(200, {
          reply: out.reply,
          intent: out.intent,
          conversation_id: out.conversationId,
          actions: out.actions,
          source: 'dify-eileen'
        });
      } catch (e) {
        log('eileen error:', e.message);
        return send(502, { error: e.message, reply: '', actions: [] });
      }
    }

    try {
      if (!ELLEN_API_KEY || FORCE_MOCK) {
        return send(200, {
          reply: '（代理模拟上游）我听见了。你先说说，这屋里有什么让你在意的东西？',
          conversation_id: conversationId || 'mock-ellen',
          actions: [],
          source: 'mock-ellen'
        });
      }
      const out = await callEllen(query, context, conversationId);
      log(`ellen q="${query}" conv=${out.conversationId}`);
      return send(200, { reply: out.reply, conversation_id: out.conversationId, actions: [], source: 'dify-ellen' });
    } catch (e) {
      log('ellen error:', e.message);
      return send(502, { error: e.message, reply: '', actions: [] });
    }
  }

  // ---- 场景调度：只给动作 ----
  if (req.method === 'POST' && req.url === '/route') {
    const query = payload.query || '';
    const context = typeof payload.state === 'string' ? safeParse(payload.state) : (payload.state || {});
    try {
      let result;
      if (ROUTER_API_KEY && !FORCE_MOCK) {
        result = await callRouterDify(query, context);
      } else {
        result = mockRoute(query, context);
      }
      result.actions = whitelistActions(result.actions);
      if (result.actions.length === 0) result.actions = [{ type: 'none', target_id: '' }];
      log(`router q="${query}" intent=${result.intent} actions=${JSON.stringify(result.actions)} source=${result.source}`);
      return send(200, result);
    } catch (e) {
      log('router error:', e.message);
      // 调度失败不应影响对话，退回本地 mock
      const fallback = mockRoute(query, context);
      fallback.actions = whitelistActions(fallback.actions);
      fallback.error = e.message;
      fallback.source = 'mock-router(fallback)';
      return send(200, fallback);
    }
  }

  return send(404, { error: 'not found' });
});

function safeParse(s) { try { return JSON.parse(s); } catch (e) { return {}; } }

server.listen(PORT, '127.0.0.1', () => {
  log(`proxy on http://127.0.0.1:${PORT}  ellen=${ELLEN_API_KEY ? ELLEN_BASE_URL : 'mock'}  router=${ROUTER_API_KEY ? ROUTER_BASE_URL : 'mock'}`);
});
