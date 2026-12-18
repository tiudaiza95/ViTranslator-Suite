(function (globalScope) {
  'use strict';

  const VI_UNIQUE_CHAR_RE = /[đĐăĂơƠưƯạảấầẩẫậắằẳẵặẹẻẽếềểễệỉịọỏốồổỗộớờởỡợụủứừửữựỳỵỷỹ]/;
  const VI_STUDIO_ACCENT_WORD_RE =
    /(?:^|[\s,.;:!?()'"-])(tôi|mình|bạn|cậu|anh|em|chị|hài|tâm|lý|này|kia|đây|đó|không|được|chào|cảm|ơn|thích|phim|xem|nói|làm|gì|sao|thế|vậy|nhé|nha|với|của|cho|rồi|đang|nhưng|mà|vì|nên|rất|quá|lắm|thật|luôn|chưa|cũng|có|là|và|ở|về|nếu|khi|nào|đâu|ai|hả|ừ|ờ|vâng|dạ|tớ|bọn|mọi|người|hôm|nay|mai|đẹp|vui|buồn|ngon|khỏe|ổn)(?=$|[\s,.;:!?()'"-])/i;
  const VI_UNACCENTED_CLEAR_WORDS = new Set([
    'chao', 'minh', 'khong', 'duoc', 'lam', 'gi', 'dang', 'thich', 'xem', 'phim',
    'toi', 'cam', 'on', 'nha', 'nhe', 'roi', 'vay', 'sao', 'nhung', 'nguoi',
    'viet', 'hom', 'nay', 'mai', 'tuyet', 'qua', 'vui', 'buon', 'ngu', 'uong',
    'choi', 'hoi', 'noi', 'nghe', 'hieu', 'biet', 'muon', 'can', 'nho', 'yeu',
    'thuong', 'hen', 'gap', 'lai', 'cau', 'khoe', 'khum', 'ko', 'dc', 'vs', 'mk',
  ]);

  const VIBES = [
    { id: 'casual', label: 'Tự nhiên' },
    { id: 'friendly', label: 'Thân mật' },
    { id: 'playful', label: 'Hài hước' },
    { id: 'polite', label: 'Lịch sự' },
    { id: 'tech', label: 'Tech' },
  ];

  const LANG_OPTIONS = [
    { value: 'auto', label: 'Tự động theo chat (Tiếng Anh)' },
    { value: 'en', label: 'Tiếng Anh (English)' },
    { value: 'zh-CN', label: 'Tiếng Trung Giản thể' },
    { value: 'zh-TW', label: 'Tiếng Trung Phồn thể' },
    { value: 'ru', label: 'Tiếng Nga (Русский)' },
    { value: 'ja', label: 'Tiếng Nhật (日本語)' },
    { value: 'ko', label: 'Tiếng Hàn (한국어)' },
    { value: 'id', label: 'Tiếng Indonesia' },
    { value: 'th', label: 'Tiếng Thái' },
    { value: 'es', label: 'Tiếng Tây Ban Nha' },
    { value: 'fr', label: 'Tiếng Pháp' },
    { value: 'de', label: 'Tiếng Đức' },
    { value: 'tr', label: 'Tiếng Thổ Nhĩ Kỳ' },
  ];

  function shouldAutoTranslateComposerText(text, targetCode, lastInsertedForeignText, detector) {
    const trimmed = (text || '').trim();
    if (!trimmed) return false;
    if (/^(\/|https?:\/\/|t\.me\/|x\.com\/|twitter\.com\/)/i.test(trimmed)) return false;
    if (targetCode === 'vi') return false;
    if (lastInsertedForeignText && trimmed === String(lastInsertedForeignText).trim()) return false;

    const det = detector && typeof detector.detectTextLanguage === 'function'
      ? detector.detectTextLanguage(trimmed)
      : null;

    if (det) {
      if (det.isVietnamese && !det.isMixed) return true;
      if (det.isUnaccentedVi) return true;
      const stats = det.scriptStats || {};
      const nonLatin =
        (stats.han || 0) +
        (stats.hiragana || 0) +
        (stats.katakana || 0) +
        (stats.hangul || 0) +
        (stats.cyrillic || 0) +
        (stats.thai || 0) +
        (stats.arabic || 0) +
        (stats.devanagari || 0);
      if (nonLatin > (stats.latin || 0)) return false;
    }

    if (VI_UNIQUE_CHAR_RE.test(trimmed)) return true;
    if (VI_STUDIO_ACCENT_WORD_RE.test(trimmed)) return true;

    const words = trimmed
      .toLowerCase()
      .split(/[\s,.;:!?()'"/-]+/)
      .filter(Boolean);
    let clearViHits = 0;
    for (const w of words) {
      if (VI_UNACCENTED_CLEAR_WORDS.has(w)) clearViHits++;
    }
    if (clearViHits >= 2) return true;

    return false;
  }

  function createStudio(adapter) {
    const p = adapter.prefix || 'xvi';
    const Detector = adapter.detector;
    const POS_KEY = `${p}_studio_pos_v1`;
    const HISTORY_KEY = `${p}_history_v1`;
    const PHRASES_KEY = `${p}_phrases_v1`;

    let studioEl = null;
    let inlineToastEl = null;
    let explainPopoverEl = null;

    let replyToText = '';
    let activeVibe = adapter.getSettings()?.outgoingVibe || 'casual';
    let lastResult = { best: '', alt: '', backVi: '', altBackVi: '', note: '', warning: '', viSource: '', targetCode: 'en' };
    let activeTab = 'best'; // 'best' | 'alt'
    let activeDrawer = ''; // '' | 'history' | 'phrases'
    let moreExpanded = false;
    let liveTimer = null;
    let translateSeq = 0;
    let lastInsertedForeignText = '';

    let historyList = [];
    let phrasesList = [];

    const handledKeyEvents = new WeakSet();
    let inlineOriginalVi = '';
    let inlineLastResult = null;
    let inlineActiveVariant = 'best';
    let inlineComposerEl = null;
    let inlineToastHideTimer = null;
    let isInlineTranslating = false;
    let isProgrammaticSend = false;

    function loadStorageLists() {
      if (typeof chrome === 'undefined' || !chrome.storage?.local) return;
      chrome.storage.local.get([HISTORY_KEY, PHRASES_KEY], (data) => {
        if (Array.isArray(data?.[HISTORY_KEY])) historyList = data[HISTORY_KEY].slice(0, 15);
        if (Array.isArray(data?.[PHRASES_KEY])) phrasesList = data[PHRASES_KEY].slice(0, 30);
        renderDrawer();
      });
    }

    function saveHistoryItem(vi, foreign) {
      if (!vi || !foreign) return;
      const cleanVi = vi.trim();
      const cleanForeign = foreign.trim();
      historyList = [
        { vi: cleanVi, foreign: cleanForeign, ts: Date.now() },
        ...historyList.filter((it) => it.foreign !== cleanForeign),
      ].slice(0, 15);
      if (typeof chrome !== 'undefined' && chrome.storage?.local) {
        chrome.storage.local.set({ [HISTORY_KEY]: historyList });
      }
      renderDrawer();
    }

    function saveFavoritePhrase(vi, foreign) {
      if (!foreign) return;
      const cleanVi = (vi || foreign).trim();
      const cleanForeign = foreign.trim();
      phrasesList = [
        { vi: cleanVi, foreign: cleanForeign, ts: Date.now() },
        ...phrasesList.filter((it) => it.foreign !== cleanForeign),
      ].slice(0, 30);
      if (typeof chrome !== 'undefined' && chrome.storage?.local) {
        chrome.storage.local.set({ [PHRASES_KEY]: phrasesList });
      }
      renderDrawer();
    }

    function setStatus(msg, type = '') {
      if (!studioEl) return;
      const el = studioEl.querySelector(`#${p}-studio-status`);
      if (!el) return;
      el.textContent = msg || '';
      el.className = `vi-studio-status${type ? ` is-${type}` : ''}`;
    }

    function syncContext() {
      if (!studioEl) return;
      const s = adapter.getSettings() || {};
      const ctx = adapter.getActiveChat();

      activeVibe = s.outgoingVibe || activeVibe || 'casual';
      studioEl.querySelectorAll('.vi-vibe-chip').forEach((chip) => {
        chip.classList.toggle('is-active', chip.dataset.vibe === activeVibe);
      });

      const pinBtn = studioEl.querySelector(`#${p}-studio-pin`);
      if (pinBtn) {
        const pinned = s.studioPinned !== false;
        pinBtn.classList.toggle('is-pinned', pinned);
        pinBtn.textContent = pinned ? '📌' : '📍';
        pinBtn.title = pinned
          ? 'Đang ghim: Giữ mở sau khi chèn/gửi (Bấm để bỏ ghim)'
          : 'Đang thả nổi: Tự đóng sau khi chèn/gửi (Bấm để ghim)';
      }

      const liveChk = studioEl.querySelector(`#${p}-studio-live`);
      if (liveChk) liveChk.checked = s.studioLiveTranslate === true;

      const badge = studioEl.querySelector(`#${p}-studio-chat-badge`);
      if (badge && ctx) {
        const titlePart = ctx.chatTitle ? `${ctx.chatTitle}` : 'Chat';
        const langCode = ctx.outgoingMeta?.shortLabel || 'EN';
        badge.textContent = `${titlePart} · ${langCode}`;
        badge.title = `Đang chat: ${titlePart} (${ctx.outgoingMeta?.viName || 'Tiếng Anh'})`;
      }

      const autoOpt = studioEl.querySelector(`#${p}-out-lang option[value="auto"]`);
      if (autoOpt && ctx?.outgoingMeta) {
        autoOpt.textContent = `Tự động (${ctx.outgoingMeta.viName})`;
      }

      const pronounSel = studioEl.querySelector(`#${p}-pronoun-select`);
      if (pronounSel) {
        pronounSel.value = ctx?.chatProfile?.pronounMode || 'auto';
      }
    }

    function updateReplyBanner() {
      if (!studioEl) return;
      const box = studioEl.querySelector(`#${p}-reply-ctx`);
      const txtEl = studioEl.querySelector(`#${p}-reply-text`);
      if (!box || !txtEl) return;
      if (replyToText) {
        box.classList.remove('is-hidden');
        txtEl.textContent = `Trả lời: "${replyToText}"`;
      } else {
        box.classList.add('is-hidden');
        txtEl.textContent = '';
      }
    }

    function renderDrawer() {
      if (!studioEl) return;
      const histBtn = studioEl.querySelector('[data-drawer="history"]');
      const phrBtn = studioEl.querySelector('[data-drawer="phrases"]');
      const body = studioEl.querySelector(`#${p}-drawer-body`);
      if (histBtn) histBtn.textContent = `Gần đây (${historyList.length})`;
      if (phrBtn) phrBtn.textContent = `Mẫu câu (${phrasesList.length})`;
      if (!body) return;

      if (!activeDrawer) {
        body.classList.add('is-hidden');
        histBtn?.classList.remove('is-active');
        phrBtn?.classList.remove('is-active');
        return;
      }

      body.classList.remove('is-hidden');
      histBtn?.classList.toggle('is-active', activeDrawer === 'history');
      phrBtn?.classList.toggle('is-active', activeDrawer === 'phrases');

      const items = activeDrawer === 'history' ? historyList : phrasesList;
      body.replaceChildren();
      if (!items.length) {
        const empty = document.createElement('div');
        empty.className = 'vi-drawer-empty';
        empty.textContent = activeDrawer === 'history'
          ? 'Chưa có lịch sử dịch gửi nào.'
          : 'Chưa có mẫu câu yêu thích. Bấm ⭐ sau khi dịch.';
        body.appendChild(empty);
        return;
      }

      for (const item of items) {
        const row = document.createElement('div');
        row.className = 'vi-drawer-item';
        const info = document.createElement('div');
        info.className = 'vi-drawer-item-text';
        const viLine = document.createElement('div');
        viLine.className = 'vi-drawer-item-vi';
        viLine.textContent = item.vi;
        const fLine = document.createElement('div');
        fLine.className = 'vi-drawer-item-foreign';
        fLine.textContent = item.foreign;
        info.appendChild(viLine);
        info.appendChild(fLine);

        const sendQuick = document.createElement('button');
        sendQuick.type = 'button';
        sendQuick.className = 'vi-mini-btn is-send';
        sendQuick.textContent = 'Chèn';
        sendQuick.title = 'Chèn ngay vào ô chat';
        sendQuick.addEventListener('click', (e) => {
          e.stopPropagation();
          insertOrSendText(item.foreign, item.vi, false);
        });

        row.appendChild(info);
        row.appendChild(sendQuick);
        row.addEventListener('click', () => {
          const inputEl = studioEl.querySelector(`#${p}-out-input`);
          const outEdit = studioEl.querySelector(`#${p}-output-edit`);
          const resultCard = studioEl.querySelector(`#${p}-result-card`);
          if (inputEl) inputEl.value = item.vi;
          lastResult = { best: item.foreign, alt: '', backVi: item.vi, altBackVi: '', note: '', warning: '', viSource: item.vi, targetCode: 'en' };
          activeTab = 'best';
          if (outEdit) outEdit.value = item.foreign;
          resultCard?.classList.remove('is-hidden');
          renderResultCard();
        });
        body.appendChild(row);
      }
    }

    function renderResultCard() {
      if (!studioEl) return;
      const hintEl = studioEl.querySelector(`#${p}-studio-hint`);
      const card = studioEl.querySelector(`#${p}-result-card`);
      const bestTab = studioEl.querySelector('[data-tab="best"]');
      const altTab = studioEl.querySelector('[data-tab="alt"]');
      const outEdit = studioEl.querySelector(`#${p}-output-edit`);
      const backEl = studioEl.querySelector(`#${p}-back-check`);
      const noteEl = studioEl.querySelector(`#${p}-note-line`);
      const warnEl = studioEl.querySelector(`#${p}-warning-line`);
      const insertBtn = studioEl.querySelector(`#${p}-out-insert`);
      const sendBtn = studioEl.querySelector(`#${p}-out-send`);
      const copyBtn = studioEl.querySelector(`#${p}-out-copy`);

      if (!lastResult.best) {
        hintEl?.classList.remove('is-hidden');
        card.classList.add('is-hidden');
        insertBtn.disabled = true;
        sendBtn.disabled = true;
        copyBtn.disabled = true;
        return;
      }

      hintEl?.classList.add('is-hidden');
      card.classList.remove('is-hidden');
      bestTab.classList.toggle('is-active', activeTab === 'best');
      if (lastResult.alt) {
        altTab.classList.remove('is-hidden');
        altTab.classList.toggle('is-active', activeTab === 'alt');
      } else {
        altTab.classList.add('is-hidden');
      }

      const isAlt = activeTab === 'alt' && Boolean(lastResult.alt);
      const activeText = isAlt ? lastResult.alt : lastResult.best;
      outEdit.value = activeText;

      const activeBackVi = isAlt ? (lastResult.altBackVi || lastResult.backVi) : lastResult.backVi;
      if (activeBackVi) {
        backEl.classList.remove('is-hidden');
        backEl.textContent = `🔍 Nghĩa thật: ${activeBackVi}`;
      } else {
        backEl.classList.add('is-hidden');
      }

      if (lastResult.note) {
        noteEl.classList.remove('is-hidden');
        noteEl.textContent = `💡 ${lastResult.note}`;
      } else {
        noteEl.classList.add('is-hidden');
      }

      if (warnEl) {
        if (lastResult.warning) {
          warnEl.classList.remove('is-hidden');
          warnEl.textContent = `⚠️ Lưu ý: ${lastResult.warning}`;
        } else {
          warnEl.classList.add('is-hidden');
        }
      }

      insertBtn.disabled = false;
      sendBtn.disabled = false;
      copyBtn.disabled = false;
    }

    async function doTranslate(forceImmediate = true) {
      if (!studioEl) return null;
      const inputEl = studioEl.querySelector(`#${p}-out-input`);
      const langSelect = studioEl.querySelector(`#${p}-out-lang`);
      const translateBtn = studioEl.querySelector(`#${p}-out-translate`);
      const txt = inputEl.value.trim();
      if (!txt) return null;

      const mySeq = ++translateSeq;
      if (forceImmediate) {
        translateBtn.disabled = true;
        translateBtn.textContent = 'Đang dịch...';
      }
      setStatus('Đang dịch theo mạch hội thoại...', '');

      const ctx = adapter.getActiveChat();
      const recentMessages = adapter.getRecentMessages(ctx.chatId);
      const resp = await adapter.sendMessage({
        type: 'TRANSLATE_OUTGOING',
        text: txt,
        targetLang: langSelect.value,
        vibe: activeVibe,
        chatContext: ctx.isHomeFeed ? null : ctx.chatProfile,
        recentMessages,
        replyTo: replyToText || undefined,
      });

      if (forceImmediate) {
        translateBtn.disabled = false;
        translateBtn.textContent = 'Dịch ngay';
      }
      if (mySeq !== translateSeq) return null;

      if (resp && resp.ok && resp.translated) {
        lastResult = {
          best: resp.translated,
          alt: resp.alt || '',
          backVi: resp.backVi || '',
          altBackVi: resp.altBackVi || '',
          note: resp.note || '',
          warning: resp.warning || '',
          viSource: txt,
          targetCode: resp.targetCode || 'en',
        };
        activeTab = 'best';
        renderResultCard();
        const engLabel = resp.engine === 'gemini' ? 'Gemini' : resp.engine === 'groq' ? 'Groq' : 'Google';
        const modelInfo = resp.modelUsed ? ` · ${resp.modelUsed.split('/').pop()}` : '';
        setStatus(`Sẵn sàng (${engLabel}${modelInfo})`, 'ok');
        return lastResult;
      }

      setStatus(`Lỗi: ${resp?.error || 'Không dịch được'}`, 'err');
      return null;
    }

    async function doRefine(instruction) {
      if (!studioEl) return;
      const outEdit = studioEl.querySelector(`#${p}-output-edit`);
      const inputEl = studioEl.querySelector(`#${p}-out-input`);
      const langSelect = studioEl.querySelector(`#${p}-out-lang`);
      const chips = studioEl.querySelectorAll('.vi-refine-chip');
      const draft = outEdit.value.trim();
      const viSource = inputEl.value.trim() || lastResult.viSource;
      if (!draft && !viSource) return;

      chips.forEach((c) => (c.disabled = true));
      setStatus('Đang tinh chỉnh câu trả lời...', '');

      const ctx = adapter.getActiveChat();
      const resp = await adapter.sendMessage({
        type: 'REFINE_OUTGOING',
        draft,
        viSource,
        instruction,
        targetLang: langSelect.value,
        vibe: activeVibe,
        chatContext: ctx.isHomeFeed ? null : ctx.chatProfile,
        recentMessages: adapter.getRecentMessages(ctx.chatId),
        replyTo: replyToText || undefined,
      });

      chips.forEach((c) => (c.disabled = false));
      if (resp && resp.ok && resp.translated) {
        lastResult = {
          best: resp.translated,
          alt: resp.alt || '',
          backVi: resp.backVi || '',
          altBackVi: resp.altBackVi || '',
          note: resp.note || '',
          warning: resp.warning || '',
          viSource,
          targetCode: resp.targetCode || 'en',
        };
        activeTab = 'best';
        renderResultCard();
        setStatus('Đã tinh chỉnh xong!', 'ok');
      } else {
        setStatus(`Lỗi: ${resp?.error || 'Không tinh chỉnh được'}`, 'err');
      }
    }

    async function insertOrSendText(foreignText, viSource, shouldSend) {
      const text = (foreignText || '').trim();
      if (!text) return false;
      const s = adapter.getSettings() || {};
      const pinned = s.studioPinned !== false;

      const inserted = adapter.setComposerText(text);
      if (!inserted) {
        await navigator.clipboard?.writeText(text).catch(() => {});
        setStatus('Đã copy bản dịch (không thấy ô chat trên màn hình).', 'ok');
        return false;
      }

      lastInsertedForeignText = text;
      saveHistoryItem(viSource || text, text);

      if (shouldSend) {
        const sendRes = await adapter.triggerSend();
        if (sendRes && sendRes.sent) {
          setStatus('Đã dịch & gửi tin nhắn!', 'ok');
        } else if (sendRes && sendRes.reason === 'public_tweet') {
          setStatus('Đã chèn vào bài đăng (chưa tự đăng để bạn kiểm tra).', 'ok');
        } else {
          setStatus('Đã chèn vào ô chat (bấm Enter để gửi).', 'ok');
        }
      } else {
        setStatus('Đã chèn vào ô chat!', 'ok');
      }

      if (studioEl) {
        const inputEl = studioEl.querySelector(`#${p}-out-input`);
        if (pinned) {
          if (inputEl) {
            inputEl.value = '';
            setTimeout(() => inputEl.focus(), 40);
          }
          lastResult = { best: '', alt: '', backVi: '', altBackVi: '', note: '', warning: '', viSource: '', targetCode: 'en' };
          replyToText = '';
          updateReplyBanner();
          renderResultCard();
        } else {
          studioEl.classList.add('is-hidden');
        }
      }
      return true;
    }

    async function handleSuggestReplies() {
      if (!studioEl) return;
      const suggestBtn = studioEl.querySelector(`#${p}-out-suggest`);
      const suggestList = studioEl.querySelector(`#${p}-suggest-list`);
      const langSelect = studioEl.querySelector(`#${p}-out-lang`);

      suggestBtn.disabled = true;
      suggestBtn.textContent = 'Đang nghĩ...';
      setStatus('Đang đọc đoạn chat để gợi ý 3 câu trả lời...', '');

      const ctx = adapter.getActiveChat();
      const recentMessages = adapter.getRecentMessages(ctx.chatId);
      const resp = await adapter.sendMessage({
        type: 'SUGGEST_REPLIES',
        targetLang: langSelect.value,
        vibe: activeVibe,
        chatContext: ctx.isHomeFeed ? null : ctx.chatProfile,
        recentMessages,
        replyTo: replyToText || undefined,
      });

      suggestBtn.disabled = false;
      suggestBtn.textContent = '✨ Gợi ý trả lời';

      if (!resp || !resp.ok || !Array.isArray(resp.suggestions)) {
        setStatus(resp?.error || 'Không tạo được gợi ý trả lời.', 'err');
        return;
      }

      suggestList.replaceChildren();
      suggestList.classList.remove('is-hidden');
      for (const sug of resp.suggestions) {
        const card = document.createElement('div');
        card.className = 'vi-suggest-card';

        const head = document.createElement('div');
        head.className = 'vi-suggest-head';
        head.textContent = sug.label;

        const foreignDiv = document.createElement('div');
        foreignDiv.className = 'vi-suggest-foreign';
        foreignDiv.textContent = sug.foreign;
        foreignDiv.title = 'Bấm để đưa vào khung chỉnh sửa';
        foreignDiv.addEventListener('click', () => {
          const inputEl = studioEl.querySelector(`#${p}-out-input`);
          if (inputEl) inputEl.value = sug.vi || '';
          lastResult = {
            best: sug.foreign,
            alt: '',
            backVi: sug.vi || '',
            altBackVi: '',
            note: 'Đã nạp từ gợi ý AI (có thể sửa lại rồi gửi).',
            warning: '',
            viSource: sug.vi || sug.foreign,
            targetCode: resp.targetCode || 'en',
          };
          activeTab = 'best';
          renderResultCard();
        });

        const viDiv = document.createElement('div');
        viDiv.className = 'vi-suggest-vi';
        viDiv.textContent = sug.vi;

        const btns = document.createElement('div');
        btns.className = 'vi-suggest-btns';

        const insBtn = document.createElement('button');
        insBtn.type = 'button';
        insBtn.className = 'vi-mini-btn';
        insBtn.textContent = 'Chèn';
        insBtn.addEventListener('click', () => insertOrSendText(sug.foreign, sug.vi, false));

        const sndBtn = document.createElement('button');
        sndBtn.type = 'button';
        sndBtn.className = 'vi-mini-btn is-send';
        sndBtn.textContent = 'Gửi luôn';
        sndBtn.addEventListener('click', () => insertOrSendText(sug.foreign, sug.vi, true));

        btns.appendChild(insBtn);
        btns.appendChild(sndBtn);

        card.appendChild(head);
        card.appendChild(foreignDiv);
        card.appendChild(viDiv);
        card.appendChild(btns);
        suggestList.appendChild(card);
      }
      setStatus('Đã tạo 3 gợi ý trả lời!', 'ok');
    }

    function ensureStudioElement() {
      if (studioEl && studioEl.isConnected) return studioEl;

      const modal = document.createElement('div');
      modal.id = `${p}-studio-modal`;
      modal.className = 'vi-studio-modal is-hidden';

      const langOptsHtml = LANG_OPTIONS.map((o) => `<option value="${o.value}">${o.label}</option>`).join('');
      const vibeHtml = VIBES.map(
        (v) => `<button type="button" class="vi-vibe-chip${v.id === activeVibe ? ' is-active' : ''}" data-vibe="${v.id}">${v.label}</button>`
      ).join('');

      modal.innerHTML = `
        <div class="vi-studio-header" id="${p}-studio-drag">
          <div class="vi-studio-title-wrap">
            <span class="vi-studio-title">✍️ Soạn &amp; Dịch</span>
            <span class="vi-studio-chat-badge" id="${p}-studio-chat-badge">Chat</span>
          </div>
          <div class="vi-studio-win-btns">
            <button type="button" class="vi-studio-icon-btn is-pinned" id="${p}-studio-pin" title="Ghim mở">📌</button>
            <button type="button" class="vi-studio-icon-btn" id="${p}-studio-min" title="Thu gọn / Mở rộng">−</button>
            <button type="button" class="vi-studio-icon-btn" id="${p}-studio-close" title="Đóng">✕</button>
          </div>
        </div>
        <div class="vi-studio-body">
          <div class="vi-studio-hint" id="${p}-studio-hint">Gõ tiếng Việt → xem bản dịch chuẩn &amp; nghĩa dịch ngược trước khi gửi</div>
          <div class="vi-studio-reply-ctx is-hidden" id="${p}-reply-ctx">
            <span class="vi-studio-reply-text" id="${p}-reply-text"></span>
            <button type="button" class="vi-studio-reply-clear" id="${p}-reply-clear" title="Bỏ trích dẫn trả lời">✕</button>
          </div>
          <textarea class="vi-studio-textarea" id="${p}-out-input" placeholder="Gõ tiếng Việt cần trả lời... (Ctrl+Enter để dịch)"></textarea>
          <div class="vi-studio-vibes">${vibeHtml}</div>
          <div class="vi-studio-actions">
            <button type="button" class="vi-btn-primary" id="${p}-out-translate">Dịch ngay</button>
            <button type="button" class="vi-btn-secondary" id="${p}-out-suggest" title="AI đọc đoạn chat và gợi ý 3 câu trả lời tự nhiên">✨ Gợi ý trả lời</button>
          </div>
          <div class="vi-studio-result-card is-hidden" id="${p}-result-card">
            <div class="vi-result-top">
              <div class="vi-phrasing-tabs">
                <button type="button" class="vi-tab-btn is-active" data-tab="best">Bản 1 (Chuẩn)</button>
                <button type="button" class="vi-tab-btn is-hidden" data-tab="alt">Bản 2 (Ngắn)</button>
              </div>
              <button type="button" class="vi-save-phrase-btn" id="${p}-save-phrase" title="Lưu vào mẫu câu yêu thích">⭐ Lưu</button>
            </div>
            <textarea class="vi-studio-output-edit" id="${p}-output-edit" rows="2"></textarea>
            <div class="vi-refine-row">
              <button type="button" class="vi-refine-chip" data-refine="shorter">Ngắn hơn</button>
              <button type="button" class="vi-refine-chip" data-refine="more_native">Bản xứ hơn</button>
              <button type="button" class="vi-refine-chip" data-refine="warmer">Ấm áp hơn</button>
              <button type="button" class="vi-refine-chip" data-refine="more_polite">Lịch sự hơn</button>
              <button type="button" class="vi-refine-chip" data-refine="rephrase">Cách khác</button>
            </div>
            <div class="vi-back-check is-hidden" id="${p}-back-check"></div>
            <div class="vi-note-line is-hidden" id="${p}-note-line"></div>
            <div class="vi-warning-line is-hidden" id="${p}-warning-line"></div>
            <div class="vi-send-bar">
              <button type="button" class="vi-btn-primary" id="${p}-out-send" disabled>🚀 Gửi luôn</button>
              <button type="button" class="vi-btn-secondary" id="${p}-out-insert" disabled>Chèn</button>
              <button type="button" class="vi-btn-secondary" id="${p}-out-copy" disabled>Copy</button>
            </div>
          </div>
          <div class="vi-suggest-list is-hidden" id="${p}-suggest-list"></div>
          <div class="vi-studio-status" id="${p}-studio-status"></div>

          <button type="button" class="vi-more-toggle" id="${p}-more-toggle">
            <span>⚙ Tùy chọn · Lịch sử · Mẫu câu</span>
            <span id="${p}-more-arrow">▸</span>
          </button>
          <div class="vi-more-panel is-hidden" id="${p}-more-panel">
            <div class="vi-more-grid">
              <select class="vi-studio-select" id="${p}-out-lang" title="Ngôn ngữ đích">${langOptsHtml}</select>
              <select class="vi-studio-select" id="${p}-pronoun-select" title="Chọn cách xưng hô cố định cho cuộc trò chuyện này">
                <option value="auto">Xưng hô: Tự động</option>
                <option value="minh_ban">Mình – Bạn</option>
                <option value="to_cau">Tớ – Cậu</option>
                <option value="anh_em">Anh – Em (Họ là em)</option>
                <option value="em_anh">Em – Anh (Họ là anh)</option>
                <option value="toi_ban">Tôi – Bạn</option>
                <option value="bro">Anh em / Bro</option>
              </select>
            </div>
            <label class="vi-studio-live-toggle" title="Tự động dịch xem trước khi bạn dừng gõ ~1.1 giây (tốn nhiều lượt AI hơn)">
              <input type="checkbox" id="${p}-studio-live" />
              <span>Tự dịch khi dừng gõ (tốn nhiều lượt AI hơn)</span>
            </label>
            <div class="vi-drawer-tabs">
              <button type="button" class="vi-tab-btn" data-drawer="history">Gần đây (0)</button>
              <button type="button" class="vi-tab-btn" data-drawer="phrases">Mẫu câu (0)</button>
            </div>
            <div class="vi-drawer-body is-hidden" id="${p}-drawer-body"></div>
          </div>
        </div>
      `;

      document.body.appendChild(modal);
      studioEl = modal;

      if (typeof chrome !== 'undefined' && chrome.storage?.local) {
        chrome.storage.local.get(POS_KEY, (data) => {
          const pos = data?.[POS_KEY];
          if (pos && typeof pos.left === 'number' && typeof pos.top === 'number') {
            modal.style.left = `${Math.max(8, Math.min(window.innerWidth - 160, pos.left))}px`;
            modal.style.top = `${Math.max(8, Math.min(window.innerHeight - 60, pos.top))}px`;
            modal.style.right = 'auto';
            modal.style.bottom = 'auto';
          }
        });
      }

      const dragHandle = modal.querySelector(`#${p}-studio-drag`);
      let dragging = false;
      let startX = 0;
      let startY = 0;
      let origLeft = 0;
      let origTop = 0;

      dragHandle.addEventListener('mousedown', (e) => {
        if (e.target.closest('button')) return;
        dragging = true;
        const rect = modal.getBoundingClientRect();
        startX = e.clientX;
        startY = e.clientY;
        origLeft = rect.left;
        origTop = rect.top;
        e.preventDefault();
      });

      window.addEventListener('mousemove', (e) => {
        if (!dragging) return;
        const nextLeft = Math.max(8, Math.min(window.innerWidth - 120, origLeft + (e.clientX - startX)));
        const nextTop = Math.max(8, Math.min(window.innerHeight - 48, origTop + (e.clientY - startY)));
        modal.style.left = `${nextLeft}px`;
        modal.style.top = `${nextTop}px`;
        modal.style.right = 'auto';
        modal.style.bottom = 'auto';
      });

      window.addEventListener('mouseup', () => {
        if (!dragging) return;
        dragging = false;
        const rect = modal.getBoundingClientRect();
        if (typeof chrome !== 'undefined' && chrome.storage?.local) {
          chrome.storage.local.set({ [POS_KEY]: { left: rect.left, top: rect.top } });
        }
      });

      const s = adapter.getSettings() || {};
      const langSelect = modal.querySelector(`#${p}-out-lang`);
      const normSaved = Detector.normalizeLangCode(s.outgoingTargetLang || 'auto');
      langSelect.value = langSelect.querySelector(`option[value="${normSaved}"]`) ? normSaved : 'auto';

      modal.querySelector(`#${p}-studio-pin`).addEventListener('click', async () => {
        const cur = adapter.getSettings()?.studioPinned !== false;
        await adapter.saveSettings({ studioPinned: !cur });
        syncContext();
      });

      modal.querySelector(`#${p}-studio-min`).addEventListener('click', () => {
        const min = modal.classList.toggle('is-minimized');
        modal.querySelector(`#${p}-studio-min`).textContent = min ? '+' : '−';
      });

      modal.querySelector(`#${p}-studio-close`).addEventListener('click', () => {
        modal.classList.add('is-hidden');
      });

      modal.querySelector(`#${p}-reply-clear`).addEventListener('click', () => {
        replyToText = '';
        updateReplyBanner();
      });

      modal.querySelector(`#${p}-more-toggle`).addEventListener('click', () => {
        moreExpanded = !moreExpanded;
        modal.querySelector(`#${p}-more-panel`).classList.toggle('is-hidden', !moreExpanded);
        modal.querySelector(`#${p}-more-arrow`).textContent = moreExpanded ? '▾' : '▸';
      });

      modal.querySelector(`#${p}-studio-live`).addEventListener('change', async (e) => {
        await adapter.saveSettings({ studioLiveTranslate: Boolean(e.target.checked) });
      });

      const pronounSel = modal.querySelector(`#${p}-pronoun-select`);
      if (pronounSel) {
        pronounSel.addEventListener('change', () => {
          if (typeof adapter.setPronounMode === 'function') {
            adapter.setPronounMode(pronounSel.value);
            setStatus('Đã đổi xưng hô & dịch lại đoạn chat!', 'ok');
          }
        });
      }

      modal.querySelectorAll('.vi-refine-chip').forEach((chip) => {
        chip.addEventListener('click', () => {
          doRefine(chip.dataset.refine || 'rephrase');
        });
      });

      modal.querySelectorAll('.vi-vibe-chip').forEach((chip) => {
        chip.addEventListener('click', async () => {
          activeVibe = chip.dataset.vibe || 'casual';
          await adapter.saveSettings({ outgoingVibe: activeVibe });
          syncContext();
          if (modal.querySelector(`#${p}-out-input`).value.trim()) {
            doTranslate(true);
          }
        });
      });

      const inputEl = modal.querySelector(`#${p}-out-input`);
      const outEdit = modal.querySelector(`#${p}-output-edit`);

      inputEl.addEventListener('input', () => {
        if (liveTimer) clearTimeout(liveTimer);
        const liveOn = adapter.getSettings()?.studioLiveTranslate === true;
        if (!liveOn) return;
        const val = inputEl.value.trim();
        if (!val) {
          lastResult = { best: '', alt: '', backVi: '', altBackVi: '', note: '', warning: '', viSource: '', targetCode: 'en' };
          renderResultCard();
          setStatus('');
          return;
        }
        liveTimer = setTimeout(() => {
          liveTimer = null;
          doTranslate(false);
        }, 1100);
      });

      inputEl.addEventListener('keydown', async (e) => {
        if (e.ctrlKey && e.shiftKey && e.key === 'Enter') {
          e.preventDefault();
          const curInput = inputEl.value.trim();
          if (curInput && curInput !== lastResult.viSource) {
            await doTranslate(true);
          }
          const finalOut = outEdit.value.trim() || lastResult.best;
          if (finalOut) await insertOrSendText(finalOut, curInput, true);
        } else if (e.altKey && e.key === 'Enter') {
          e.preventDefault();
          const curInput = inputEl.value.trim();
          if (curInput && curInput !== lastResult.viSource) {
            await doTranslate(true);
          }
          const finalOut = outEdit.value.trim() || lastResult.best;
          if (finalOut) await insertOrSendText(finalOut, curInput, false);
        } else if (e.ctrlKey && e.key === 'Enter') {
          e.preventDefault();
          if (liveTimer) {
            clearTimeout(liveTimer);
            liveTimer = null;
          }
          doTranslate(true);
        }
      });

      modal.querySelector(`#${p}-out-translate`).addEventListener('click', () => {
        if (liveTimer) {
          clearTimeout(liveTimer);
          liveTimer = null;
        }
        doTranslate(true);
      });

      modal.querySelector(`#${p}-out-suggest`).addEventListener('click', handleSuggestReplies);

      modal.querySelectorAll('.vi-phrasing-tabs .vi-tab-btn').forEach((btn) => {
        btn.addEventListener('click', () => {
          activeTab = btn.dataset.tab === 'alt' ? 'alt' : 'best';
          renderResultCard();
        });
      });

      modal.querySelector(`#${p}-save-phrase`).addEventListener('click', () => {
        const foreign = outEdit.value.trim();
        const vi = inputEl.value.trim() || lastResult.backVi || foreign;
        if (!foreign) return;
        saveFavoritePhrase(vi, foreign);
        setStatus('Đã lưu vào Mẫu câu!', 'ok');
      });

      modal.querySelector(`#${p}-out-insert`).addEventListener('click', () => {
        const finalOut = outEdit.value.trim();
        insertOrSendText(finalOut, inputEl.value.trim() || lastResult.viSource, false);
      });

      modal.querySelector(`#${p}-out-send`).addEventListener('click', async () => {
        const curInput = inputEl.value.trim();
        if (curInput && !outEdit.value.trim()) {
          await doTranslate(true);
        }
        const finalOut = outEdit.value.trim() || lastResult.best;
        await insertOrSendText(finalOut, curInput || lastResult.viSource, true);
      });

      modal.querySelector(`#${p}-out-copy`).addEventListener('click', async () => {
        const finalOut = outEdit.value.trim();
        if (!finalOut) return;
        await navigator.clipboard?.writeText(finalOut).catch(() => {});
        const copyBtn = modal.querySelector(`#${p}-out-copy`);
        copyBtn.textContent = 'Đã copy!';
        setTimeout(() => {
          copyBtn.textContent = 'Copy';
        }, 1200);
      });

      modal.querySelectorAll('.vi-drawer-tabs .vi-tab-btn').forEach((btn) => {
        btn.addEventListener('click', () => {
          const target = btn.dataset.drawer;
          activeDrawer = activeDrawer === target ? '' : target;
          renderDrawer();
        });
      });

      loadStorageLists();
      syncContext();
      return modal;
    }

    function openStudio(options = {}) {
      const modal = ensureStudioElement();
      modal.classList.remove('is-hidden', 'is-minimized');
      modal.querySelector(`#${p}-studio-min`).textContent = '−';
      if (options.replyTo !== undefined) {
        replyToText = String(options.replyTo || '').trim().slice(0, 260);
        updateReplyBanner();
      }
      syncContext();
      const inputEl = modal.querySelector(`#${p}-out-input`);
      if (inputEl) setTimeout(() => inputEl.focus(), 30);
      return modal;
    }

    function toggleStudio() {
      const modal = ensureStudioElement();
      if (modal.classList.contains('is-hidden')) {
        openStudio();
      } else {
        modal.classList.add('is-hidden');
      }
    }

    function openWithReply(messageText) {
      openStudio({ replyTo: messageText });
    }

    // ---- Native Inline Composer Assistant ----
    function ensureInlineToast() {
      if (inlineToastEl && inlineToastEl.isConnected) return inlineToastEl;
      const el = document.createElement('div');
      el.id = `${p}-inline-toast`;
      el.className = 'vi-inline-toast is-hidden';
      el.innerHTML = `
        <div class="vi-inline-head">
          <span id="${p}-inline-title">Đã dịch trong ô chat</span>
          <button type="button" class="vi-studio-icon-btn" id="${p}-inline-close" title="Đóng">✕</button>
        </div>
        <div class="vi-inline-back" id="${p}-inline-back"></div>
        <div class="vi-inline-actions">
          <button type="button" class="vi-mini-btn" id="${p}-inline-swap">Đổi cách nói</button>
          <button type="button" class="vi-mini-btn" id="${p}-inline-undo">Hoàn tác</button>
          <button type="button" class="vi-mini-btn is-send" id="${p}-inline-send">🚀 Gửi ngay</button>
        </div>
      `;
      document.body.appendChild(el);
      inlineToastEl = el;

      el.querySelector(`#${p}-inline-close`).addEventListener('click', () => {
        el.classList.add('is-hidden');
      });

      el.querySelector(`#${p}-inline-swap`).addEventListener('click', () => {
        if (!inlineLastResult || !inlineLastResult.alt) return;
        inlineActiveVariant = inlineActiveVariant === 'best' ? 'alt' : 'best';
        const nextText = inlineActiveVariant === 'alt' ? inlineLastResult.alt : inlineLastResult.best;
        adapter.setComposerText(nextText, inlineComposerEl);
        lastInsertedForeignText = nextText;
        el.querySelector(`#${p}-inline-title`).textContent =
          inlineActiveVariant === 'alt' ? 'Đã đổi sang cách nói ngắn hơn' : 'Đã chuyển lại câu chuẩn nhất';
      });

      el.querySelector(`#${p}-inline-undo`).addEventListener('click', () => {
        if (!inlineOriginalVi) return;
        lastInsertedForeignText = '';
        adapter.setComposerText(inlineOriginalVi, inlineComposerEl);
        el.classList.add('is-hidden');
      });

      el.querySelector(`#${p}-inline-send`).addEventListener('click', async () => {
        isProgrammaticSend = true;
        try {
          await adapter.triggerSend(inlineComposerEl);
        } finally {
          setTimeout(() => {
            isProgrammaticSend = false;
          }, 120);
        }
        el.classList.add('is-hidden');
      });

      return el;
    }

    function showInlineToast(mode, payload) {
      const toast = ensureInlineToast();
      if (inlineToastHideTimer) {
        clearTimeout(inlineToastHideTimer);
        inlineToastHideTimer = null;
      }
      const titleEl = toast.querySelector(`#${p}-inline-title`);
      const backEl = toast.querySelector(`#${p}-inline-back`);
      const actionsEl = toast.querySelector('.vi-inline-actions');
      const swapBtn = toast.querySelector(`#${p}-inline-swap`);
      const sendBtn = toast.querySelector(`#${p}-inline-send`);

      toast.classList.remove('is-hidden');
      if (mode === 'loading') {
        titleEl.textContent = payload.title || 'Đang dịch...';
        backEl.textContent = '';
        actionsEl.style.display = 'none';
        return;
      }

      if (mode === 'sent') {
        titleEl.textContent = payload.title || 'Đã dịch & gửi!';
        backEl.textContent = payload.backVi ? `🔍 Nghĩa thật: ${payload.backVi}` : '';
        actionsEl.style.display = 'none';
        inlineToastHideTimer = setTimeout(() => toast.classList.add('is-hidden'), 4200);
        return;
      }

      if (mode === 'error') {
        titleEl.textContent = payload.title || 'Không dịch được';
        backEl.textContent = payload.detail || '';
        actionsEl.style.display = 'none';
        inlineToastHideTimer = setTimeout(() => toast.classList.add('is-hidden'), 3500);
        return;
      }

      titleEl.textContent = payload.title || 'Đã dịch sẵn sàng trong ô chat';
      backEl.textContent = payload.backVi ? `🔍 Nghĩa thật: ${payload.backVi}` : '';
      actionsEl.style.display = 'flex';
      swapBtn.style.display = payload.hasAlt ? 'inline-block' : 'none';
      sendBtn.style.display = payload.canSend ? 'inline-block' : 'none';
    }

    async function runInlineTranslate(matchInfo, andSend) {
      if (isInlineTranslating) return;
      const viText = (matchInfo.text || '').trim();
      if (!viText) return;

      isInlineTranslating = true;
      inlineComposerEl = matchInfo.el;
      inlineOriginalVi = viText;
      const ctx = adapter.getActiveChat();
      const targetMeta = ctx.outgoingMeta || { shortLabel: 'EN', viName: 'Tiếng Anh', code: 'en' };

      showInlineToast('loading', {
        title: `⏳ Đang dịch sang ${targetMeta.viName}...`,
      });

      try {
        const resp = await adapter.sendMessage({
          type: 'TRANSLATE_OUTGOING',
          text: viText,
          targetLang: 'auto',
          vibe: adapter.getSettings()?.outgoingVibe || 'casual',
          chatContext: ctx.isHomeFeed ? null : ctx.chatProfile,
          recentMessages: adapter.getRecentMessages(ctx.chatId),
        });

        if (!resp || !resp.ok || !resp.translated) {
          showInlineToast('error', { title: 'Lỗi dịch nhanh', detail: resp?.error || 'Thử lại sau.' });
          return;
        }

        inlineLastResult = {
          best: resp.translated,
          alt: resp.alt || '',
          backVi: resp.backVi || '',
        };
        inlineActiveVariant = 'best';

        adapter.setComposerText(resp.translated, matchInfo.el);
        lastInsertedForeignText = resp.translated;
        saveHistoryItem(viText, resp.translated);

        if (andSend && matchInfo.kind !== 'tweet') {
          isProgrammaticSend = true;
          try {
            const sendRes = await adapter.triggerSend(matchInfo.el);
            if (sendRes && sendRes.sent) {
              showInlineToast('sent', {
                title: `✅ Đã dịch (${targetMeta.shortLabel}) & gửi!`,
                backVi: resp.backVi || '',
              });
              return;
            }
          } finally {
            setTimeout(() => {
              isProgrammaticSend = false;
            }, 140);
          }
        }

        showInlineToast('preview', {
          title:
            andSend && matchInfo.kind === 'tweet'
              ? 'Đã dịch bài đăng (bạn kiểm tra rồi tự bấm Đăng)'
              : `✨ Đã dịch sang ${targetMeta.shortLabel} (bấm Enter để gửi)`,
          backVi: resp.backVi || '',
          hasAlt: Boolean(resp.alt),
          canSend: matchInfo.kind !== 'tweet',
        });
      } finally {
        isInlineTranslating = false;
      }
    }

    function handleComposerKeyDown(e) {
      if (!e || e.isComposing || isProgrammaticSend) return;
      if (handledKeyEvents.has(e)) return;

      const realTarget = (typeof e.composedPath === 'function' && e.composedPath()[0]) || e.target;
      if (!realTarget || (realTarget.closest && realTarget.closest(`#${p}-studio-modal`))) return;

      const match = adapter.matchComposerElement(realTarget);
      if (!match || !match.text || !match.text.trim()) return;

      const s = adapter.getSettings() || {};
      if (!s.enabled) return;

      const isCtrlShiftEnter = e.ctrlKey && e.shiftKey && !e.altKey && e.key === 'Enter';
      const isAltEnter = e.altKey && !e.ctrlKey && !e.metaKey && e.key === 'Enter';
      const isPlainEnter =
        s.inlineEnterAutoTranslate === true &&
        match.kind === 'dm' &&
        e.key === 'Enter' &&
        !e.shiftKey &&
        !e.ctrlKey &&
        !e.altKey &&
        !e.metaKey;

      if (!isCtrlShiftEnter && !isAltEnter && !isPlainEnter) return;

      if (isPlainEnter) {
        const ctx = adapter.getActiveChat();
        const targetCode = ctx.outgoingMeta?.code || 'en';
        if (!shouldAutoTranslateComposerText(match.text, targetCode, lastInsertedForeignText, Detector)) {
          return;
        }
      }

      handledKeyEvents.add(e);
      e.preventDefault();
      e.stopPropagation();
      if (typeof e.stopImmediatePropagation === 'function') e.stopImmediatePropagation();

      runInlineTranslate(match, isCtrlShiftEnter || isPlainEnter);
    }

    // ---- Slang & Cultural Nuance Explainer Popover ----
    function hideExplainPopover() {
      if (explainPopoverEl) explainPopoverEl.classList.add('is-hidden');
    }

    async function showExplainPopover(anchorEl, payload) {
      if (!explainPopoverEl || !explainPopoverEl.isConnected) {
        const pop = document.createElement('div');
        pop.id = `${p}-explain-popover`;
        pop.className = 'vi-explain-popover is-hidden';
        document.body.appendChild(pop);
        explainPopoverEl = pop;

        document.addEventListener('click', (e) => {
          if (!explainPopoverEl || explainPopoverEl.classList.contains('is-hidden')) return;
          const path = typeof e.composedPath === 'function' ? e.composedPath() : [];
          if (explainPopoverEl.contains(e.target) || path.includes(explainPopoverEl)) return;
          if (e.target.closest?.('.xvi-pill-btn, .tgvi-pill-btn')) return;
          if (path.some((n) => n?.classList?.contains('xvi-pill-btn') || n?.classList?.contains('tgvi-pill-btn'))) return;
          hideExplainPopover();
        });
        window.addEventListener('keydown', (e) => {
          if (e.key === 'Escape') hideExplainPopover();
        });
      }

      const rect = anchorEl.getBoundingClientRect();
      const pop = explainPopoverEl;
      pop.classList.remove('is-hidden');
      const left = Math.max(12, Math.min(window.innerWidth - 332, rect.left));
      const top = rect.bottom + 8 + 200 > window.innerHeight ? Math.max(12, rect.top - 180) : rect.bottom + 8;
      pop.style.left = `${left}px`;
      pop.style.top = `${top}px`;

      pop.innerHTML = `
        <div class="vi-explain-head">
          <span>💡 Giải thích sắc thái &amp; tiếng lóng</span>
          <button type="button" class="vi-studio-icon-btn" id="${p}-explain-close">✕</button>
        </div>
        <div class="vi-explain-summary">Đang phân tích sắc thái &amp; ý định...</div>
      `;
      pop.querySelector(`#${p}-explain-close`).addEventListener('click', hideExplainPopover);

      const resp = await adapter.sendMessage({
        type: 'EXPLAIN_MESSAGE',
        text: payload.text,
        detectedLang: payload.detectedLang,
        translatedVi: payload.translatedVi,
      });

      if (!pop.isConnected || pop.classList.contains('is-hidden')) return;

      if (!resp || !resp.ok || !resp.explanation) {
        pop.querySelector('.vi-explain-summary').textContent = resp?.error || 'Không phân tích được tin nhắn này.';
        return;
      }

      const exp = resp.explanation;
      const bodyWrap = document.createElement('div');

      const sumDiv = document.createElement('div');
      sumDiv.className = 'vi-explain-summary';
      sumDiv.textContent = exp.summary;
      bodyWrap.appendChild(sumDiv);

      if (Array.isArray(exp.slang) && exp.slang.length > 0) {
        const slangBox = document.createElement('div');
        slangBox.className = 'vi-explain-slang';
        for (const sl of exp.slang) {
          const row = document.createElement('div');
          row.className = 'vi-slang-row';
          const term = document.createElement('span');
          term.className = 'vi-slang-term';
          term.textContent = `${sl.term}: `;
          const meaning = document.createTextNode(sl.meaning);
          row.appendChild(term);
          row.appendChild(meaning);
          slangBox.appendChild(row);
        }
        bodyWrap.appendChild(slangBox);
      }

      if (exp.tip) {
        const tipDiv = document.createElement('div');
        tipDiv.className = 'vi-explain-tip';
        tipDiv.textContent = `Gợi ý đáp lại: ${exp.tip}`;
        bodyWrap.appendChild(tipDiv);
      }

      const actionRow = document.createElement('div');
      actionRow.className = 'vi-explain-actions';

      const replyBtn = document.createElement('button');
      replyBtn.type = 'button';
      replyBtn.className = 'vi-btn-primary';
      replyBtn.textContent = 'Trả lời ngay';
      replyBtn.addEventListener('click', () => {
        hideExplainPopover();
        openWithReply(payload.text);
      });
      actionRow.appendChild(replyBtn);

      if (typeof payload.onRetranslate === 'function') {
        const reBtn = document.createElement('button');
        reBtn.type = 'button';
        reBtn.className = 'vi-btn-secondary';
        reBtn.textContent = 'Dịch lại';
        reBtn.title = 'Dịch lại câu này bằng AI mới nhất';
        reBtn.addEventListener('click', () => {
          hideExplainPopover();
          payload.onRetranslate();
        });
        actionRow.appendChild(reBtn);
      }

      bodyWrap.appendChild(actionRow);
      pop.querySelector('.vi-explain-summary').replaceWith(bodyWrap);
    }

    return {
      openStudio,
      toggleStudio,
      openWithReply,
      syncContext,
      handleComposerKeyDown,
      showExplainPopover,
      hideExplainPopover,
    };
  }

  const api = {
    VIBES,
    LANG_OPTIONS,
    shouldAutoTranslateComposerText,
    createStudio,
  };

  if (typeof module !== 'undefined' && module.exports) {
    module.exports = api;
  } else {
    globalScope.TgViStudio = api;
  }
})(typeof window !== 'undefined' ? window : globalThis);
