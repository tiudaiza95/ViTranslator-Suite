(function () {
  'use strict';

  const Tokenizer = window.TgViTokenizer;
  const Detector = window.TgViLangDetector;
  const Studio = window.TgViStudio;
  if (!Tokenizer || !Detector || !Studio) return;

  const SETTINGS_STORAGE_KEY = 'tgvi_settings_v3';
  const BAR_POS_STORAGE_KEY = 'tgvi_bar_pos_v1';
  const CHAT_PROFILES_STORAGE_KEY = 'tgvi_chat_profiles_v1';

  const MESSAGE_SELECTORS = [
    '.Message .text-content',
    '.bubble .bubble-content .message > .translatable-message',
    '.bubble .bubble-content .message',
  ];

  const QUOTE_SELECTORS = [
    '.Message .EmbeddedMessage .message-text',
    '.bubble .reply .reply-subtitle',
  ];

  const BUTTON_SELECTORS = [
    '.Message .message-content-wrapper > div:not(.message-content):not(.Reactions) button',
    '[data-bot-keyboard] button',
    '.reply-markup button.reply-markup-button',
    '.reply-markup a.reply-markup-button',
    '.reply-keyboard button.reply-markup-button',
  ];

  const COMMAND_SELECTORS = [
    '.BotCommandMenu .BotCommand .subtitle',
    '.autocomplete-helper .selector-list-item-subtitle',
    '.bot-commands .selector-list-item-subtitle',
  ];

  let settings = {
    enabled: true,
    engine: 'auto',
    groqApiKey: '',
    groqModel: 'qwen/qwen3.8-27b',
    geminiApiKey: '',
    geminiModel: 'gemini-flash-lite-latest',
    tone: 'auto',
    displayMode: 'replace',
    fallbackToGoogle: true,
    translateButtons: true,
    translateQuotes: true,
    translateOwnMessages: true,
    outgoingTargetLang: 'auto',
    outgoingVibe: 'casual',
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

  let effectiveEngine = 'groq';
  let globalShowOriginal = false;
  let lastStatusNote = '';
  let activeChatId = 'default';
  let activeChatTitle = '';

  const chatProfiler = Detector.createChatLanguageProfiler();
  let profileSaveTimer = null;

  const elementStates = new WeakMap();
  const trackedElements = new Set();
  const localCache = new Map(); // cacheKey(srcLang, kind, tokenizedText) -> { vi, lang, engine }
  const recentChatSnippets = new Map(); // chatId -> string[]

  const pendingQueue = [];
  const queuedElements = new WeakSet();
  let batchTimer = null;
  let batchCounter = 1;
  let scanTimer = null;
  let isFlushing = false;

  let floatingBar = null;
  let dockMenu = null;
  let studio = null;

  function safeSendMessage(payload) {
    return new Promise((resolve) => {
      try {
        if (!chrome.runtime?.id) {
          resolve({ ok: false, error: 'Extension context invalidated' });
          return;
        }
        chrome.runtime.sendMessage(payload, (response) => {
          if (chrome.runtime.lastError) {
            resolve({ ok: false, error: chrome.runtime.lastError.message });
            return;
          }
          resolve(response || { ok: false, error: 'Empty response' });
        });
      } catch (err) {
        resolve({ ok: false, error: err?.message || String(err) });
      }
    });
  }

  function scheduleSaveProfiles(immediate = false) {
    if (!chrome?.storage?.local) return;
    if (profileSaveTimer) {
      clearTimeout(profileSaveTimer);
      profileSaveTimer = null;
    }
    const persist = () => {
      profileSaveTimer = null;
      try {
        chrome.storage.local.set({ [CHAT_PROFILES_STORAGE_KEY]: chatProfiler.exportState(200) });
      } catch (_) {
        // Ignore storage error
      }
    };
    if (immediate) persist();
    else profileSaveTimer = setTimeout(persist, 1500);
  }

  function readActiveChatTitle() {
    const candidates = [
      document.querySelector('.MiddleHeader .ChatInfo .fullName'),
      document.querySelector('.MiddleHeader .ChatInfo .title'),
      document.querySelector('.MiddleHeader h3'),
      document.querySelector('.chat.active .topbar .peer-title'),
      document.querySelector('.topbar .chat-info .peer-title'),
    ];
    for (const el of candidates) {
      if (el && el.textContent && el.textContent.trim()) {
        return el.textContent.trim();
      }
    }
    return '';
  }

  function getActiveChatIdentity() {
    const hash = (window.location.hash || '').trim();
    const title = readActiveChatTitle();
    let chatId = '';

    if (hash && hash !== '#' && hash !== '#/') {
      chatId = hash;
    } else {
      const peerEl = document.querySelector('.chat.active .topbar [data-peer-id], .MiddleHeader [data-peer-id]');
      const peerId = peerEl?.getAttribute('data-peer-id');
      if (peerId) chatId = `peer:${peerId}`;
      else if (title) chatId = `title:${title}`;
      else chatId = 'default';
    }

    return { chatId, chatTitle: title };
  }

  function syncActiveChatIdentity() {
    const { chatId, chatTitle } = getActiveChatIdentity();
    const changed = chatId !== activeChatId || chatTitle !== activeChatTitle;
    activeChatId = chatId;
    activeChatTitle = chatTitle;

    if (chatTitle) {
      chatProfiler.seedTitle(activeChatId, chatTitle);
    }

    if (changed) {
      updateFloatingBarUI();
      studio?.syncContext();
    }
    return { chatId: activeChatId, chatTitle: activeChatTitle, changed };
  }

  function recordChatSnippet(chatId, text, role = 'them') {
    if (!chatId || !text) return;
    const clean = text.replace(/\s+/g, ' ').trim().slice(0, 150);
    if (!clean) return;
    let list = recentChatSnippets.get(chatId);
    if (!list) {
      list = [];
      recentChatSnippets.set(chatId, list);
    }
    const prev = list[list.length - 1];
    if (!prev || prev.text !== clean) {
      list.push({ role, text: clean });
      if (list.length > 8) list.shift();
    }
  }

  function isElementInsideIgnoredContainer(el, kind) {
    if (!el || !el.isConnected) return true;
    if (el.closest('.tgvi-root, #tgvi-floating-bar, .vi-dock-menu, .vi-studio-modal, .vi-inline-toast, .vi-explain-popover')) return true;
    if (el.closest('.translation-animation, .text-loading')) return true;
    if (kind === 'message') {
      if (el.closest('.EmbeddedMessage, .WebPage, .webpage')) return true;
      if (el.classList.contains('message') && el.querySelector(':scope > .translatable-message')) {
        return true;
      }
    }
    if (!settings.translateOwnMessages && el.closest('.Message.own, .bubble.is-out')) {
      return true;
    }
    return false;
  }

  function resolveMessageHost(el) {
    if (el.classList && el.classList.contains('translatable-message')) {
      return { hostType: 'translatable-span', hostEl: el };
    }
    return { hostType: 'inline-container', hostEl: el };
  }

  function findTrailingMetaChild(hostEl) {
    for (let child = hostEl.firstElementChild; child; child = child.nextElementSibling) {
      if (
        child.classList.contains('MessageMeta') ||
        child.classList.contains('Reactions') ||
        child.classList.contains('FactCheck') ||
        child.classList.contains('time') ||
        child.classList.contains('replies') ||
        child.classList.contains('clearfix')
      ) {
        return child;
      }
    }
    return null;
  }

  function toggleAttachedButtons(messageEl, showOrig) {
    const bubble = messageEl.closest('.Message, .bubble');
    if (!bubble) return;
    const btns = bubble.querySelectorAll(
      '.message-content-wrapper > div:not(.message-content):not(.Reactions) button, .reply-markup button.reply-markup-button, .reply-markup a.reply-markup-button'
    );
    btns.forEach((btn) => {
      const btnState = elementStates.get(btn);
      if (!btnState || !btnState.translatedText) return;
      btnState.showOriginal = showOrig;
      renderButtonState(btn, btnState);
    });
  }

  function renderMessageState(hostEl, state) {
    if (!hostEl || !hostEl.isConnected) return;

    const { hostType } = resolveMessageHost(hostEl);
    const isChatMuted = chatProfiler.isMuted(state.chatId || activeChatId);
    const shouldHideAll = !settings.enabled || isChatMuted;

    if (shouldHideAll || !state.translatedText) {
      hostEl.classList.remove('tgvi-host', 'tgvi-mode-replace', 'tgvi-hidden-orig');
      if (state.rootEl && state.rootEl.isConnected) {
        state.rootEl.remove();
      }
      if (state.pendingEl && state.pendingEl.isConnected) {
        state.pendingEl.remove();
      }
      return;
    }

    if (state.pendingEl && state.pendingEl.isConnected) {
      state.pendingEl.remove();
    }

    const showOrig = globalShowOriginal || state.showOriginal;
    const isReplaceMode = settings.displayMode === 'replace';

    if (!state.rootEl || !state.rootEl.isConnected) {
      const root = document.createElement('span');
      root.className = 'tgvi-root';
      const textSpan = document.createElement('span');
      textSpan.className = 'tgvi-text';
      const controls = document.createElement('span');
      controls.className = 'tgvi-controls';
      const pill = document.createElement('button');
      pill.type = 'button';
      pill.className = 'tgvi-pill-btn';
      const stopOnly = (e) => e.stopPropagation();
      const bindStop = (btn) => {
        btn.addEventListener('mousedown', stopOnly);
        btn.addEventListener('pointerdown', stopOnly);
        btn.addEventListener('mouseup', stopOnly);
        btn.addEventListener('dblclick', stopOnly);
      };

      bindStop(pill);
      pill.addEventListener('click', (e) => {
        e.preventDefault();
        e.stopPropagation();
        state.showOriginal = !state.showOriginal;
        renderMessageState(hostEl, state);
        if (state.kind === 'message') {
          toggleAttachedButtons(hostEl, state.showOriginal);
        }
      });

      controls.appendChild(pill);

      if (state.kind === 'message') {
        const explainBtn = document.createElement('button');
        explainBtn.type = 'button';
        explainBtn.className = 'tgvi-pill-btn tgvi-micro-btn';
        explainBtn.appendChild(createMicroSvg('explain'));
        explainBtn.title = 'Giải thích sắc thái & tiếng lóng';
        bindStop(explainBtn);
        explainBtn.addEventListener('click', (e) => {
          e.preventDefault();
          e.stopPropagation();
          studio?.showExplainPopover(explainBtn, {
            text: state.plainSignature,
            detectedLang: state.detectedLang,
            translatedVi: state.translatedText,
            onRetranslate: () => retranslateSingleElement(hostEl),
          });
        });

        const replyBtn = document.createElement('button');
        replyBtn.type = 'button';
        replyBtn.className = 'tgvi-pill-btn tgvi-micro-btn';
        replyBtn.appendChild(createMicroSvg('reply'));
        replyBtn.title = 'Trả lời tin nhắn này bằng Soạn & Dịch';
        bindStop(replyBtn);
        replyBtn.addEventListener('click', (e) => {
          e.preventDefault();
          e.stopPropagation();
          studio?.openWithReply(state.plainSignature);
        });

        controls.appendChild(explainBtn);
        controls.appendChild(replyBtn);
        state.explainBtn = explainBtn;
        state.replyBtn = replyBtn;
      }

      root.appendChild(textSpan);
      root.appendChild(controls);

      state.rootEl = root;
      state.textSpan = textSpan;
      state.pillBtn = pill;

      if (hostType === 'translatable-span') {
        hostEl.insertAdjacentElement('afterend', root);
      } else {
        const trailing = findTrailingMetaChild(hostEl);
        if (trailing) {
          hostEl.insertBefore(root, trailing);
        } else {
          hostEl.appendChild(root);
        }
      }
    }

    const showMicro = settings.showExplainButton !== false;
    if (state.explainBtn) state.explainBtn.style.display = showMicro ? '' : 'none';
    if (state.replyBtn) state.replyBtn.style.display = showMicro ? '' : 'none';

    if (state.renderedForText !== state.translatedText) {
      state.textSpan.replaceChildren(
        Tokenizer.buildSafeTranslatedFragment(state.translatedText, state.tokens)
      );
      state.renderedForText = state.translatedText;
    }

    state.rootEl.classList.toggle('tgvi-is-bilingual', !isReplaceMode && !showOrig);
    state.rootEl.classList.toggle('tgvi-showing-orig', showOrig);

    const langMeta = Detector.getLangMeta(state.detectedLang || 'auto');
    const hasKnownLang = langMeta && langMeta.code !== 'auto' && langMeta.code !== 'vi';
    const langHintText = hasKnownLang ? `Phát hiện: ${langMeta.viName} · ` : '';
    const engineLabel =
      state.engineUsed === 'gemini' ? 'Gemini AI' : state.engineUsed === 'groq' ? 'Groq AI' : 'Google Dịch';

    if (showOrig) {
      hostEl.classList.remove('tgvi-host', 'tgvi-mode-replace', 'tgvi-hidden-orig');
      state.pillBtn.textContent = 'VI';
      state.pillBtn.title = `${langHintText}Chuyển lại bản dịch tiếng Việt`;
      state.pillBtn.classList.add('is-orig');
    } else if (isReplaceMode) {
      if (hostType === 'translatable-span') {
        hostEl.classList.add('tgvi-hidden-orig');
      } else {
        hostEl.classList.add('tgvi-host', 'tgvi-mode-replace');
      }
      state.pillBtn.textContent = hasKnownLang && settings.showLangBadge !== false ? langMeta.shortLabel : 'Gốc';
      state.pillBtn.title = `${langHintText}Bấm để xem bản gốc (${engineLabel})`;
      state.pillBtn.classList.remove('is-orig');
    } else {
      hostEl.classList.remove('tgvi-host', 'tgvi-mode-replace', 'tgvi-hidden-orig');
      state.pillBtn.textContent = hasKnownLang && settings.showLangBadge !== false ? `${langMeta.shortLabel} · VI` : 'VI';
      state.pillBtn.title = `${langHintText}Đang hiện song song (Gốc + Tiếng Việt · ${engineLabel})`;
      state.pillBtn.classList.remove('is-orig');
    }
  }

  function findButtonLabelSpan(btn) {
    const preferred = btn.querySelector(
      '.reply-markup-button-text, [class*="inlineButtonText"], [class*="buttonText"]'
    );
    if (preferred && !preferred.classList.contains('tgvi-btn-vi')) return preferred;

    for (let child = btn.firstElementChild; child; child = child.nextElementSibling) {
      if (child.tagName === 'SPAN' && !child.classList.contains('tgvi-btn-vi') && child.textContent.trim()) {
        return child;
      }
    }
    return null;
  }

  function renderButtonState(btn, state) {
    if (!btn || !btn.isConnected) return;

    const isChatMuted = chatProfiler.isMuted(state.chatId || activeChatId);
    const showOrig = !settings.enabled || isChatMuted || globalShowOriginal || state.showOriginal || !state.translatedText;
    const labelSpan = state.labelSpan && state.labelSpan.isConnected ? state.labelSpan : findButtonLabelSpan(btn);
    state.labelSpan = labelSpan;

    if (showOrig) {
      btn.classList.remove('tgvi-btn-host-replaced');
      if (labelSpan) labelSpan.classList.remove('tgvi-btn-orig-hidden');
      if (state.viBtnSpan && state.viBtnSpan.isConnected) {
        state.viBtnSpan.remove();
      }
      if (state.origTitle !== undefined) {
        if (state.origTitle) btn.title = state.origTitle;
        else btn.removeAttribute('title');
      }
      return;
    }

    if (state.origTitle === undefined) {
      state.origTitle = btn.getAttribute('title') || '';
    }
    btn.title = `Gốc: ${state.plainSignature}`;

    if (!state.viBtnSpan || !state.viBtnSpan.isConnected) {
      const span = document.createElement('span');
      span.className = 'tgvi-btn-vi';
      state.viBtnSpan = span;
      if (labelSpan && labelSpan.parentNode === btn) {
        labelSpan.insertAdjacentElement('afterend', span);
      } else {
        btn.appendChild(span);
      }
    }

    state.viBtnSpan.textContent = state.translatedText;
    if (labelSpan) {
      labelSpan.classList.add('tgvi-btn-orig-hidden');
    } else {
      btn.classList.add('tgvi-btn-host-replaced');
    }
  }

  function renderCommandState(el, state) {
    if (!el || !el.isConnected) return;
    const isChatMuted = chatProfiler.isMuted(state.chatId || activeChatId);
    const showOrig = !settings.enabled || isChatMuted || globalShowOriginal || state.showOriginal || !state.translatedText;

    if (showOrig) {
      el.classList.remove('tgvi-cmd-orig-hidden');
      if (state.viCmdSpan && state.viCmdSpan.isConnected) {
        state.viCmdSpan.remove();
      }
      return;
    }

    if (!state.viCmdSpan || !state.viCmdSpan.isConnected) {
      const span = document.createElement('span');
      span.className = 'tgvi-cmd-vi';
      state.viCmdSpan = span;
      el.insertAdjacentElement('afterend', span);
    }
    state.viCmdSpan.textContent = state.translatedText;
    el.classList.add('tgvi-cmd-orig-hidden');
  }

  function createMicroSvg(kind) {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.setAttribute('viewBox', '0 0 16 16');
    svg.setAttribute('width', '11');
    svg.setAttribute('height', '11');
    svg.setAttribute('fill', 'none');
    svg.setAttribute('stroke', 'currentColor');
    svg.setAttribute('stroke-width', '1.6');
    svg.setAttribute('stroke-linecap', 'round');
    svg.setAttribute('stroke-linejoin', 'round');
    const path = document.createElementNS('http://www.w3.org/2000/svg', 'path');
    if (kind === 'explain') {
      path.setAttribute('d', 'M6 12.5h4M6.5 14h3M5.2 10.2C4.1 9.3 3.5 8 3.5 6.4a4.5 4.5 0 1 1 9 0c0 1.6-.6 2.9-1.7 3.8-.5.4-.8 1-.8 1.6H6c0-.6-.3-1.2-.8-1.6Z');
    } else {
      path.setAttribute('d', 'M6.5 4.5 3 8l3.5 3.5M3 8h6.5a3.5 3.5 0 0 1 3.5 3.5V13');
    }
    svg.appendChild(path);
    return svg;
  }

  function applyStateToElement(el, state) {
    if (state.kind === 'button') {
      renderButtonState(el, state);
    } else if (state.kind === 'command') {
      renderCommandState(el, state);
    } else {
      renderMessageState(el, state);
    }
  }

  function showPendingIndicator(el, state) {
    if (state.kind !== 'message') return;
    if (state.pendingEl && state.pendingEl.isConnected) return;
    const dot = document.createElement('span');
    dot.className = 'tgvi-pending-dot';
    dot.textContent = '⏳';
    dot.title = 'Đang phát hiện ngôn ngữ & dịch...';
    state.pendingEl = dot;
    const { hostType } = resolveMessageHost(el);
    if (hostType === 'translatable-span') {
      el.insertAdjacentElement('afterend', dot);
    } else {
      const trailing = findTrailingMetaChild(el);
      if (trailing) el.insertBefore(dot, trailing);
      else el.appendChild(dot);
    }
  }

  function isNearViewport(el) {
    const rect = el.getBoundingClientRect();
    if (rect.width === 0 && rect.height === 0) return false;
    return rect.bottom >= -250 && rect.top <= (window.innerHeight || 900) + 250;
  }

  function enqueueElement(el, kind) {
    if (!settings.enabled) return;
    if (isElementInsideIgnoredContainer(el, kind)) return;

    const { chatId } = syncActiveChatIdentity();
    if (chatProfiler.isMuted(chatId)) {
      const existingMuted = elementStates.get(el);
      if (existingMuted) applyStateToElement(el, existingMuted);
      return;
    }

    const extractOpts = { noRichLinks: kind === 'button' || kind === 'command' || kind === 'quote' };
    const extracted = Tokenizer.extractTokenizedContent(el, extractOpts);
    if (!extracted.tokenizedText) return;

    const existing = elementStates.get(el);
    if (existing && existing.plainSignature === extracted.plainSignature) {
      if (existing.translatedText) {
        applyStateToElement(el, existing);
      }
      return;
    }

    const profile = chatProfiler.getProfile(chatId);
    const analysis = Tokenizer.analyzeForTranslation(
      extracted.tokenizedText,
      kind,
      settings.autoDetectLanguage !== false ? profile : null,
      { smartPerChatSkipVi: settings.smartPerChatSkipVi !== false }
    );

    if (settings.autoDetectLanguage !== false && analysis.detection) {
      const weightMult = kind === 'message' ? 1.0 : 0.55;
      chatProfiler.observe(chatId, extracted.plainSignature, analysis.detection, weightMult);
      scheduleSaveProfiles(false);
      updateFloatingBarUI();
      studio?.syncContext();
    }

    if (analysis.skip) {
      if (kind === 'message') {
        const isSent = Boolean(el.closest('.Message.own, .bubble.is-out'));
        recordChatSnippet(chatId, extracted.plainSignature, isSent ? 'me' : 'them');
      }
      return;
    }

    const isSentMsg = Boolean(el.closest('.Message.own, .bubble.is-out'));
    const role = isSentMsg ? 'me' : 'them';

    const det = analysis.detection || { lang: 'auto', confidence: 0, isMixed: false };
    const state = existing || {
      kind,
      showOriginal: false,
    };
    state.kind = kind;
    state.role = role;
    state.chatId = chatId;
    state.tokenizedText = extracted.tokenizedText;
    state.plainSignature = extracted.plainSignature;
    state.tokens = extracted.tokens;
    state.detectedLang = det.lang || 'auto';
    state.detectConfidence = det.confidence || 0;
    state.isMixed = Boolean(det.isMixed);
    state.translatedText = null;
    state.renderedForText = null;
    elementStates.set(el, state);
    trackedElements.add(el);

    if (kind === 'message') {
      recordChatSnippet(chatId, extracted.plainSignature, role);
    }

    const pronounMode = profile?.pronounMode || 'auto';
    const glossaryKey = settings.customGlossary || '';
    const cacheKey = `${pronounMode}:${glossaryKey}:${state.detectedLang}:${kind}:${extracted.tokenizedText}`;
    state.cacheKey = cacheKey;
    if (localCache.has(cacheKey)) {
      const cached = localCache.get(cacheKey);
      state.translatedText = cached.vi;
      state.detectedLang = cached.lang || state.detectedLang;
      state.engineUsed = cached.engine;
      applyStateToElement(el, state);
      return;
    }

    if (queuedElements.has(el)) return;
    queuedElements.add(el);

    showPendingIndicator(el, state);

    pendingQueue.push({
      id: batchCounter++,
      el,
      chatId,
      kind,
      role,
      text: extracted.tokenizedText,
      plainSignature: extracted.plainSignature,
      detectedLang: state.detectedLang,
      confidence: state.detectConfidence,
      isMixed: state.isMixed,
      cacheKey,
    });

    const totalChars = pendingQueue.reduce((sum, item) => sum + item.text.length, 0);
    if (pendingQueue.length >= 18 || totalChars >= 3800) {
      if (batchTimer) {
        clearTimeout(batchTimer);
        batchTimer = null;
      }
      flushPendingQueue();
    } else if (!batchTimer) {
      batchTimer = setTimeout(() => {
        batchTimer = null;
        flushPendingQueue();
      }, 260);
    }
  }

  async function flushPendingQueue() {
    if (isFlushing || pendingQueue.length === 0) return;
    isFlushing = true;

    try {
      while (pendingQueue.length > 0) {
        const chunk = [];
        let charCount = 0;
        let chunkChatId = null;

        while (pendingQueue.length > 0 && chunk.length < 18) {
          const next = pendingQueue[0];
          if (chunk.length > 0 && (next.chatId !== chunkChatId || charCount + next.text.length > 4200)) {
            break;
          }
          pendingQueue.shift();
          queuedElements.delete(next.el);
          if (!next.el.isConnected) continue;
          const st = elementStates.get(next.el);
          if (!st || st.plainSignature !== next.plainSignature) continue;
          if (!chunkChatId) chunkChatId = next.chatId;
          chunk.push(next);
          charCount += next.text.length;
        }

        if (chunk.length === 0) continue;

        const chatContext = chatProfiler.getProfile(chunkChatId);
        const snippets = (recentChatSnippets.get(chunkChatId) || []).slice(-6);

        const resp = await safeSendMessage({
          type: 'TRANSLATE_BATCH',
          chatContext,
          contextSnippets: snippets,
          items: chunk.map((it) => ({
            id: it.id,
            kind: it.kind,
            role: it.role || 'them',
            text: it.text,
            detectedLang: it.detectedLang,
            confidence: it.confidence,
            isMixed: it.isMixed,
          })),
        });

        if (resp && resp.ok && resp.results) {
          if (resp.engineUsed) effectiveEngine = resp.engineUsed.split('+')[0];
          lastStatusNote = resp.statusNote || '';
          let profileUpdated = false;

          for (const item of chunk) {
            const res = resp.results[item.id];
            const st = elementStates.get(item.el);
            if (!st || st.plainSignature !== item.plainSignature) continue;

            if (st.pendingEl && st.pendingEl.isConnected) {
              st.pendingEl.remove();
            }

            if (res && res.vi) {
              const verifiedLang = Detector.normalizeLangCode(res.lang || st.detectedLang || 'auto');
              st.translatedText = res.vi;
              st.detectedLang = verifiedLang !== 'auto' ? verifiedLang : st.detectedLang;
              st.engineUsed = res.engine || effectiveEngine;

              localCache.set(item.cacheKey, { vi: res.vi, lang: st.detectedLang, engine: st.engineUsed });
              if (st.detectedLang && st.detectedLang !== item.detectedLang) {
                const pMode = chatProfiler.getPronounMode(item.chatId);
                localCache.set(`${pMode}:${settings.customGlossary || ''}:${st.detectedLang}:${item.kind}:${item.text}`, {
                  vi: res.vi,
                  lang: st.detectedLang,
                  engine: st.engineUsed,
                });
              }

              if (settings.autoDetectLanguage !== false && verifiedLang && verifiedLang !== 'auto') {
                chatProfiler.recordFeedback(item.chatId, verifiedLang, 1.15);
                profileUpdated = true;
              }
              applyStateToElement(item.el, st);
            }
          }

          if (profileUpdated) {
            scheduleSaveProfiles(false);
          }
          updateFloatingBarUI();
          studio?.syncContext();
        } else {
          lastStatusNote = resp?.statusNote || 'error';
          updateFloatingBarUI();
          for (const item of chunk) {
            const st = elementStates.get(item.el);
            if (st?.pendingEl?.isConnected) st.pendingEl.remove();
          }
        }
      }
    } finally {
      isFlushing = false;
      if (pendingQueue.length > 0 && !batchTimer) {
        batchTimer = setTimeout(() => {
          batchTimer = null;
          flushPendingQueue();
        }, 120);
      }
    }
  }

  const intersectionObserver = new IntersectionObserver(
    (entries) => {
      if (!settings.enabled) return;
      for (const entry of entries) {
        if (!entry.isIntersecting) continue;
        const el = entry.target;
        const kind = el.dataset.tgviKind || 'message';
        enqueueElement(el, kind);
      }
    },
    { root: null, rootMargin: '260px 0px', threshold: 0.01 }
  );

  function registerTarget(el, kind) {
    if (!el) return;

    let targetEl = el;
    if (kind === 'message' && el.classList.contains('message')) {
      const tm = el.querySelector(':scope > .translatable-message');
      if (tm) targetEl = tm;
    }

    if (isElementInsideIgnoredContainer(targetEl, kind)) return;

    targetEl.dataset.tgviKind = kind;
    const existing = elementStates.get(targetEl);
    if (existing) {
      const extractOpts = { noRichLinks: kind === 'button' || kind === 'command' || kind === 'quote' };
      const extracted = Tokenizer.extractTokenizedContent(targetEl, extractOpts);
      if (extracted.plainSignature && extracted.plainSignature !== existing.plainSignature) {
        enqueueElement(targetEl, kind);
      } else if (existing.translatedText && (!existing.rootEl?.isConnected && !existing.viBtnSpan?.isConnected && !existing.viCmdSpan?.isConnected)) {
        applyStateToElement(targetEl, existing);
      }
      return;
    }

    if (kind === 'button' || kind === 'command' || isNearViewport(targetEl)) {
      enqueueElement(targetEl, kind);
    } else {
      intersectionObserver.observe(targetEl);
    }
  }

  function scanDom() {
    syncActiveChatIdentity();
    if (!settings.enabled || chatProfiler.isMuted(activeChatId)) return;

    for (const sel of MESSAGE_SELECTORS) {
      document.querySelectorAll(sel).forEach((el) => registerTarget(el, 'message'));
    }

    if (settings.translateQuotes) {
      for (const sel of QUOTE_SELECTORS) {
        document.querySelectorAll(sel).forEach((el) => registerTarget(el, 'quote'));
      }
    }

    if (settings.translateButtons) {
      for (const sel of BUTTON_SELECTORS) {
        document.querySelectorAll(sel).forEach((el) => registerTarget(el, 'button'));
      }
      for (const sel of COMMAND_SELECTORS) {
        document.querySelectorAll(sel).forEach((el) => registerTarget(el, 'command'));
      }
    }
  }

  function scheduleScan() {
    if (scanTimer) return;
    scanTimer = setTimeout(() => {
      scanTimer = null;
      scanDom();
    }, 120);
  }

  function refreshAllRendered() {
    for (const el of Array.from(trackedElements)) {
      if (!el.isConnected) {
        trackedElements.delete(el);
        continue;
      }
      const st = elementStates.get(el);
      if (st) applyStateToElement(el, st);
    }
  }

  function resetAllTranslations() {
    localCache.clear();
    pendingQueue.length = 0;
    for (const el of Array.from(trackedElements)) {
      const st = elementStates.get(el);
      if (st) {
        st.translatedText = null;
        st.renderedForText = null;
        applyStateToElement(el, st);
      }
      elementStates.delete(el);
      trackedElements.delete(el);
    }
  }

  function retranslateSingleElement(el) {
    if (!el || !el.isConnected) return;
    const st = elementStates.get(el);
    if (!st) return;
    const kind = st.kind || 'message';
    if (st.cacheKey) localCache.delete(st.cacheKey);
    st.translatedText = null;
    st.renderedForText = null;
    applyStateToElement(el, st);
    elementStates.delete(el);
    trackedElements.delete(el);
    enqueueElement(el, kind);
  }

  function retranslateChatMessages(chatId) {
    for (const el of Array.from(trackedElements)) {
      const st = elementStates.get(el);
      if (!st || (chatId && st.chatId !== chatId)) continue;
      if (st.cacheKey) localCache.delete(st.cacheKey);
      st.translatedText = null;
      st.renderedForText = null;
      applyStateToElement(el, st);
      elementStates.delete(el);
      trackedElements.delete(el);
    }
    if (settings.enabled) scanDom();
  }

  function ensureDockMenu() {
    if (dockMenu) return dockMenu;
    const menu = document.createElement('div');
    menu.className = 'vi-dock-menu';
    menu.id = 'tgvi-dock-menu';
    menu.innerHTML = `
      <div class="vi-dock-menu-meta" data-role="engine-meta">TgViTrans</div>
      <button type="button" class="vi-dock-menu-item" data-menu-action="toggle-enabled">
        <span>Tự động dịch trang</span>
        <span class="vi-menu-pill" data-role="enabled-pill">BẬT</span>
      </button>
      <button type="button" class="vi-dock-menu-item" data-menu-action="toggle-orig">
        <span>Xem toàn bộ bản gốc</span>
        <span class="vi-menu-pill" data-role="orig-pill">TẮT</span>
      </button>
      <button type="button" class="vi-dock-menu-item" data-menu-action="toggle-chat-mute">
        <span data-role="mute-label">Dịch riêng chat này</span>
        <span class="vi-menu-pill" data-role="mute-pill">BẬT</span>
      </button>
      <div class="vi-dock-menu-divider"></div>
      <div class="vi-dock-menu-row">
        <label for="tgvi-menu-pronoun">Xưng hô đoạn chat này</label>
        <select id="tgvi-menu-pronoun">
          <option value="auto">Tự động</option>
          <option value="ban_minh">Mình / Bạn</option>
          <option value="anh_em">Anh / Em</option>
          <option value="em_anh">Em / Anh</option>
          <option value="toi_ban">Tôi / Bạn</option>
          <option value="tao_may">Tao / Mày</option>
        </select>
      </div>
      <div class="vi-dock-menu-divider"></div>
      <button type="button" class="vi-dock-menu-item" data-menu-action="collapse">
        <span>Thu gọn thanh công cụ</span>
        <span class="vi-menu-pill" data-role="collapse-pill">MỞ</span>
      </button>
    `;
    document.body.appendChild(menu);
    dockMenu = menu;

    const pronounSel = menu.querySelector('#tgvi-menu-pronoun');
    pronounSel?.addEventListener('change', () => {
      syncActiveChatIdentity();
      chatProfiler.setPronounMode(activeChatId, pronounSel.value);
      scheduleSaveProfiles(true);
      retranslateChatMessages(activeChatId);
      studio?.syncContext();
    });

    menu.addEventListener('click', async (e) => {
      const btn = e.target.closest('button[data-menu-action]');
      if (!btn) return;
      const act = btn.dataset.menuAction;
      if (act === 'toggle-enabled') {
        const nextEnabled = !settings.enabled;
        const resp = await safeSendMessage({ type: 'SAVE_SETTINGS', settings: { enabled: nextEnabled } });
        if (resp?.ok) settings = resp.settings;
        else settings.enabled = nextEnabled;
        updateFloatingBarUI();
        refreshAllRendered();
        if (settings.enabled) scanDom();
      } else if (act === 'toggle-orig') {
        globalShowOriginal = !globalShowOriginal;
        updateFloatingBarUI();
        refreshAllRendered();
      } else if (act === 'toggle-chat-mute') {
        syncActiveChatIdentity();
        const nextMuted = !chatProfiler.isMuted(activeChatId);
        chatProfiler.setMuted(activeChatId, nextMuted);
        scheduleSaveProfiles(true);
        updateFloatingBarUI();
        refreshAllRendered();
        if (!nextMuted && settings.enabled) scanDom();
      } else if (act === 'collapse') {
        floatingBar?.classList.toggle('is-collapsed');
        menu.classList.remove('is-open');
        updateFloatingBarUI();
      }
    });

    document.addEventListener('click', (e) => {
      if (!dockMenu || !dockMenu.classList.contains('is-open')) return;
      if (e.target.closest('#tgvi-dock-menu, #tgvi-floating-bar')) return;
      dockMenu.classList.remove('is-open');
    });

    return menu;
  }

  function syncDockMenuUI(engineText) {
    if (!dockMenu) return;
    const metaEl = dockMenu.querySelector('[data-role="engine-meta"]');
    const enabledPill = dockMenu.querySelector('[data-role="enabled-pill"]');
    const origPill = dockMenu.querySelector('[data-role="orig-pill"]');
    const mutePill = dockMenu.querySelector('[data-role="mute-pill"]');
    const collapsePill = dockMenu.querySelector('[data-role="collapse-pill"]');
    const pronounSel = dockMenu.querySelector('#tgvi-menu-pronoun');

    const profile = chatProfiler.getProfile(activeChatId);
    const isMuted = Boolean(profile.muted);
    const collapsed = Boolean(floatingBar?.classList.contains('is-collapsed'));

    if (metaEl) metaEl.textContent = engineText;
    if (enabledPill) {
      enabledPill.textContent = settings.enabled ? 'BẬT' : 'TẮT';
      enabledPill.classList.toggle('is-on', settings.enabled);
    }
    if (origPill) {
      origPill.textContent = globalShowOriginal ? 'ĐANG XEM GỐC' : 'TẮT';
      origPill.classList.toggle('is-on', globalShowOriginal);
    }
    if (mutePill) {
      mutePill.textContent = isMuted ? 'ĐANG TẮT' : 'ĐANG DỊCH';
      mutePill.classList.toggle('is-on', !isMuted);
    }
    if (collapsePill) {
      collapsePill.textContent = collapsed ? 'THU GỌN' : 'MỞ';
      collapsePill.classList.toggle('is-on', !collapsed);
    }
    if (pronounSel) {
      pronounSel.value = profile.pronounMode || 'auto';
    }
  }

  function updateFloatingBarUI() {
    if (!floatingBar) return;
    const dot = floatingBar.querySelector('.tgvi-status-dot');
    const langLabelEl = floatingBar.querySelector('.tgvi-lang-code');
    const dragBtn = floatingBar.querySelector('.tgvi-bar-drag');

    const hasGroqKey = Boolean(settings.groqApiKey && settings.groqApiKey.trim());
    const hasGeminiKey = Boolean(settings.geminiApiKey && settings.geminiApiKey.trim());

    let activeEngineLabel = 'Google Dịch';
    if (settings.engine === 'gemini' || (settings.engine === 'auto' && !hasGroqKey && hasGeminiKey)) {
      activeEngineLabel = 'Gemini AI';
    } else if (settings.engine === 'groq' || (settings.engine === 'auto' && hasGroqKey)) {
      activeEngineLabel = hasGeminiKey ? 'Groq + Gemini' : 'Groq AI';
    } else if (settings.engine === 'auto' && hasGeminiKey) {
      activeEngineLabel = 'Gemini AI';
    }

    let engineMeta = `TgViTrans v3.1 · ${activeEngineLabel}`;
    dot?.classList.remove('is-paused', 'is-warn');
    if (!settings.enabled) {
      dot?.classList.add('is-paused');
      engineMeta = 'TgViTrans · Đang tạm dừng';
    } else if (lastStatusNote === 'rate_limited' || lastStatusNote === 'invalid_key') {
      dot?.classList.add('is-warn');
      engineMeta =
        lastStatusNote === 'invalid_key' ? 'API Key lỗi (tự dùng Google)' : 'AI tạm hết hạn mức (tự dùng Google)';
    }

    const profile = chatProfiler.getProfile(activeChatId);
    const isMuted = Boolean(profile.muted);
    let shortLang = 'AUTO';
    let dragTip = `${engineMeta} · Kéo để di chuyển (bấm để mở rộng khi thu gọn)`;

    if (isMuted) {
      shortLang = 'TẮT';
      dragTip = 'Đoạn chat này đang tạm tắt dịch';
    } else if (profile.dominantLang === 'vi') {
      shortLang = 'VI';
      dragTip = `Nhóm tiếng Việt (${Math.round(profile.dominantConfidence * 100)}%) · Tin ngoại ngữ chèn vào vẫn được dịch`;
    } else if (profile.dominantLang && profile.dominantLang !== 'auto') {
      const domMeta = Detector.getLangMeta(profile.dominantLang);
      shortLang = domMeta.shortLabel;
      dragTip = `${engineMeta} · Ngôn ngữ chính: ${domMeta.viName} (${Math.round(profile.dominantConfidence * 100)}%)`;
    }

    if (langLabelEl) {
      langLabelEl.textContent = shortLang;
      langLabelEl.classList.toggle('is-muted', isMuted);
    }
    if (dragBtn) dragBtn.title = dragTip;

    const enterBtn = floatingBar.querySelector('[data-action="toggle-enter-auto"]');
    if (enterBtn) {
      const enterOn = settings.inlineEnterAutoTranslate === true;
      enterBtn.classList.toggle('is-enter-on', enterOn);
      enterBtn.textContent = enterOn ? '⚡ Việt→Gửi: ON' : '⚡ Việt→Gửi';
    }

    syncDockMenuUI(engineMeta);
    studio?.syncContext();
  }

  function findActiveTelegramComposer() {
    const webA = document.querySelector('#editable-message-text');
    if (webA && webA.offsetParent !== null) return webA;
    const webKList = document.querySelectorAll('.input-message-input[contenteditable="true"]:not(.input-field-input-fake)');
    for (const el of webKList) {
      if (el.offsetParent !== null) return el;
    }
    return webA || webKList[0] || null;
  }

  function matchComposerElement(target) {
    if (!target || target.nodeType !== 1) return null;
    const el = target.closest?.('#editable-message-text, .input-message-input[contenteditable="true"]');
    if (!el || el.classList.contains('input-field-input-fake')) return null;
    if (el.offsetParent === null) return null;
    const text = (el.innerText ?? el.textContent ?? '').replace(/\u00a0/g, ' ');
    return { el, kind: 'dm', text };
  }

  function insertIntoTelegramComposer(text, targetEl) {
    const input = (targetEl && targetEl.isConnected) ? targetEl : findActiveTelegramComposer();
    if (!input) return false;

    input.focus();
    const selection = window.getSelection();
    const range = document.createRange();
    range.selectNodeContents(input);
    selection.removeAllRanges();
    selection.addRange(range);

    let inserted = false;
    try {
      inserted = document.execCommand('insertText', false, text);
    } catch (_) {
      inserted = false;
    }
    if (!inserted) {
      input.textContent = text;
      input.dispatchEvent(new InputEvent('input', { bubbles: true, inputType: 'insertText', data: text }));
    }
    return true;
  }

  async function triggerTelegramSend(targetEl) {
    await new Promise((r) => setTimeout(r, 65));
    const sendBtn =
      document.querySelector('.Composer button.send:not(:disabled)') ||
      document.querySelector('button.Button.send:not(:disabled)') ||
      document.querySelector('button[aria-label="Send Message"]:not(:disabled)') ||
      document.querySelector('button.btn-send:not(:disabled)') ||
      document.querySelector('.btn-icon.btn-send:not(:disabled)');

    if (sendBtn && sendBtn.offsetParent !== null) {
      sendBtn.click();
      return { sent: true };
    }

    const input = (targetEl && targetEl.isConnected) ? targetEl : findActiveTelegramComposer();
    if (input) {
      input.dispatchEvent(
        new KeyboardEvent('keydown', {
          key: 'Enter',
          code: 'Enter',
          keyCode: 13,
          which: 13,
          bubbles: true,
          cancelable: true,
        })
      );
      return { sent: true };
    }

    return { sent: false, reason: 'no_send_button' };
  }

  studio = Studio.createStudio({
    prefix: 'tgvi',
    detector: Detector,
    sendMessage: safeSendMessage,
    getSettings: () => settings,
    saveSettings: async (partial) => {
      const resp = await safeSendMessage({ type: 'SAVE_SETTINGS', settings: partial });
      if (resp?.ok && resp.settings) settings = resp.settings;
      else settings = { ...settings, ...partial };
      updateFloatingBarUI();
      return settings;
    },
    getActiveChat: () => ({
      chatId: activeChatId,
      chatTitle: activeChatTitle,
      chatProfile: chatProfiler.getProfile(activeChatId),
      outgoingMeta: chatProfiler.resolveOutgoingLang(activeChatId, 'English'),
      isHomeFeed: false,
    }),
    getRecentMessages: (chatId) => (recentChatSnippets.get(chatId) || []).slice(-8),
    setPronounMode: (mode) => {
      chatProfiler.setPronounMode(activeChatId, mode);
      scheduleSaveProfiles(true);
      retranslateChatMessages(activeChatId);
    },
    matchComposerElement,
    setComposerText: insertIntoTelegramComposer,
    triggerSend: triggerTelegramSend,
  });

  function createFloatingBar() {
    if (floatingBar) return;
    const bar = document.createElement('div');
    bar.id = 'tgvi-floating-bar';
    bar.innerHTML = `
      <span class="tgvi-bar-drag" title="Kéo để di chuyển thanh công cụ">
        <span class="tgvi-status-dot"></span>
        <span class="tgvi-lang-code">AUTO</span>
      </span>
      <button type="button" class="tgvi-bar-btn tgvi-bar-item" data-action="toggle-enter-auto" title="Bật để gõ tiếng Việt thẳng trong ô chat Telegram rồi bấm Enter tự dịch & gửi">⚡ Việt→Gửi</button>
      <button type="button" class="tgvi-bar-btn tgvi-bar-item is-studio-trigger" data-action="outgoing" title="Mở bảng Soạn & Dịch ghim cố định (Ctrl+Shift+Y)">✍️ Soạn & Dịch</button>
      <button type="button" class="tgvi-bar-btn tgvi-bar-more" data-action="more" title="Tùy chọn khác">⋯</button>
    `;
    document.body.appendChild(bar);
    floatingBar = bar;
    ensureDockMenu();

    chrome.storage.local.get(BAR_POS_STORAGE_KEY, (data) => {
      const pos = data?.[BAR_POS_STORAGE_KEY];
      if (pos && typeof pos.left === 'number' && typeof pos.top === 'number') {
        bar.style.left = `${Math.max(8, Math.min(window.innerWidth - 120, pos.left))}px`;
        bar.style.top = `${Math.max(8, Math.min(window.innerHeight - 44, pos.top))}px`;
        bar.style.right = 'auto';
      }
    });

    const dragHandle = bar.querySelector('.tgvi-bar-drag');
    let dragging = false;
    let didMove = false;
    let startX = 0;
    let startY = 0;
    let origLeft = 0;
    let origTop = 0;

    dragHandle.addEventListener('mousedown', (e) => {
      dragging = true;
      didMove = false;
      const rect = bar.getBoundingClientRect();
      startX = e.clientX;
      startY = e.clientY;
      origLeft = rect.left;
      origTop = rect.top;
      e.preventDefault();
    });

    window.addEventListener('mousemove', (e) => {
      if (!dragging) return;
      if (Math.abs(e.clientX - startX) > 4 || Math.abs(e.clientY - startY) > 4) {
        didMove = true;
      }
      const nextLeft = Math.max(8, Math.min(window.innerWidth - 80, origLeft + (e.clientX - startX)));
      const nextTop = Math.max(8, Math.min(window.innerHeight - 40, origTop + (e.clientY - startY)));
      bar.style.left = `${nextLeft}px`;
      bar.style.top = `${nextTop}px`;
      bar.style.right = 'auto';
    });

    window.addEventListener('mouseup', () => {
      if (!dragging) return;
      dragging = false;
      if (!didMove && bar.classList.contains('is-collapsed')) {
        bar.classList.remove('is-collapsed');
        updateFloatingBarUI();
        return;
      }
      const rect = bar.getBoundingClientRect();
      chrome.storage.local.set({ [BAR_POS_STORAGE_KEY]: { left: rect.left, top: rect.top } });
    });

    bar.addEventListener('click', async (e) => {
      const btn = e.target.closest('button[data-action]');
      if (!btn) return;
      const action = btn.dataset.action;

      if (action === 'toggle-enter-auto') {
        const nextVal = !(settings.inlineEnterAutoTranslate === true);
        const resp = await safeSendMessage({ type: 'SAVE_SETTINGS', settings: { inlineEnterAutoTranslate: nextVal } });
        if (resp?.ok && resp.settings) settings = resp.settings;
        else settings.inlineEnterAutoTranslate = nextVal;
        updateFloatingBarUI();
      } else if (action === 'outgoing') {
        studio?.toggleStudio();
      } else if (action === 'more') {
        const menu = ensureDockMenu();
        const willOpen = !menu.classList.contains('is-open');
        if (willOpen) {
          const rect = bar.getBoundingClientRect();
          menu.style.top = `${Math.min(window.innerHeight - 230, rect.bottom + 6)}px`;
          menu.style.right = `${Math.max(10, window.innerWidth - rect.right)}px`;
          syncDockMenuUI(menu.querySelector('[data-role="engine-meta"]')?.textContent || 'TgViTrans v3.1');
        }
        menu.classList.toggle('is-open', willOpen);
      }
    });

    updateFloatingBarUI();
  }

  function initObservers() {
    const mutObserver = new MutationObserver((mutations) => {
      if (!settings.enabled) return;
      let shouldScan = false;
      for (const m of mutations) {
        const target = m.target;
        if (target && target.nodeType === 1 && target.closest('.tgvi-root, #tgvi-floating-bar, .vi-studio-modal, .vi-inline-toast, .vi-explain-popover')) {
          continue;
        }
        if (m.type === 'childList') {
          for (const added of m.addedNodes) {
            if (
              added.nodeType === 1 &&
              !added.classList?.contains('tgvi-root') &&
              !added.classList?.contains('tgvi-pending-dot') &&
              !added.classList?.contains('vi-studio-modal') &&
              !added.classList?.contains('vi-inline-toast') &&
              !added.classList?.contains('vi-explain-popover')
            ) {
              shouldScan = true;
              break;
            }
            if (added.nodeType === 3) {
              shouldScan = true;
              break;
            }
          }
        } else if (m.type === 'characterData') {
          shouldScan = true;
        }
        if (shouldScan) break;
      }
      if (shouldScan) scheduleScan();
    });

    mutObserver.observe(document.body, {
      childList: true,
      subtree: true,
      characterData: true,
    });

    const handleNavSwitch = () => {
      syncActiveChatIdentity();
      if (settings.enabled) {
        scanDom();
        setTimeout(() => scanDom(), 180);
      }
    };
    window.addEventListener('hashchange', handleNavSwitch);
    window.addEventListener('popstate', handleNavSwitch);

    document.addEventListener(
      'keydown',
      (e) => {
        studio?.handleComposerKeyDown(e);
      },
      true
    );

    window.addEventListener('keydown', (e) => {
      if (e.ctrlKey && e.shiftKey && e.key.toLowerCase() === 'y') {
        e.preventDefault();
        studio?.toggleStudio();
      }
    });
  }

  async function bootstrap() {
    const resp = await safeSendMessage({ type: 'GET_SETTINGS' });
    if (resp && resp.ok && resp.settings) {
      settings = resp.settings;
      effectiveEngine = resp.effectiveEngine || 'google';
    }

    try {
      const pData = await chrome.storage.local.get(CHAT_PROFILES_STORAGE_KEY);
      if (Array.isArray(pData?.[CHAT_PROFILES_STORAGE_KEY])) {
        chatProfiler.importState(pData[CHAT_PROFILES_STORAGE_KEY]);
      }
    } catch (_) {
      // Ignore profile load errors
    }

    syncActiveChatIdentity();
    createFloatingBar();
    initObservers();
    if (settings.enabled) scanDom();

    chrome.storage.onChanged.addListener((changes, area) => {
      if (area !== 'local') return;

      if (changes[CHAT_PROFILES_STORAGE_KEY] && changes[CHAT_PROFILES_STORAGE_KEY].newValue === undefined) {
        chatProfiler.clear();
        syncActiveChatIdentity();
        updateFloatingBarUI();
        refreshAllRendered();
        if (settings.enabled) scanDom();
      }

      if (!changes[SETTINGS_STORAGE_KEY]) return;
      const oldSettings = settings;
      const newSettings = changes[SETTINGS_STORAGE_KEY].newValue || settings;
      settings = newSettings;

      const modelOrToneChanged =
        oldSettings.engine !== newSettings.engine ||
        oldSettings.groqApiKey !== newSettings.groqApiKey ||
        oldSettings.groqModel !== newSettings.groqModel ||
        oldSettings.geminiApiKey !== newSettings.geminiApiKey ||
        oldSettings.geminiModel !== newSettings.geminiModel ||
        oldSettings.tone !== newSettings.tone ||
        (oldSettings.customGlossary || '') !== (newSettings.customGlossary || '');

      lastStatusNote = '';
      updateFloatingBarUI();

      if (modelOrToneChanged) {
        resetAllTranslations();
        if (settings.enabled) scanDom();
      } else {
        refreshAllRendered();
        if (settings.enabled) scanDom();
      }
    });
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', bootstrap, { once: true });
  } else {
    bootstrap();
  }
})();
