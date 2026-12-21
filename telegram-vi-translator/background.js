(function (globalScope) {
  'use strict';

  if (!globalScope.TgViLangDetector && typeof importScripts === 'function') {
    try {
      importScripts('lang_detector.js');
    } catch (_) {
      // Fallback handled below
    }
  }

  const Detector =
    globalScope.TgViLangDetector ||
    (typeof require === 'function' ? require('./lang_detector.js') : null);

  const DEFAULT_SETTINGS = {
    enabled: true,
    engine: 'auto', // 'auto' | 'groq' | 'gemini' | 'google'
    groqApiKey: '',
    groqModel: 'qwen/qwen3.8-27b',
    geminiApiKey: '',
    geminiModel: 'gemini-flash-lite-latest',
    tone: 'auto', // 'auto' | 'natural' | 'tech_crypto' | 'formal'
    displayMode: 'replace', // 'replace' | 'bilingual'
    fallbackToGoogle: true,
    translateButtons: true,
    translateQuotes: true,
    translateOwnMessages: true,
    outgoingTargetLang: 'auto', // 'auto' | language code/name
    outgoingVibe: 'casual', // 'casual' | 'friendly' | 'playful' | 'polite' | 'tech'
    studioPinned: true,
    studioLiveTranslate: false,
    inlineEnterAutoTranslate: false,
    showExplainButton: true,
    mirrorPartnerStyle: true,
    customGlossary: '',
    autoDetectLanguage: true,
    showLangBadge: true,
    smartPerChatSkipVi: true,
  };

  const CACHE_STORAGE_KEY = 'tgvi_cache_v2';
  const SETTINGS_STORAGE_KEY = 'tgvi_settings_v3';
  const CHAT_PROFILES_STORAGE_KEY = 'tgvi_chat_profiles_v1';
  const MAX_CACHE_ENTRIES = 1500;
  const GROQ_CHAT_URL = 'https://api.groq.com/openai/v1/chat/completions';
  const GROQ_MODELS_URL = 'https://api.groq.com/openai/v1/models';
  const GEMINI_API_BASE = 'https://generativelanguage.googleapis.com/v1beta/models';

  const memoryCache = new Map();
  let cacheLoaded = false;
  let cacheSaveTimer = null;
  const slotCooldownUntil = new Map(); // `${provider}:${keyIdx}:${model}` -> timestamp
  const authBlockedSlots = new Map(); // `${provider}:${keyIdx}` -> timestamp
  let activeGroqRequests = 0;
  const MAX_CONCURRENT_GROQ = 2;
  const groqWaiters = [];

  function hasChromeRuntime() {
    return typeof chrome !== 'undefined' && chrome.storage && chrome.storage.local;
  }

  function normalizeLang(code) {
    if (Detector) return Detector.normalizeLangCode(code);
    return code || 'auto';
  }

  function getLangInfo(code) {
    if (Detector) return Detector.getLangMeta(code);
    return { code: 'en', shortLabel: 'EN', flag: '🇬🇧', viName: 'Tiếng Anh', groqName: 'English', googleCode: 'en' };
  }

  function makeTextHash(str) {
    let h1 = 0x811c9dc5;
    let h2 = 0x811c9dc5;
    for (let i = 0; i < str.length; i++) {
      const ch = str.charCodeAt(i);
      h1 ^= ch;
      h1 = Math.imul(h1, 0x01000193);
      h2 ^= (ch + i) & 0xffff;
      h2 = Math.imul(h2, 0x01000193);
    }
    return `${(h1 >>> 0).toString(36)}_${(h2 >>> 0).toString(36)}_${str.length}`;
  }

  async function getSettings() {
    if (!hasChromeRuntime()) return { ...DEFAULT_SETTINGS };
    const data = await chrome.storage.local.get(SETTINGS_STORAGE_KEY);
    const merged = { ...DEFAULT_SETTINGS, ...(data[SETTINGS_STORAGE_KEY] || {}) };
    if (!merged.geminiModel || /^gemini-2\.(0|5)-flash/i.test(merged.geminiModel)) {
      merged.geminiModel = 'gemini-flash-lite-latest';
    }
    return merged;
  }

  function parseApiKeys(raw) {
    if (!raw || typeof raw !== 'string') return [];
    const parts = raw
      .split(/[,;\r\n]+/)
      .map((k) => k.trim())
      .filter(Boolean);
    return Array.from(new Set(parts));
  }

  function parseRateLimitWaitMs(bodyText, retryAfterSec = 0) {
    const MAX_CAP = 20 * 60 * 1000;
    const MIN_FLOOR = 3000;
    if (bodyText && typeof bodyText === 'string') {
      const m = bodyText.match(/try again in\s*(?:(\d+)h)?\s*(?:(\d+)m)?\s*(?:(\d+(?:\.\d+)?)s)?\s*(?:(\d+)ms)?/i);
      if (m && (m[1] || m[2] || m[3] || m[4])) {
        const ms =
          (Number(m[1] || 0) * 3600 +
            Number(m[2] || 0) * 60 +
            Number(m[3] || 0)) *
            1000 +
          Number(m[4] || 0);
        if (ms > 0) {
          return Math.max(MIN_FLOOR, Math.min(MAX_CAP, Math.round(ms)));
        }
      }
    }
    if (retryAfterSec && Number(retryAfterSec) > 0) {
      return Math.max(MIN_FLOOR, Math.min(MAX_CAP, Math.round(Number(retryAfterSec) * 1000)));
    }
    return 15000;
  }

  function clearProviderCooldowns(provider) {
    if (!provider) {
      slotCooldownUntil.clear();
      authBlockedSlots.clear();
      return;
    }
    const prefix = `${provider}:`;
    for (const k of Array.from(slotCooldownUntil.keys())) {
      if (k.startsWith(prefix)) slotCooldownUntil.delete(k);
    }
    for (const k of Array.from(authBlockedSlots.keys())) {
      if (k.startsWith(prefix)) authBlockedSlots.delete(k);
    }
  }

  async function saveSettings(partial) {
    const current = await getSettings();
    const next = { ...current, ...partial };
    if (
      partial.groqApiKey !== undefined ||
      partial.geminiApiKey !== undefined ||
      partial.engine !== undefined ||
      partial.groqModel !== undefined ||
      partial.geminiModel !== undefined
    ) {
      clearProviderCooldowns();
    }
    if (hasChromeRuntime()) {
      await chrome.storage.local.set({ [SETTINGS_STORAGE_KEY]: next });
    }
    return next;
  }

  async function ensureCacheLoaded() {
    if (cacheLoaded) return;
    cacheLoaded = true;
    if (!hasChromeRuntime()) return;
    try {
      const data = await chrome.storage.local.get(CACHE_STORAGE_KEY);
      const entries = data[CACHE_STORAGE_KEY];
      if (Array.isArray(entries)) {
        for (const pair of entries) {
          if (Array.isArray(pair) && pair.length === 2) {
            memoryCache.set(pair[0], pair[1]);
          }
        }
      }
    } catch (_) {
      // Ignore corrupt cache
    }
  }

  function scheduleCacheSave() {
    if (!hasChromeRuntime()) return;
    if (cacheSaveTimer) clearTimeout(cacheSaveTimer);
    cacheSaveTimer = setTimeout(async () => {
      cacheSaveTimer = null;
      try {
        const entries = Array.from(memoryCache.entries()).slice(-MAX_CACHE_ENTRIES);
        await chrome.storage.local.set({ [CACHE_STORAGE_KEY]: entries });
      } catch (_) {
        // Ignore storage quota errors
      }
    }, 1200);
  }

  function setCacheEntry(key, val) {
    if (memoryCache.has(key)) memoryCache.delete(key);
    memoryCache.set(key, val);
    while (memoryCache.size > MAX_CACHE_ENTRIES) {
      const firstKey = memoryCache.keys().next().value;
      memoryCache.delete(firstKey);
    }
    scheduleCacheSave();
  }

  function readCachedValue(rawVal, fallbackLang) {
    if (!rawVal) return null;
    if (typeof rawVal === 'string') {
      return { vi: rawVal, lang: normalizeLang(fallbackLang) };
    }
    if (typeof rawVal === 'object' && typeof rawVal.vi === 'string') {
      return { vi: rawVal.vi, lang: normalizeLang(rawVal.lang || fallbackLang) };
    }
    return null;
  }

  async function clearCache() {
    memoryCache.clear();
    if (hasChromeRuntime()) {
      await chrome.storage.local.remove(CACHE_STORAGE_KEY);
    }
    return { ok: true };
  }

  function resolveEffectiveEngine(settings) {
    const hasGroq = parseApiKeys(settings.groqApiKey).length > 0;
    const hasGemini = parseApiKeys(settings.geminiApiKey).length > 0;
    if (settings.engine === 'google') return 'google';
    if (settings.engine === 'gemini') {
      if (hasGemini) return 'gemini';
      if (hasGroq) return 'groq';
      return settings.fallbackToGoogle ? 'google' : 'none';
    }
    if (settings.engine === 'groq') {
      if (hasGroq) return 'groq';
      if (hasGemini) return 'gemini';
      return settings.fallbackToGoogle ? 'google' : 'none';
    }
    if (hasGroq) return 'groq';
    if (hasGemini) return 'gemini';
    return 'google';
  }

  function getProviderOrder(settings) {
    const hasGroq = parseApiKeys(settings.groqApiKey).length > 0;
    const hasGemini = parseApiKeys(settings.geminiApiKey).length > 0;
    const rawOrder = settings.engine === 'gemini' ? ['gemini', 'groq'] : ['groq', 'gemini'];
    return rawOrder.filter((p) => (p === 'groq' ? hasGroq : hasGemini));
  }

  function resolveEffectiveTone(settingsTone, chatContext) {
    if (settingsTone && settingsTone !== 'auto') return settingsTone;
    const hint = chatContext && chatContext.domainHint;
    if (hint === 'tech_crypto' || hint === 'formal' || hint === 'natural') return hint;
    return 'natural';
  }

  function parseCustomGlossary(raw) {
    if (!raw || typeof raw !== 'string') return { pairs: [], text: '', hash: '' };
    const pairs = [];
    const lines = raw.split(/\r?\n/);
    for (const line of lines) {
      const clean = line.trim();
      if (!clean || clean.startsWith('#')) continue;
      const m = clean.match(/^(.+?)\s*(?:->|=>|=|:)\s*(.+)$/);
      if (!m) continue;
      const src = m[1].trim();
      const dst = m[2].trim();
      if (src && dst) {
        pairs.push({ src: src.slice(0, 80), dst: dst.slice(0, 120) });
        if (pairs.length >= 30) break;
      }
    }
    if (pairs.length === 0) return { pairs: [], text: '', hash: '' };
    const text = pairs.map((p) => `"${p.src}" -> "${p.dst}"`).join('; ');
    return { pairs, text, hash: makeTextHash(text) };
  }

  function buildPronounInstruction(pronounMode) {
    switch (pronounMode) {
      case 'anh_em':
        return 'Quy tắc xưng hô NHẤT QUÁN: Khi role="them" (đối phương), dịch I/me -> "em", you/u -> "anh". Khi role="me" (người dùng), dịch I/me -> "anh", you/u -> "em". Tuyệt đối giữ nhất quán xuyên suốt.';
      case 'em_anh':
        return 'Quy tắc xưng hô NHẤT QUÁN: Khi role="them" (đối phương), dịch I/me -> "anh", you/u -> "em". Khi role="me" (người dùng), dịch I/me -> "em", you/u -> "anh". Tuyệt đối giữ nhất quán xuyên suốt.';
      case 'minh_ban':
        return 'Quy tắc xưng hô NHẤT QUÁN: Hai bên xưng hô "mình – bạn" thân thiện, tự nhiên xuyên suốt đoạn chat.';
      case 'to_cau':
        return 'Quy tắc xưng hô NHẤT QUÁN: Hai bên xưng hô "tớ – cậu" trẻ trung, gần gũi xuyên suốt đoạn chat.';
      case 'toi_ban':
        return 'Quy tắc xưng hô NHẤT QUÁN: Hai bên xưng hô "tôi – bạn" trung tính, rõ ràng, lịch sự.';
      case 'bro':
        return 'Quy tắc xưng hô NHẤT QUÁN: Kiểu bạn bè suồng sã, thân thiết ("tôi – ông/bà" hoặc "mình – bro/bạn" tùy ngữ cảnh, tự nhiên như anh em).';
      default:
        return 'Quy tắc xưng hô NHẤT QUÁN: Chọn một cặp xưng hô tự nhiên nhất ("mình – bạn" trong chat riêng thân mật, "tôi – bạn" trong nhóm/bài đăng) và GIỮ NHẤT QUÁN giữa mọi tin nhắn trong cùng đoạn chat, không nhảy lung tung giữa bạn/cậu/anh/chị.';
    }
  }

  function buildCacheKey(engine, settings, kind, srcLang, effectiveTone, text, pronounMode = 'auto', glossaryHash = '') {
    const langScope = normalizeLang(srcLang || 'auto');
    const pScope = pronounMode || 'auto';
    const gScope = glossaryHash ? `:${glossaryHash}` : '';
    let scope = 'vi';
    if (engine === 'groq') {
      scope = `${settings.groqModel}:${effectiveTone || 'natural'}:${pScope}${gScope}`;
    } else if (engine === 'gemini') {
      scope = `${settings.geminiModel || 'gemini-flash-lite-latest'}:${effectiveTone || 'natural'}:${pScope}${gScope}`;
    }
    return `${engine}:${scope}:${langScope}:${kind || 'msg'}:${makeTextHash(text)}`;
  }

  function buildGroqSystemPrompt(tone, chatContext, settings) {
    const effectiveTone = resolveEffectiveTone(tone, chatContext);
    let toneInstruction =
      'Văn phong: Tiếng Việt đời thường cực kỳ tự nhiên, mượt mà, đúng sắc thái nói chuyện ngoài đời thật trên Telegram. TUYỆT ĐỐI tránh văn dịch cứng nhắc từng chữ (VD: không dịch "tbh" thành ", thật ra." ở cuối câu; không dịch "fun to talk to" thành "thú vị để nói chuyện" mà dịch "nói chuyện vui/cuốn"; hiểu mượt "idk" -> "chịu/không biết nữa", "ig" -> "chắc vậy", "lol" -> "haha", "ur" -> "bạn/của bạn", "fr" -> "thật luôn", "ngl" -> "nói thật là").';
    if (effectiveTone === 'tech_crypto') {
      toneInstruction =
        'Văn phong: Am hiểu công nghệ, AI, lập trình, crypto, airdrop, DeFi và cộng đồng Crypto Twitter (CT). Dịch tự nhiên tiếng lóng quốc tế sang tiếng Việt (VD: "GM" -> "Chào buổi sáng", "LFG" -> "Chiến thôi", "上车" -> "vào kèo", "撸毛" -> "cày airdrop"); giữ nguyên các thuật ngữ chuyên ngành quen thuộc (Wallet, Token, Airdrop, DeFi, FOMO, DYOR, Thread, DM, KYC, Snapshot, Gas) khi cần.';
    } else if (effectiveTone === 'formal') {
      toneInstruction =
        'Văn phong: Tiếng Việt chuẩn mực, rõ ràng, trang trọng, phù hợp bài đăng tin tức và thông báo chính thức trên X.';
    }

    const contextHints = [];
    if (chatContext && chatContext.chatTitle) {
      contextHints.push(`Ngữ cảnh/Đối tượng chat: "${String(chatContext.chatTitle).slice(0, 80)}"`);
    }
    if (chatContext && chatContext.dominantLang && chatContext.dominantLang !== 'auto') {
      const domMeta = getLangInfo(chatContext.dominantLang);
      let desc = `Ngôn ngữ chủ đạo: ${domMeta.groqName} (${domMeta.code})`;
      if (chatContext.secondaryLang && chatContext.secondaryLang !== 'auto') {
        const secMeta = getLangInfo(chatContext.secondaryLang);
        desc += `, ngôn ngữ phụ: ${secMeta.groqName} (${secMeta.code})`;
      }
      contextHints.push(desc);
    }

    const pronounRule = buildPronounInstruction(chatContext?.pronounMode || 'auto');
    const glossary = parseCustomGlossary(settings?.customGlossary || '');

    const lines = [
      'Bạn là biên dịch viên bản xứ tiếng Việt đẳng cấp cao, chuyên dịch hội thoại mạng xã hội/chat thời gian thực và bài đăng trên Telegram từ đa ngôn ngữ (Anh, Trung, Nhật, Hàn, Nga, Ukraine, Indonesia, Thái, Tây Ban Nha, Pháp, Đức...) sang Tiếng Việt.',
      toneInstruction,
      pronounRule,
    ];
    if (contextHints.length > 0) {
      lines.push(`Ngữ cảnh cuộc trò chuyện: ${contextHints.join(' | ')}.`);
    }
    if (glossary.text) {
      lines.push(`Từ điển thuật ngữ ưu tiên của người dùng: ${glossary.text}.`);
    }
    lines.push(
      'Quy tắc bắt buộc:',
      '1. Đọc toàn bộ mảng items theo đúng thứ tự thời gian kết hợp với contextSnippets để dịch chuẩn xác các câu ngắn phụ thuộc mạch hội thoại (VD: "why", "same", "fr", "bet", "word").',
      '2. Tự xác định chính xác ngôn ngữ thực tế của TỪNG item độc lập (mỗi item có thể mang ngôn ngữ khác nhau hoặc pha trộn nhiều ngôn ngữ). Ghi mã ngôn ngữ chuẩn vào trường "lang" (VD: "en", "zh-CN", "zh-TW", "ja", "ko", "ru", "uk", "id", "es", "fr", "de", "th", "vi").',
      '3. Nếu item có kind là "button" hoặc "command": dịch cực kỳ ngắn gọn, súc tích đúng chuẩn nhãn nút bấm tiếng Việt (VD: "Settings" -> "Cài đặt", "Back" -> "Quay lại", "Claim" -> "Nhận thưởng", "Cancel" -> "Hủy"). Trung thực tuyệt đối với bản gốc: không tự bịa hay thêm thông tin không có trong bản gốc; giữ đúng độ ngắn gọn và nhịp cảm xúc tự nhiên.',
      '4. TUYỆT ĐỐI GIỮ NGUYÊN các placeholder dạng [[T0]], [[T1]],... và cặp thẻ <e0>...</e0>, <e1>...</e1>,... (chỉ dịch chữ bên trong thẻ <eN>...</eN>, giữ đúng số thứ tự thẻ, không tự thêm/xóa thẻ).',
      '5. Giữ nguyên ký tự xuống dòng \\n, emoji, con số, URL, @username, #hashtag, $cashtag và địa chỉ ví.',
      '6. Nếu văn bản đã là tiếng Việt hoặc chỉ là mã/ký hiệu, giữ nguyên.',
      '7. Chỉ trả về DUY NHẤT một JSON object đúng cấu trúc: {"translations":[{"id":0,"lang":"en","vi":"..."}]}. Không giải thích thêm.'
    );
    return lines.join('\n');
  }

  function stripThinkingTags(rawText) {
    if (!rawText || typeof rawText !== 'string') return '';
    return rawText.replace(/<think>[\s\S]*?<\/think>/gi, '').trim();
  }

  function parseGroqObjectJson(rawText) {
    if (!rawText || typeof rawText !== 'string') return null;
    let cleaned = stripThinkingTags(rawText);
    const fenceMatch = cleaned.match(/```(?:json)?\s*([\s\S]*?)```/i);
    if (fenceMatch) cleaned = fenceMatch[1].trim();

    try {
      const parsed = JSON.parse(cleaned);
      return parsed && typeof parsed === 'object' && !Array.isArray(parsed) ? parsed : null;
    } catch (_) {
      const startObj = cleaned.indexOf('{');
      const endObj = cleaned.lastIndexOf('}');
      if (startObj !== -1 && endObj > startObj) {
        try {
          const parsed = JSON.parse(cleaned.slice(startObj, endObj + 1));
          return parsed && typeof parsed === 'object' && !Array.isArray(parsed) ? parsed : null;
        } catch (__) {
          return null;
        }
      }
      return null;
    }
  }

  function parseGroqBatchJson(rawText) {
    if (!rawText || typeof rawText !== 'string') return null;
    let cleaned = stripThinkingTags(rawText);
    const fenceMatch = cleaned.match(/```(?:json)?\s*([\s\S]*?)```/i);
    if (fenceMatch) cleaned = fenceMatch[1].trim();

    let parsed = null;
    try {
      parsed = JSON.parse(cleaned);
    } catch (_) {
      const startObj = cleaned.indexOf('{');
      const endObj = cleaned.lastIndexOf('}');
      if (startObj !== -1 && endObj > startObj) {
        try {
          parsed = JSON.parse(cleaned.slice(startObj, endObj + 1));
        } catch (__) {
          return null;
        }
      }
    }

    if (!parsed) return null;
    const arr = Array.isArray(parsed)
      ? parsed
      : parsed.translations || parsed.items || parsed.results || parsed.data;
    if (!Array.isArray(arr)) return null;

    const map = new Map();
    for (let i = 0; i < arr.length; i++) {
      const entry = arr[i];
      if (!entry || typeof entry !== 'object') continue;
      const id = entry.id !== undefined ? Number(entry.id) : i;
      const vi = entry.vi ?? entry.translation ?? entry.translated ?? entry.text;
      const lang = normalizeLang(entry.lang || entry.language || entry.srcLang || 'auto');
      if (typeof vi === 'string') {
        map.set(id, { vi, lang });
      }
    }
    return map;
  }

  async function acquireGroqSlot() {
    if (activeGroqRequests < MAX_CONCURRENT_GROQ) {
      activeGroqRequests++;
      return;
    }
    await new Promise((resolve) => groqWaiters.push(resolve));
    activeGroqRequests++;
  }

  function releaseGroqSlot() {
    activeGroqRequests = Math.max(0, activeGroqRequests - 1);
    const next = groqWaiters.shift();
    if (next) next();
  }

  function getGroqFailoverChain(primaryModel) {
    const candidates = [
      primaryModel,
      'qwen/qwen3.8-27b',
      'openai/gpt-oss-120b',
      'openai/gpt-oss-20b',
    ].filter(Boolean);
    return Array.from(new Set(candidates));
  }

  function getGeminiFailoverChain(primaryModel) {
    const candidates = [
      primaryModel,
      'gemini-flash-lite-latest',
      'gemini-3.5-flash-lite',
      'gemini-3.5-flash',
      'gemini-3-flash-preview',
      'gemini-flash-latest',
    ].filter(Boolean);
    return Array.from(new Set(candidates));
  }

  function resolveReasoningEffort(model) {
    if (!model || typeof model !== 'string') return null;
    if (/^qwen\/qwen3/i.test(model)) return 'none';
    if (/^openai\/gpt-oss-/i.test(model)) return 'low';
    return null;
  }

  function hasAvailableSlotsForProvider(provider, settings) {
    const keys = parseApiKeys(provider === 'gemini' ? settings.geminiApiKey : settings.groqApiKey);
    if (!keys.length) return false;
    const chain = provider === 'gemini'
      ? getGeminiFailoverChain(settings.geminiModel)
      : getGroqFailoverChain(settings.groqModel);
    const now = Date.now();
    for (let k = 0; k < keys.length; k++) {
      if ((authBlockedSlots.get(`${provider}:${k}`) || 0) > now) continue;
      for (const m of chain) {
        if ((slotCooldownUntil.get(`${provider}:${k}:${m}`) || 0) <= now) return true;
      }
    }
    return false;
  }

  function hasAvailableAiSlot(settings) {
    return getProviderOrder(settings).some((p) => hasAvailableSlotsForProvider(p, settings));
  }

  function allKeysAuthBlocked(settings) {
    const order = getProviderOrder(settings);
    if (!order.length) return false;
    const now = Date.now();
    return order.every((provider) => {
      const keys = parseApiKeys(provider === 'gemini' ? settings.geminiApiKey : settings.groqApiKey);
      return keys.length > 0 && keys.every((_, k) => (authBlockedSlots.get(`${provider}:${k}`) || 0) > now);
    });
  }

  async function callGroqChat(apiKey, model, messages, useJsonObject = true, reasoningEffort = undefined) {
    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 25000);
    try {
      const body = {
        model,
        messages,
        temperature: 0.25,
      };
      const effort = reasoningEffort !== undefined ? reasoningEffort : resolveReasoningEffort(model);
      if (effort) {
        body.reasoning_effort = effort;
      }
      if (useJsonObject) {
        body.response_format = { type: 'json_object' };
      }

      const res = await fetch(GROQ_CHAT_URL, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          Authorization: `Bearer ${apiKey.trim()}`,
        },
        body: JSON.stringify(body),
        signal: controller.signal,
      });

      if (!res.ok) {
        const errText = await res.text().catch(() => '');
        const err = new Error(`Groq HTTP ${res.status}: ${errText.slice(0, 240)}`);
        err.status = res.status;
        err.retryAfter = Number(res.headers.get('retry-after') || 0);
        err.bodyText = errText;
        throw err;
      }

      const data = await res.json();
      const content = data?.choices?.[0]?.message?.content;
      if (!content) throw new Error('Groq returned empty content');
      return content;
    } finally {
      clearTimeout(timeout);
    }
  }

  async function callGeminiChat(apiKey, model, messages, useJsonObject = true) {
    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 25000);
    try {
      const sysParts = [];
      const contents = [];
      for (const m of messages || []) {
        if (!m || !m.content) continue;
        if (m.role === 'system') {
          sysParts.push({ text: String(m.content) });
        } else {
          contents.push({
            role: m.role === 'assistant' ? 'model' : 'user',
            parts: [{ text: String(m.content) }],
          });
        }
      }
      const body = {
        contents,
        generationConfig: {
          temperature: 0.25,
        },
      };
      if (sysParts.length > 0) {
        body.systemInstruction = { parts: sysParts };
      }
      if (useJsonObject) {
        body.generationConfig.responseMimeType = 'application/json';
      }

      const url = `${GEMINI_API_BASE}/${encodeURIComponent(model)}:generateContent?key=${encodeURIComponent(apiKey.trim())}`;
      const res = await fetch(url, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(body),
        signal: controller.signal,
      });

      if (!res.ok) {
        const errText = await res.text().catch(() => '');
        const err = new Error(`Gemini HTTP ${res.status}: ${errText.slice(0, 240)}`);
        err.status = res.status;
        err.retryAfter = Number(res.headers.get('retry-after') || 0);
        err.bodyText = errText;
        throw err;
      }

      const data = await res.json();
      const parts = data?.candidates?.[0]?.content?.parts;
      const content = Array.isArray(parts) ? parts.map((p) => p.text || '').join('') : '';
      if (!content) throw new Error('Gemini returned empty content');
      return content;
    } finally {
      clearTimeout(timeout);
    }
  }

  async function callGroqWithFailover(settings, messages, useJsonObject = true) {
    const keys = parseApiKeys(settings.groqApiKey);
    if (!keys.length) {
      const noKeyErr = new Error('No Groq API key configured');
      noKeyErr.status = 401;
      throw noKeyErr;
    }

    const chain = getGroqFailoverChain(settings.groqModel);
    let lastErr = null;
    const now = Date.now();

    for (let k = 0; k < keys.length; k++) {
      if ((authBlockedSlots.get(`groq:${k}`) || 0) > now) continue;
      const apiKey = keys[k];

      for (const model of chain) {
        const slotKey = `groq:${k}:${model}`;
        if ((slotCooldownUntil.get(slotKey) || 0) > Date.now()) {
          continue;
        }

        await acquireGroqSlot();
        try {
          let effort = resolveReasoningEffort(model);
          let jsonMode = useJsonObject;
          try {
            const content = await callGroqChat(apiKey, model, messages, jsonMode, effort);
            return { content, modelUsed: model, provider: 'groq' };
          } catch (err) {
            if (err.status === 400 && /reasoning_effort/i.test(err.bodyText || '')) {
              effort = null;
              const content = await callGroqChat(apiKey, model, messages, jsonMode, null);
              return { content, modelUsed: model, provider: 'groq' };
            }
            if (err.status === 400 && jsonMode && /response_format|json_object/i.test(err.bodyText || '')) {
              jsonMode = false;
              const content = await callGroqChat(apiKey, model, messages, false, effort);
              return { content, modelUsed: model, provider: 'groq' };
            }
            if (err.status === 429 && err.retryAfter > 0 && err.retryAfter <= 2.0 && !/requests per day|\bRPD\b/i.test(err.bodyText || '')) {
              await new Promise((r) => setTimeout(r, err.retryAfter * 1000 + 150));
              const content = await callGroqChat(apiKey, model, messages, jsonMode, effort);
              return { content, modelUsed: model, provider: 'groq' };
            }
            throw err;
          }
        } catch (err) {
          lastErr = err;
          if (err.status === 401 || err.status === 403) {
            authBlockedSlots.set(`groq:${k}`, Date.now() + 60000);
            break;
          }
          if (err.status === 429) {
            slotCooldownUntil.set(slotKey, Date.now() + parseRateLimitWaitMs(err.bodyText, err.retryAfter));
            continue;
          }
          if (err.status === 404) {
            slotCooldownUntil.set(slotKey, Date.now() + 20 * 60 * 1000);
            continue;
          }
          if (err.status === 503) {
            slotCooldownUntil.set(slotKey, Date.now() + 60 * 1000);
            continue;
          }
          slotCooldownUntil.set(slotKey, Date.now() + 8000);
          continue;
        } finally {
          releaseGroqSlot();
        }
      }
    }

    if (lastErr) throw lastErr;
    const rlErr = new Error('All Groq models/keys are temporarily rate-limited');
    rlErr.status = 429;
    throw rlErr;
  }

  async function callGeminiWithFailover(settings, messages, useJsonObject = true) {
    const keys = parseApiKeys(settings.geminiApiKey);
    if (!keys.length) {
      const noKeyErr = new Error('No Gemini API key configured');
      noKeyErr.status = 401;
      throw noKeyErr;
    }

    const chain = getGeminiFailoverChain(settings.geminiModel);
    let lastErr = null;
    const now = Date.now();

    for (let k = 0; k < keys.length; k++) {
      if ((authBlockedSlots.get(`gemini:${k}`) || 0) > now) continue;
      const apiKey = keys[k];

      for (const model of chain) {
        const slotKey = `gemini:${k}:${model}`;
        if ((slotCooldownUntil.get(slotKey) || 0) > Date.now()) {
          continue;
        }

        await acquireGroqSlot();
        try {
          try {
            const content = await callGeminiChat(apiKey, model, messages, useJsonObject);
            return { content, modelUsed: model, provider: 'gemini' };
          } catch (err) {
            if (err.status === 400 && useJsonObject && /responseMimeType|response_mime_type|json/i.test(err.bodyText || '')) {
              const content = await callGeminiChat(apiKey, model, messages, false);
              return { content, modelUsed: model, provider: 'gemini' };
            }
            throw err;
          }
        } catch (err) {
          lastErr = err;
          if (err.status === 401 || err.status === 403 || (err.status === 400 && /API_KEY_INVALID|API key not valid/i.test(err.bodyText || ''))) {
            authBlockedSlots.set(`gemini:${k}`, Date.now() + 60000);
            break;
          }
          if (err.status === 429) {
            slotCooldownUntil.set(slotKey, Date.now() + parseRateLimitWaitMs(err.bodyText, err.retryAfter));
            continue;
          }
          slotCooldownUntil.set(slotKey, Date.now() + 8000);
          continue;
        } finally {
          releaseGroqSlot();
        }
      }
    }

    if (lastErr) throw lastErr;
    const rlErr = new Error('All Gemini models/keys are temporarily rate-limited');
    rlErr.status = 429;
    throw rlErr;
  }

  async function callAiWithFailover(settings, messages, useJsonObject = true) {
    const order = getProviderOrder(settings);
    if (!order.length) {
      const noErr = new Error('Chưa có Groq hoặc Gemini API Key.');
      noErr.status = 401;
      throw noErr;
    }

    let lastErr = null;
    for (const provider of order) {
      if (!hasAvailableSlotsForProvider(provider, settings)) continue;
      try {
        if (provider === 'gemini') {
          return await callGeminiWithFailover(settings, messages, useJsonObject);
        }
        return await callGroqWithFailover(settings, messages, useJsonObject);
      } catch (err) {
        lastErr = err;
      }
    }

    if (lastErr) throw lastErr;
    const rlErr = new Error('AI rate limit reached across all providers');
    rlErr.status = 429;
    throw rlErr;
  }

  function formatFriendlyAiError(err, fallbackMsg) {
    if (!err) return fallbackMsg;
    if (err.status === 429) {
      return 'AI tạm hết lượt miễn phí lúc này — đợi vài phút hoặc thêm Gemini / Groq Key trong Popup cài đặt.';
    }
    if (err.status === 401 || err.status === 403) {
      return 'API Key không hợp lệ hoặc đã hết hạn. Vui lòng kiểm tra lại trong Popup cài đặt.';
    }
    return err.message || fallbackMsg;
  }

  function formatContextSnippets(snippets) {
    if (!Array.isArray(snippets)) return [];
    return snippets
      .map((s) => {
        if (!s) return '';
        if (typeof s === 'string') return s.trim().slice(0, 160);
        if (typeof s === 'object' && typeof s.text === 'string') {
          const prefix = s.role === 'me' ? '[Mình]' : '[Họ]';
          return `${prefix}: ${s.text.trim().slice(0, 150)}`;
        }
        return '';
      })
      .filter(Boolean);
  }

  async function translateBatchWithGroq(items, settings, chatContext, contextSnippets) {
    const payloadItems = items.map((it) => ({
      id: it.id,
      kind: it.kind || 'msg',
      role: it.role === 'me' ? 'me' : 'them',
      lang: it.detectedLang || 'auto',
      mixed: Boolean(it.isMixed),
      text: it.text,
    }));
    const userBody = {
      items: payloadItems,
    };
    if (chatContext && chatContext.dominantLang && chatContext.dominantLang !== 'auto') {
      userBody.chatHint = {
        dominantLang: chatContext.dominantLang,
        secondaryLang: chatContext.secondaryLang || undefined,
        pronounMode: chatContext.pronounMode || 'auto',
      };
    } else if (chatContext && chatContext.pronounMode && chatContext.pronounMode !== 'auto') {
      userBody.chatHint = { pronounMode: chatContext.pronounMode };
    }
    const formattedSnippets = formatContextSnippets(contextSnippets);
    if (formattedSnippets.length > 0) {
      userBody.contextSnippets = formattedSnippets.slice(-6);
    }

    const messages = [
      { role: 'system', content: buildGroqSystemPrompt(settings.tone, chatContext, settings) },
      { role: 'user', content: JSON.stringify(userBody) },
    ];

    const { content, provider, modelUsed } = await callAiWithFailover(settings, messages, true);
    const map = parseGroqBatchJson(content);
    if (!map || map.size === 0) {
      throw new Error('AI JSON parse failed');
    }
    return { map, provider, modelUsed };
  }

  async function translateWithGoogle(text, sourceLang = 'auto', targetLang = 'vi') {
    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 12000);
    try {
      const url =
        `https://translate.googleapis.com/translate_a/single?client=gtx` +
        `&sl=${encodeURIComponent(sourceLang)}&tl=${encodeURIComponent(targetLang)}&dt=t&q=${encodeURIComponent(text)}`;
      const res = await fetch(url, { signal: controller.signal });
      if (!res.ok) throw new Error(`Google HTTP ${res.status}`);
      const data = await res.json();
      if (!Array.isArray(data) || !Array.isArray(data[0])) {
        throw new Error('Unexpected Google response');
      }
      const translatedText = data[0].map((seg) => (Array.isArray(seg) ? seg[0] || '' : '')).join('');
      const detectedLang = typeof data[2] === 'string' ? normalizeLang(data[2]) : 'auto';
      return { text: translatedText, detectedLang };
    } finally {
      clearTimeout(timeout);
    }
  }

  function resolveGoogleSourceParam(item) {
    if (!item || item.isMixed || (item.confidence || 0) < 0.72) return 'auto';
    const norm = normalizeLang(item.detectedLang);
    if (!norm || norm === 'auto' || norm === 'vi') return 'auto';
    return getLangInfo(norm).googleCode || 'auto';
  }

  async function handleTranslateBatch(req) {
    await ensureCacheLoaded();
    const settings = await getSettings();
    const items = Array.isArray(req.items) ? req.items : [];
    const chatContext = req.chatContext || null;
    const contextSnippets = Array.isArray(req.contextSnippets) ? req.contextSnippets.slice(-6) : [];
    const effectiveEngine = resolveEffectiveEngine(settings);
    const effectiveTone = resolveEffectiveTone(settings.tone, chatContext);
    const pronounMode = chatContext?.pronounMode || 'auto';
    const glossaryHash = parseCustomGlossary(settings.customGlossary || '').hash;

    const results = new Map();
    const pendingForApi = [];
    let engineUsed = effectiveEngine;
    let statusNote = '';

    for (const item of items) {
      if (!item || !item.text) continue;
      const srcLang = normalizeLang(item.detectedLang || 'auto');
      let cachedEngine = effectiveEngine;
      let cacheKey = buildCacheKey(effectiveEngine, settings, item.kind, srcLang, effectiveTone, item.text, pronounMode, glossaryHash);
      let cached = readCachedValue(memoryCache.get(cacheKey), srcLang);
      if (!cached && effectiveEngine !== 'google') {
        for (const altProv of getProviderOrder(settings)) {
          if (altProv === effectiveEngine) continue;
          const altKey = buildCacheKey(altProv, settings, item.kind, srcLang, effectiveTone, item.text, pronounMode, glossaryHash);
          const altCached = readCachedValue(memoryCache.get(altKey), srcLang);
          if (altCached) {
            cached = altCached;
            cachedEngine = altProv;
            break;
          }
        }
      }
      if (cached) {
        results.set(item.id, { vi: cached.vi, lang: cached.lang, engine: cachedEngine, cached: true });
      } else {
        pendingForApi.push({ ...item, detectedLang: srcLang });
      }
    }

    if (pendingForApi.length > 0) {
      const canTryAi =
        (effectiveEngine === 'groq' || effectiveEngine === 'gemini') &&
        getProviderOrder(settings).length > 0 &&
        hasAvailableAiSlot(settings);

      let missingAfterAi = pendingForApi;

      if (canTryAi) {
        try {
          const { map: aiMap, provider } = await translateBatchWithGroq(pendingForApi, settings, chatContext, contextSnippets);
          const stillMissing = [];
          for (const item of pendingForApi) {
            const parsedEntry = aiMap.get(item.id);
            if (parsedEntry && typeof parsedEntry.vi === 'string' && parsedEntry.vi.trim()) {
              const verifiedLang = parsedEntry.lang && parsedEntry.lang !== 'auto'
                ? parsedEntry.lang
                : normalizeLang(item.detectedLang || 'auto');
              const entryObj = { vi: parsedEntry.vi, lang: verifiedLang };
              const cacheKey = buildCacheKey(provider, settings, item.kind, item.detectedLang, effectiveTone, item.text, pronounMode, glossaryHash);
              setCacheEntry(cacheKey, entryObj);
              if (verifiedLang !== item.detectedLang) {
                const verifiedKey = buildCacheKey(provider, settings, item.kind, verifiedLang, effectiveTone, item.text, pronounMode, glossaryHash);
                setCacheEntry(verifiedKey, entryObj);
              }
              results.set(item.id, { vi: parsedEntry.vi, lang: verifiedLang, engine: provider, cached: false });
            } else {
              stillMissing.push(item);
            }
          }
          missingAfterAi = stillMissing;
          engineUsed = provider;
        } catch (err) {
          if (err.status === 429) {
            statusNote = 'rate_limited';
          } else if (err.status === 401 || err.status === 403) {
            statusNote = 'invalid_key';
          } else {
            statusNote = 'groq_error';
          }
          if (!settings.fallbackToGoogle) {
            return {
              ok: false,
              error: err.message,
              statusNote,
              results: Object.fromEntries(results),
            };
          }
        }
      } else if ((effectiveEngine === 'groq' || effectiveEngine === 'gemini') && allKeysAuthBlocked(settings)) {
        statusNote = 'invalid_key';
      } else if ((effectiveEngine === 'groq' || effectiveEngine === 'gemini') && !hasAvailableAiSlot(settings)) {
        statusNote = 'rate_limited';
      }

      if (missingAfterAi.length > 0 && (effectiveEngine === 'google' || settings.fallbackToGoogle)) {
        engineUsed = canTryAi && !statusNote ? `${engineUsed}+google` : 'google';
        const CONCURRENCY = 4;
        for (let i = 0; i < missingAfterAi.length; i += CONCURRENCY) {
          const chunk = missingAfterAi.slice(i, i + CONCURRENCY);
          await Promise.all(
            chunk.map(async (item) => {
              const gKey = buildCacheKey('google', settings, item.kind, item.detectedLang, 'vi', item.text);
              const cachedG = readCachedValue(memoryCache.get(gKey), item.detectedLang);
              if (cachedG) {
                results.set(item.id, { vi: cachedG.vi, lang: cachedG.lang, engine: 'google', cached: true });
                return;
              }
              try {
                const sl = resolveGoogleSourceParam(item);
                const gOut = await translateWithGoogle(item.text, sl, 'vi');
                if (gOut && gOut.text && gOut.text.trim()) {
                  const finalLang =
                    gOut.detectedLang && gOut.detectedLang !== 'auto'
                      ? gOut.detectedLang
                      : normalizeLang(item.detectedLang || 'auto');
                  const entryObj = { vi: gOut.text, lang: finalLang };
                  setCacheEntry(gKey, entryObj);
                  results.set(item.id, { vi: gOut.text, lang: finalLang, engine: 'google', cached: false });
                }
              } catch (_) {
                // Leave item failed silently so caller can retry on next view
              }
            })
          );
        }
      }
    }

    return {
      ok: true,
      engineUsed,
      statusNote,
      results: Object.fromEntries(results),
    };
  }

  function resolveOutgoingTargetMeta(requestedTarget, settings, chatContext) {
    let targetCode = normalizeLang(requestedTarget || settings.outgoingTargetLang || 'auto');
    if (targetCode === 'auto') {
      const dom = normalizeLang(chatContext?.dominantLang || 'auto');
      const sec = normalizeLang(chatContext?.secondaryLang || 'auto');
      if (dom !== 'auto' && dom !== 'vi') targetCode = dom;
      else if (dom === 'vi' && sec !== 'auto' && sec !== 'vi') targetCode = sec;
      else targetCode = 'en';
    }
    return getLangInfo(targetCode);
  }

  const VIBE_INSTRUCTIONS = {
    casual: 'Natural, relaxed, everyday conversational style like native speakers chatting casually.',
    friendly: 'Warm, friendly, approachable tone — attentive and pleasant without sounding overly formal.',
    playful: 'Playful, witty, light-hearted chat tone with natural banter when appropriate.',
    polite: 'Polite, respectful, clear, and well-mannered tone.',
    tech: 'Tech/Crypto-savvy tone: keep standard industry terms (Wallet, Token, Airdrop, DeFi, Thread, DM, Bug, PR) natural.',
  };

  function resolveVibeInstruction(vibe) {
    return VIBE_INSTRUCTIONS[vibe] || VIBE_INSTRUCTIONS.casual;
  }

  function buildOutgoingSystemPrompt(targetMeta, vibe, settings, recentMessages) {
    const vibeDesc = resolveVibeInstruction(vibe);
    const glossary = parseCustomGlossary(settings?.customGlossary || '');
    const allowMirror =
      settings?.mirrorPartnerStyle !== false &&
      Array.isArray(recentMessages) &&
      recentMessages.length > 0 &&
      (vibe === 'casual' || vibe === 'friendly' || vibe === 'playful');

    const lines = [
      `You are a bilingual native localization specialist who translate Vietnamese messages into ultra-natural, idiomatic ${targetMeta.groqName} suitable for Telegram chats and groups.`,
      `Tone / Vibe: ${vibeDesc}`,
    ];
    if (allowMirror) {
      lines.push(
        'CHAMELEON STYLE MIRRORING: Analyze the texting style of [Họ] in recentMessages (casing, contractions like u/ur/kinda/tbh, sentence length, emoji level, casualness) and mirror that exact natural register so the user blends in 100% as a native speaker — never stiff or textbook.'
      );
    }
    lines.push(
      'ANTI-VIETLISH & TYPO REPAIR: Automatically repair Vietnamese typos, missing accents, or teencode (e.g. "mavel" -> "Marvel", "ko bt" -> "không biết") in context, and localize idioms/terms naturally (e.g. "phim tâm lý" -> "dramas / psychological thrillers", NEVER literal "psychological").',
      'Preserve emojis, @mentions, #hashtags, $cashtags, URLs, and line breaks.'
    );
    if (glossary.text) {
      lines.push(`User Custom Glossary (must honor): ${glossary.text}.`);
    }
    lines.push(
      'HONEST BACK-TRANSLATION: "backVi" and "altBackVi" MUST faithfully translate "best" and "alt" BACK into natural Vietnamese so the user sees the true nuance the recipient will read (NEVER copy-paste the user\'s raw typo-filled Vietnamese).',
      'CULTURAL RISK CHECK: If the user\'s input could sound rude, awkward, overly blunt, or strangely NSFW/ambiguous in the target culture, write a brief helpful Vietnamese warning in "warning"; otherwise "".',
      'Return ONLY a valid JSON object with exact keys: {"best":"...","alt":"...","backVi":"...","altBackVi":"...","note":"...","warning":"..."}.'
    );
    return lines.join('\n');
  }

  function parseOutgoingResponse(raw, targetMeta, modelUsed, provider = 'groq') {
    const parsed = parseGroqObjectJson(raw);
    if (parsed && (typeof parsed.best === 'string' || typeof parsed.translated === 'string')) {
      const best = (parsed.best || parsed.translated || '').trim();
      const alt = typeof parsed.alt === 'string' ? parsed.alt.trim() : '';
      const backVi = typeof parsed.backVi === 'string' ? parsed.backVi.trim() : '';
      const altBackVi = typeof parsed.altBackVi === 'string' ? parsed.altBackVi.trim() : '';
      const note = typeof parsed.note === 'string' ? parsed.note.trim() : '';
      const warning = typeof parsed.warning === 'string' ? parsed.warning.trim() : '';
      if (best) {
        return {
          ok: true,
          translated: best,
          alt,
          backVi,
          altBackVi,
          note,
          warning,
          targetCode: targetMeta.code,
          targetName: targetMeta.viName,
          engine: provider,
          modelUsed,
        };
      }
    }
    const plain = stripThinkingTags(raw);
    if (plain) {
      return {
        ok: true,
        translated: plain,
        alt: '',
        backVi: '',
        altBackVi: '',
        note: '',
        warning: '',
        targetCode: targetMeta.code,
        targetName: targetMeta.viName,
        engine: provider,
        modelUsed,
      };
    }
    return null;
  }

  async function handleTranslateOutgoing(req) {
    const settings = await getSettings();
    const text = (req.text || '').trim();
    if (!text) return { ok: false, error: 'Chưa nhập nội dung cần dịch.' };

    const targetMeta = resolveOutgoingTargetMeta(req.targetLang, settings, req.chatContext);
    const effectiveEngine = resolveEffectiveEngine(settings);
    const vibe = req.vibe || settings.outgoingVibe || 'casual';
    const recentMessages = formatContextSnippets(req.recentMessages || []);
    const replyTo = req.replyTo ? String(req.replyTo).trim().slice(0, 280) : '';

    if (
      (effectiveEngine === 'groq' || effectiveEngine === 'gemini') &&
      getProviderOrder(settings).length > 0 &&
      hasAvailableAiSlot(settings)
    ) {
      try {
        const userPayload = { text };
        if (replyTo) userPayload.replyTo = replyTo;
        if (recentMessages.length > 0) userPayload.recentMessages = recentMessages.slice(-8);
        if (req.chatContext?.chatTitle) userPayload.chatWith = String(req.chatContext.chatTitle).slice(0, 60);

        const messages = [
          { role: 'system', content: buildOutgoingSystemPrompt(targetMeta, vibe, settings, recentMessages) },
          { role: 'user', content: JSON.stringify(userPayload) },
        ];
        const { content, modelUsed, provider } = await callAiWithFailover(settings, messages, true);
        const out = parseOutgoingResponse(content, targetMeta, modelUsed, provider);
        if (out) return out;
      } catch (err) {
        if (!settings.fallbackToGoogle) {
          return { ok: false, error: formatFriendlyAiError(err, err.message) };
        }
      }
    }

    try {
      const targetGoogleCode = targetMeta.googleCode || 'en';
      const gOut = await translateWithGoogle(text, 'vi', targetGoogleCode);
      const translated = (gOut.text || '').trim();
      let backVi = '';
      if (translated && targetGoogleCode !== 'vi') {
        try {
          const rev = await translateWithGoogle(translated, targetGoogleCode, 'vi');
          backVi = (rev.text || '').trim();
        } catch (_) {
          // Reverse check is best-effort
        }
      }
      return {
        ok: true,
        translated,
        alt: '',
        backVi,
        altBackVi: '',
        note: '',
        warning: '',
        targetCode: targetMeta.code,
        targetName: targetMeta.viName,
        engine: 'google',
      };
    } catch (err) {
      return { ok: false, error: err.message };
    }
  }

  const REFINE_INSTRUCTIONS = {
    shorter: 'Make the reply noticeably shorter, punchier, and more natural for fast texting while keeping the core meaning.',
    more_native: 'Rewrite so it sounds 100% like an authentic native speaker texting casually — idiomatic, effortless, zero textbook stiffness.',
    warmer: 'Make the tone warmer, friendlier, more charming and engaging.',
    more_polite: 'Make the tone more polite, respectful, and polished.',
    rephrase: 'Provide a completely fresh, alternative natural phrasing with the same core meaning.',
  };

  async function handleRefineOutgoing(req) {
    const settings = await getSettings();
    const draft = (req.draft || '').trim();
    const viSource = (req.viSource || '').trim();
    if (!draft && !viSource) return { ok: false, error: 'Chưa có câu để tinh chỉnh.' };

    if (getProviderOrder(settings).length === 0) {
      return { ok: false, error: 'Tính năng tinh chỉnh thông minh cần Groq hoặc Gemini API Key.' };
    }

    const targetMeta = resolveOutgoingTargetMeta(req.targetLang, settings, req.chatContext);
    const vibe = req.vibe || settings.outgoingVibe || 'casual';
    const recentMessages = formatContextSnippets(req.recentMessages || []);
    const replyTo = req.replyTo ? String(req.replyTo).trim().slice(0, 280) : '';
    const goal = REFINE_INSTRUCTIONS[req.instruction] || REFINE_INSTRUCTIONS.rephrase;

    try {
      const userPayload = {
        currentDraft: draft,
        originalVietnamese: viSource || undefined,
        instruction: goal,
        replyTo: replyTo || undefined,
        recentMessages: recentMessages.length > 0 ? recentMessages.slice(-8) : undefined,
      };
      const messages = [
        {
          role: 'system',
          content:
            buildOutgoingSystemPrompt(targetMeta, vibe, settings, recentMessages) +
            `\nREFINE TASK: Apply the user's "instruction" to improve "currentDraft" (keeping fidelity to "originalVietnamese" if provided).`,
        },
        { role: 'user', content: JSON.stringify(userPayload) },
      ];
      const { content, modelUsed, provider } = await callAiWithFailover(settings, messages, true);
      const out = parseOutgoingResponse(content, targetMeta, modelUsed, provider);
      if (out) return out;
      return { ok: false, error: 'Không tinh chỉnh được câu trả lời.' };
    } catch (err) {
      return { ok: false, error: formatFriendlyAiError(err, 'Lỗi tinh chỉnh câu trả lời.') };
    }
  }

  async function handleSuggestReplies(req) {
    const settings = await getSettings();
    if (getProviderOrder(settings).length === 0) {
      return { ok: false, error: 'Tính năng gợi ý trả lời cần Groq hoặc Gemini API Key.' };
    }
    if (!hasAvailableAiSlot(settings)) {
      return { ok: false, error: 'AI tạm hết lượt miễn phí lúc này — đợi vài phút hoặc thêm Gemini / Groq Key trong Popup cài đặt.' };
    }

    const targetMeta = resolveOutgoingTargetMeta(req.targetLang, settings, req.chatContext);
    const vibe = req.vibe || settings.outgoingVibe || 'casual';
    const vibeDesc = resolveVibeInstruction(vibe);
    const recentMessages = formatContextSnippets(req.recentMessages || []);
    const replyTo = req.replyTo ? String(req.replyTo).trim().slice(0, 280) : '';
    const glossary = parseCustomGlossary(settings.customGlossary || '');

    if (recentMessages.length === 0 && !replyTo) {
      return { ok: false, error: 'Chưa có nội dung tin nhắn gần đây để gợi ý trả lời.' };
    }

    try {
      const userPayload = {
        targetLanguage: targetMeta.groqName,
        replyTo: replyTo || undefined,
        recentMessages: recentMessages.slice(-8),
        chatWith: req.chatContext?.chatTitle ? String(req.chatContext.chatTitle).slice(0, 60) : undefined,
      };
      const messages = [
        {
          role: 'system',
          content:
            `You help a Vietnamese user reply naturally in Telegram chats in ${targetMeta.groqName}.\n` +
            `Preferred tone: ${vibeDesc}\n` +
            (settings.mirrorPartnerStyle !== false ? 'Mirror the casual texting style of [Họ] when appropriate.\n' : '') +
            (glossary.text ? `Custom glossary: ${glossary.text}\n` : '') +
            `Based on the conversation history (and "replyTo" if provided), generate exactly 3 distinct, natural reply options.\n` +
            `Return ONLY a valid JSON object:\n` +
            `{"suggestions":[{"label":"😊 Thân mật","vi":"Nghĩa tiếng Việt ngắn gọn","foreign":"Natural reply in ${targetMeta.groqName}"},{"label":"❓ Hỏi lại","vi":"...","foreign":"..."},{"label":"😄 Hài hước","vi":"...","foreign":"..."}]}`,
        },
        { role: 'user', content: JSON.stringify(userPayload) },
      ];
      const { content, provider } = await callAiWithFailover(settings, messages, true);
      const parsed = parseGroqObjectJson(content);
      const list = Array.isArray(parsed?.suggestions) ? parsed.suggestions : [];
      const suggestions = list
        .filter((item) => item && typeof item.foreign === 'string' && item.foreign.trim())
        .slice(0, 3)
        .map((item, idx) => ({
          label: String(item.label || `Gợi ý ${idx + 1}`).trim(),
          vi: String(item.vi || '').trim(),
          foreign: item.foreign.trim(),
        }));
      if (suggestions.length === 0) {
        return { ok: false, error: 'Không tạo được gợi ý trả lời phù hợp.' };
      }
      return {
        ok: true,
        suggestions,
        targetCode: targetMeta.code,
        targetName: targetMeta.viName,
        engine: provider,
      };
    } catch (err) {
      return { ok: false, error: formatFriendlyAiError(err, 'Lỗi tạo gợi ý trả lời.') };
    }
  }

  async function handleExplainMessage(req) {
    await ensureCacheLoaded();
    const settings = await getSettings();
    const text = (req.text || '').trim();
    if (!text) return { ok: false, error: 'Không có nội dung để giải thích.' };

    const langScope = normalizeLang(req.detectedLang || 'auto');
    const cacheKey = `explain:${settings.groqModel}:${settings.geminiModel}:${makeTextHash(`${text}|${langScope}`)}`;
    const cached = memoryCache.get(cacheKey);
    if (cached && typeof cached === 'object' && cached.summary) {
      return { ok: true, explanation: cached, cached: true };
    }

    if (getProviderOrder(settings).length === 0) {
      return { ok: false, error: 'Tính năng giải thích sắc thái & tiếng lóng cần Groq hoặc Gemini API Key.' };
    }
    if (!hasAvailableAiSlot(settings)) {
      return { ok: false, error: 'AI tạm hết lượt miễn phí lúc này — đợi vài phút hoặc thêm Gemini / Groq Key trong Popup cài đặt.' };
    }

    try {
      const userPayload = {
        message: text,
        detectedLang: langScope,
        translatedVi: req.translatedVi || undefined,
      };
      const messages = [
        {
          role: 'system',
          content:
            'Bạn là chuyên gia ngôn ngữ & văn hóa mạng xã hội quốc tế (Telegram, slang, viết tắt, sắc thái cảm xúc). ' +
            'Hãy giải thích ngắn gọn, dễ hiểu cho người Việt ý định, sắc thái, các từ lóng/viết tắt trong tin nhắn, và gợi ý cách đáp lại tự nhiên.\n' +
            'Chỉ trả về DUY NHẤT JSON object:\n' +
            '{"summary":"Giải thích sắc thái & ý định (1-2 câu tiếng Việt)","slang":[{"term":"từ lóng/viết tắt","meaning":"nghĩa tiếng Việt dễ hiểu"}],"tip":"Gợi ý ngắn cách trả lời cho tự nhiên"}',
        },
        { role: 'user', content: JSON.stringify(userPayload) },
      ];
      const { content } = await callAiWithFailover(settings, messages, true);
      const parsed = parseGroqObjectJson(content);
      if (!parsed || typeof parsed.summary !== 'string' || !parsed.summary.trim()) {
        return { ok: false, error: 'Không phân tích được sắc thái tin nhắn.' };
      }
      const explanation = {
        summary: parsed.summary.trim(),
        slang: Array.isArray(parsed.slang)
          ? parsed.slang
              .filter((s) => s && typeof s.term === 'string' && typeof s.meaning === 'string')
              .slice(0, 6)
              .map((s) => ({ term: s.term.trim(), meaning: s.meaning.trim() }))
          : [],
        tip: typeof parsed.tip === 'string' ? parsed.tip.trim() : '',
      };
      setCacheEntry(cacheKey, explanation);
      return { ok: true, explanation, cached: false };
    } catch (err) {
      return { ok: false, error: formatFriendlyAiError(err, 'Lỗi phân tích tin nhắn.') };
    }
  }

  async function handleTestGroqKey(req) {
    const keys = parseApiKeys(req.groqApiKey || '');
    if (keys.length === 0) {
      return { ok: false, error: 'Vui lòng nhập Groq API Key trước.' };
    }
    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 12000);
    try {
      const res = await fetch(GROQ_MODELS_URL, {
        headers: { Authorization: `Bearer ${keys[0]}` },
        signal: controller.signal,
      });
      if (!res.ok) {
        const txt = await res.text().catch(() => '');
        return {
          ok: false,
          error: res.status === 401 ? 'API Key không hợp lệ (401).' : `Lỗi Groq HTTP ${res.status}: ${txt.slice(0, 120)}`,
        };
      }
      const data = await res.json();
      const models = (data?.data || [])
        .map((m) => m.id)
        .filter((id) => id && !/whisper|guard|tts|playai|orpheus|safeguard/i.test(id))
        .sort();
      clearProviderCooldowns('groq');
      return { ok: true, models, keyCount: keys.length };
    } catch (err) {
      return { ok: false, error: `Không kết nối được Groq: ${err.message}` };
    } finally {
      clearTimeout(timeout);
    }
  }

  async function handleTestGeminiKey(req) {
    const keys = parseApiKeys(req.geminiApiKey || '');
    if (keys.length === 0) {
      return { ok: false, error: 'Vui lòng nhập Google Gemini API Key trước.' };
    }
    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 12000);
    try {
      const res = await fetch(`${GEMINI_API_BASE}?key=${encodeURIComponent(keys[0])}`, {
        signal: controller.signal,
      });
      if (!res.ok) {
        const txt = await res.text().catch(() => '');
        return {
          ok: false,
          error: res.status === 400 || res.status === 403 ? 'Gemini API Key không hợp lệ.' : `Lỗi Gemini HTTP ${res.status}: ${txt.slice(0, 120)}`,
        };
      }
      const data = await res.json();
      const models = (data?.models || [])
        .filter((m) => Array.isArray(m.supportedGenerationMethods) && m.supportedGenerationMethods.includes('generateContent'))
        .map((m) => String(m.name || '').replace(/^models\//, ''))
        .filter((id) => /^gemini-/i.test(id) && !/embedding|imagen|veo|aqa|tts/i.test(id))
        .sort((a, b) => {
          if (a === 'gemini-flash-lite-latest') return -1;
          if (b === 'gemini-flash-lite-latest') return 1;
          return a.localeCompare(b);
        });
      clearProviderCooldowns('gemini');
      return { ok: true, models, keyCount: keys.length };
    } catch (err) {
      return { ok: false, error: `Không kết nối được Gemini: ${err.message}` };
    } finally {
      clearTimeout(timeout);
    }
  }

  async function getChatProfilesStats() {
    if (!hasChromeRuntime()) return { ok: true, count: 0 };
    const data = await chrome.storage.local.get(CHAT_PROFILES_STORAGE_KEY);
    const arr = data[CHAT_PROFILES_STORAGE_KEY];
    return { ok: true, count: Array.isArray(arr) ? arr.length : 0 };
  }

  async function clearChatProfiles() {
    if (hasChromeRuntime()) {
      await chrome.storage.local.remove(CHAT_PROFILES_STORAGE_KEY);
    }
    return { ok: true };
  }

  if (typeof chrome !== 'undefined' && chrome.runtime && chrome.runtime.onMessage) {
    chrome.runtime.onMessage.addListener((message, _sender, sendResponse) => {
      if (!message || !message.type) return false;

      (async () => {
        try {
          if (message.type === 'GET_SETTINGS') {
            await ensureCacheLoaded();
            const settings = await getSettings();
            sendResponse({
              ok: true,
              settings,
              effectiveEngine: resolveEffectiveEngine(settings),
              hasGroq: parseApiKeys(settings.groqApiKey).length > 0,
              hasGemini: parseApiKeys(settings.geminiApiKey).length > 0,
              cacheSize: memoryCache.size,
            });
          } else if (message.type === 'SAVE_SETTINGS') {
            const settings = await saveSettings(message.settings || {});
            sendResponse({
              ok: true,
              settings,
              effectiveEngine: resolveEffectiveEngine(settings),
              hasGroq: parseApiKeys(settings.groqApiKey).length > 0,
              hasGemini: parseApiKeys(settings.geminiApiKey).length > 0,
            });
          } else if (message.type === 'TRANSLATE_BATCH') {
            sendResponse(await handleTranslateBatch(message));
          } else if (message.type === 'TRANSLATE_OUTGOING') {
            sendResponse(await handleTranslateOutgoing(message));
          } else if (message.type === 'REFINE_OUTGOING') {
            sendResponse(await handleRefineOutgoing(message));
          } else if (message.type === 'SUGGEST_REPLIES') {
            sendResponse(await handleSuggestReplies(message));
          } else if (message.type === 'EXPLAIN_MESSAGE') {
            sendResponse(await handleExplainMessage(message));
          } else if (message.type === 'TEST_GROQ_KEY') {
            sendResponse(await handleTestGroqKey(message));
          } else if (message.type === 'TEST_GEMINI_KEY') {
            sendResponse(await handleTestGeminiKey(message));
          } else if (message.type === 'CLEAR_CACHE') {
            sendResponse(await clearCache());
          } else if (message.type === 'GET_CHAT_PROFILES_STATS') {
            sendResponse(await getChatProfilesStats());
          } else if (message.type === 'CLEAR_CHAT_PROFILES') {
            sendResponse(await clearChatProfiles());
          } else {
            sendResponse({ ok: false, error: 'Unknown message type' });
          }
        } catch (err) {
          sendResponse({ ok: false, error: err?.message || String(err) });
        }
      })();

      return true;
    });
  }

  const exportsApi = {
    DEFAULT_SETTINGS,
    makeTextHash,
    buildCacheKey,
    parseApiKeys,
    parseRateLimitWaitMs,
    parseCustomGlossary,
    buildPronounInstruction,
    getGroqFailoverChain,
    getGeminiFailoverChain,
    resolveReasoningEffort,
    resolveEffectiveTone,
    buildGroqSystemPrompt,
    parseGroqBatchJson,
    parseGroqObjectJson,
    resolveEffectiveEngine,
    callGeminiWithFailover,
    callAiWithFailover,
    resolveGoogleSourceParam,
    resolveOutgoingTargetMeta,
    handleTranslateBatch,
    handleTranslateOutgoing,
    handleRefineOutgoing,
    handleSuggestReplies,
    handleExplainMessage,
    handleTestGroqKey,
    handleTestGeminiKey,
    getSettings,
    saveSettings,
    clearCache,
    getChatProfilesStats,
    clearChatProfiles,
  };

  if (typeof module !== 'undefined' && module.exports) {
    module.exports = exportsApi;
  } else {
    globalScope.TgViBackground = exportsApi;
  }
})(typeof self !== 'undefined' ? self : globalThis);
