(function () {
  'use strict';

  const Tokenizer = window.XViTokenizer;
  const Detector = window.XViLangDetector;
  const Studio = window.XViStudio;
  if (!Tokenizer || !Detector || !Studio) return;

  const SETTINGS_STORAGE_KEY = 'xvi_settings_v1';
  const BAR_POS_STORAGE_KEY = 'xvi_bar_pos_v1';
  const CHAT_PROFILES_STORAGE_KEY = 'xvi_chat_profiles_v1';

  const SHADOW_HOST_SELECTOR = '[data-testid="xchatEmbedRoute"], [data-testid="xchatEmbedOverlays"]';
  const SHADOW_STYLE_ID = 'xvi-shadow-style';

  const SHADOW_CSS = `
    .xvi-hidden-orig {
      display: none !important;
    }
    .xvi-root {
      display: inline;
      font-size: inherit;
      line-height: inherit;
      color: inherit;
      white-space: pre-wrap;
      word-break: break-word;
      overflow-wrap: anywhere;
      unicode-bidi: plaintext;
      max-width: 100%;
    }
    .xvi-root.xvi-is-bilingual {
      display: block;
      flex-basis: 100%;
      width: 100%;
      margin-top: 5px;
      padding-top: 5px;
      border-top: 1px dashed rgba(148, 163, 184, 0.38);
    }
    [data-message-content-column="sent"] .xvi-root.xvi-is-bilingual {
      border-top-color: rgba(255, 255, 255, 0.35);
    }
    .xvi-root.xvi-showing-orig {
      display: inline-flex;
      align-items: center;
      margin-inline-start: 6px;
      vertical-align: baseline;
    }
    .xvi-root.xvi-showing-orig .xvi-text {
      display: none !important;
    }
    .xvi-text {
      display: inline;
      white-space: pre-wrap;
    }
    .xvi-controls {
      display: inline-flex;
      align-items: center;
      gap: 0;
      margin-inline-start: 5px;
      vertical-align: baseline;
      user-select: none;
    }
    .xvi-pill-btn {
      appearance: none;
      border: 1px solid rgba(148, 163, 184, 0.22);
      background: transparent;
      color: inherit;
      opacity: 0.45;
      font-family: inherit;
      font-size: 10px !important;
      font-weight: 600;
      line-height: 1.15 !important;
      padding: 1px 6px;
      border-radius: 999px;
      cursor: pointer;
      transition: opacity 0.15s ease, background-color 0.15s ease, border-color 0.15s ease;
    }
    .xvi-pill-btn:hover {
      opacity: 1;
      background: rgba(29, 155, 240, 0.18);
      border-color: rgba(29, 155, 240, 0.5);
    }
    .xvi-pill-btn.is-orig {
      background: rgba(29, 155, 240, 0.14);
      border-color: rgba(29, 155, 240, 0.42);
      opacity: 0.85;
    }
    .xvi-pill-btn.xvi-micro-btn {
      display: inline-flex;
      align-items: center;
      justify-content: center;
      opacity: 0;
      max-width: 0;
      padding: 0;
      margin: 0;
      border-width: 0;
      overflow: hidden;
      pointer-events: none;
      transition: opacity 0.14s ease, max-width 0.14s ease, padding 0.14s ease, margin 0.14s ease;
    }
    [data-testid^="message-text-"]:hover .xvi-micro-btn,
    [data-message-content]:hover .xvi-micro-btn,
    .xvi-root:hover .xvi-micro-btn {
      opacity: 0.85;
      max-width: 24px;
      padding: 1px 4px;
      margin-inline-start: 3px;
      border-width: 1px;
      pointer-events: auto;
    }
    .xvi-micro-btn:hover {
      opacity: 1 !important;
    }
    [data-message-content-column="sent"] .xvi-pill-btn {
      border-color: rgba(255, 255, 255, 0.28);
      background: transparent;
      color: #ffffff;
    }
    [data-message-content-column="sent"] .xvi-pill-btn:hover,
    [data-message-content-column="sent"] .xvi-pill-btn.is-orig {
      background: rgba(255, 255, 255, 0.2);
      border-color: rgba(255, 255, 255, 0.62);
    }
    .xvi-link {
      color: #1d9bf0;
      text-decoration: none;
      cursor: pointer;
    }
    .xvi-link:hover {
      text-decoration: underline;
    }
    [data-message-content-column="sent"] .xvi-link {
      color: #ffffff;
      text-decoration: underline;
    }
    .xvi-code {
      font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
      font-size: 0.88em;
      padding: 1px 5px;
      border-radius: 4px;
      background: rgba(148, 163, 184, 0.18);
      white-space: pre-wrap;
    }
    .xvi-pre {
      font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
      font-size: 0.85em;
      margin: 4px 0;
      padding: 6px 8px;
      border-radius: 6px;
      background: rgba(148, 163, 184, 0.18);
      white-space: pre-wrap;
      overflow-x: auto;
    }
    .xvi-pending-dot {
      display: inline-block;
      margin-inline-start: 5px;
      font-size: 11px !important;
      line-height: 1 !important;
      opacity: 0.7;
      vertical-align: middle;
      animation: xvi-pulse 1.1s ease-in-out infinite;
    }
    @keyframes xvi-pulse {
      0%, 100% { opacity: 0.35; }
      50% { opacity: 0.9; }
    }
  `;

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
    translateDMs: true,
    translateTweets: true,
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
  let activeChatId = 'feed:home';
  let activeChatTitle = '';
  let lastKnownPathname = window.location.pathname;

  const chatProfiler = Detector.createChatLanguageProfiler();
  let profileSaveTimer = null;

  const attachedShadowRoots = new WeakSet();
  const shadowHosts = new Set();

  const elementStates = new WeakMap();
  const trackedElements = new Set();
  const localCache = new Map();
  const recentChatSnippets = new Map();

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

  function readShadowChatTitle(sr) {
    if (!sr) return '';
    const el =
      sr.querySelector('[data-testid="dm-conversation-username"] .line-clamp-1') ||
      sr.querySelector('[data-testid="dm-conversation-username"]');
    return el && el.textContent ? el.textContent.trim() : '';
  }

  function getActiveChatIdentity() {
    const path = window.location.pathname || '/';
    let chatId = 'feed:home';
    let chatTitle = 'X Timeline';

    const xchatMatch = path.match(/^\/i\/chat\/([^/?#]+)/);
    const dmMatch = path.match(/^\/messages\/([^/?#]+)/);

    if (xchatMatch) {
      chatId = `xchat:${xchatMatch[1]}`;
      const routeHost = document.querySelector('[data-testid="xchatEmbedRoute"]');
      chatTitle = readShadowChatTitle(routeHost?.shadowRoot) || 'XChat';
    } else if (path.startsWith('/i/chat')) {
      chatId = 'xchat:inbox';
      chatTitle = 'XChat';
    } else if (dmMatch && dmMatch[1] !== 'compose') {
      chatId = `dm:${dmMatch[1]}`;
      const hdr =
        document.querySelector('[data-testid="DmActivityViewport"] h2') ||
        document.querySelector('[data-testid="DM_Conversation_Header"]');
      chatTitle = hdr?.textContent?.trim() || 'X DM';
    } else if (path.startsWith('/messages')) {
      chatId = 'dm:inbox';
      chatTitle = 'X Messages';
    } else if (/^\/(home|explore|notifications|bookmarks|search|i\/)?$/i.test(path) || /^\/(home|explore|notifications|bookmarks|search)\b/i.test(path)) {
      chatId = 'feed:home';
      chatTitle = 'X Timeline';
    } else {
      const userMatch = path.match(/^\/([A-Za-z0-9_]{1,30})(\/|$)/);
      if (userMatch && !['i', 'home', 'explore', 'notifications', 'messages', 'bookmarks', 'search', 'settings'].includes(userMatch[1].toLowerCase())) {
        chatId = `feed:user:${userMatch[1].toLowerCase()}`;
        chatTitle = `@${userMatch[1]}`;
      }
    }

    return { chatId, chatTitle };
  }

  function resolveElementChatContext(el) {
    const rootNode = el.getRootNode ? el.getRootNode() : document;
    if (rootNode && rootNode.host) {
      const hostTestId = rootNode.host.getAttribute?.('data-testid');
      if (hostTestId === 'xchatEmbedOverlays') {
        const overlayTitle = readShadowChatTitle(rootNode);
        if (overlayTitle) {
          chatProfiler.seedTitle(`xchat-overlay:${overlayTitle}`, overlayTitle);
          return {
            chatId: `xchat-overlay:${overlayTitle}`,
            chatTitle: overlayTitle,
          };
        }
      }
    }
    return { chatId: activeChatId, chatTitle: activeChatTitle };
  }

  function syncActiveChatIdentity() {
    const { chatId, chatTitle } = getActiveChatIdentity();
    const changed = chatId !== activeChatId || chatTitle !== activeChatTitle;
    activeChatId = chatId;
    activeChatTitle = chatTitle;

    if (chatTitle && chatId !== 'feed:home') {
      chatProfiler.seedTitle(activeChatId, chatTitle);
    }

    if (changed) {
      updateFloatingBarUI();
      studio?.syncContext();
    }
    return { chatId: activeChatId, chatTitle: activeChatTitle, changed };
  }

  function recordChatSnippet(chatId, text, role = 'them') {
    if (!chatId || !text || chatId === 'feed:home') return;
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

  function ensureShadowStyle(sr) {
    if (!sr || sr.getElementById(SHADOW_STYLE_ID)) return;
    const style = document.createElement('style');
    style.id = SHADOW_STYLE_ID;
    style.textContent = SHADOW_CSS;
    sr.prepend(style);
  }

  function mutationTouchesOnlyExtension(m) {
    const target = m.target;
    if (target && target.nodeType === 1) {
      if (
        target.id === SHADOW_STYLE_ID ||
        target.closest('.xvi-root, #xvi-floating-bar, #xvi-dock-menu, .vi-studio-modal, .vi-inline-toast, .vi-explain-popover')
      ) {
        return true;
      }
    }
    if (m.type === 'childList') {
      for (const added of m.addedNodes) {
        if (added.nodeType === 1) {
          if (
            added.id === SHADOW_STYLE_ID ||
            added.id === 'xvi-floating-bar' ||
            added.id === 'xvi-dock-menu' ||
            added.classList?.contains('vi-studio-modal') ||
            added.classList?.contains('vi-inline-toast') ||
            added.classList?.contains('vi-explain-popover') ||
            added.classList?.contains('xvi-root') ||
            added.classList?.contains('xvi-pending-dot')
          ) {
            continue;
          }
          return false;
        }
        if (added.nodeType === 3) return false;
      }
      return true;
    }
    return false;
  }

  function discoverShadowRoots() {
    document.querySelectorAll(SHADOW_HOST_SELECTOR).forEach((host) => {
      const sr = host.shadowRoot;
      if (!sr) return;
      ensureShadowStyle(sr);
      shadowHosts.add(host);
      if (!attachedShadowRoots.has(sr)) {
        attachedShadowRoots.add(sr);
        sr.addEventListener(
          'keydown',
          (e) => {
            studio?.handleComposerKeyDown(e);
          },
          true
        );
        const srObserver = new MutationObserver((mutations) => {
          if (!settings.enabled) return;
          for (const m of mutations) {
            if (!mutationTouchesOnlyExtension(m)) {
              scheduleScan();
              return;
            }
          }
        });
        srObserver.observe(sr, {
          childList: true,
          subtree: true,
          characterData: true,
        });
      }
    });

    for (const host of Array.from(shadowHosts)) {
      if (!host.isConnected) {
        shadowHosts.delete(host);
      }
    }
  }

  function isElementInsideIgnoredContainer(el, kind) {
    if (!el || !el.isConnected) return true;
    if (el.closest('.xvi-root, #xvi-floating-bar, #xvi-dock-menu, .vi-studio-modal, .vi-inline-toast, .vi-explain-popover')) return true;
    if (kind === 'dm' && !settings.translateOwnMessages && el.closest('[data-message-content-column="sent"]')) {
      return true;
    }
    return false;
  }

  function createMicroSvg(type) {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.setAttribute('width', '11');
    svg.setAttribute('height', '11');
    svg.setAttribute('viewBox', '0 0 24 24');
    svg.setAttribute('fill', 'none');
    svg.setAttribute('stroke', 'currentColor');
    svg.setAttribute('stroke-width', '2.1');
    svg.setAttribute('stroke-linecap', 'round');
    svg.setAttribute('stroke-linejoin', 'round');
    if (type === 'explain') {
      const p1 = document.createElementNS('http://www.w3.org/2000/svg', 'path');
      p1.setAttribute('d', 'M9 18h6M10 22h4M15.09 14c.18-.98.65-1.74 1.41-2.5A4.65 4.65 0 0 0 18 8 6 6 0 0 0 6 8c0 1 .23 2.23 1.5 3.5A4.61 4.61 0 0 1 8.91 14');
      svg.appendChild(p1);
    } else {
      const p1 = document.createElementNS('http://www.w3.org/2000/svg', 'polyline');
      p1.setAttribute('points', '9 17 4 12 9 7');
      const p2 = document.createElementNS('http://www.w3.org/2000/svg', 'path');
      p2.setAttribute('d', 'M20 18v-2a4 4 0 0 0-4-4H4');
      svg.appendChild(p1);
      svg.appendChild(p2);
    }
    return svg;
  }

  function renderElementState(hostEl, state) {
    if (!hostEl || !hostEl.isConnected) return;

    const isChatMuted = chatProfiler.isMuted(state.chatId || activeChatId);
    const shouldHideAll = !settings.enabled || isChatMuted;

    if (shouldHideAll || !state.translatedText) {
      hostEl.classList.remove('xvi-hidden-orig');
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
      const rootTag = state.kind === 'tweet' ? 'div' : 'span';
      const root = document.createElement(rootTag);
      root.className = state.kind === 'tweet' ? 'xvi-root xvi-tweet-root' : 'xvi-root';

      const textSpan = document.createElement('span');
      textSpan.className = 'xvi-text';

      const controls = document.createElement('span');
      controls.className = 'xvi-controls';

      const pill = document.createElement('button');
      pill.type = 'button';
      pill.className = 'xvi-pill-btn';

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
        renderElementState(hostEl, state);
      });

      const explainBtn = document.createElement('button');
      explainBtn.type = 'button';
      explainBtn.className = 'xvi-pill-btn xvi-micro-btn';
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
      replyBtn.className = 'xvi-pill-btn xvi-micro-btn';
      replyBtn.appendChild(createMicroSvg('reply'));
      replyBtn.title = 'Trả lời câu này trong khung Soạn & Dịch';
      bindStop(replyBtn);
      replyBtn.addEventListener('click', (e) => {
        e.preventDefault();
        e.stopPropagation();
        studio?.openWithReply(state.plainSignature);
      });

      controls.appendChild(pill);
      controls.appendChild(explainBtn);
      controls.appendChild(replyBtn);
      root.appendChild(textSpan);
      root.appendChild(controls);

      state.rootEl = root;
      state.textSpan = textSpan;
      state.pillBtn = pill;
      state.explainBtn = explainBtn;
      state.replyBtn = replyBtn;

      hostEl.insertAdjacentElement('afterend', root);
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

    state.rootEl.classList.toggle('xvi-is-bilingual', !isReplaceMode && !showOrig);
    state.rootEl.classList.toggle('xvi-showing-orig', showOrig);

    const langMeta = Detector.getLangMeta(state.detectedLang || 'auto');
    const hasKnownLang = langMeta && langMeta.code !== 'auto' && langMeta.code !== 'vi';
    const langHintText = hasKnownLang ? `Phát hiện: ${langMeta.viName} · ` : '';
    const engLabel = state.engineUsed === 'gemini' ? 'Gemini' : state.engineUsed === 'groq' ? 'Groq AI' : 'Google Dịch';

    if (showOrig) {
      hostEl.classList.remove('xvi-hidden-orig');
      state.pillBtn.textContent = 'VI';
      state.pillBtn.title = `${langHintText}Chuyển lại bản dịch tiếng Việt`;
      state.pillBtn.classList.add('is-orig');
    } else if (isReplaceMode) {
      hostEl.classList.add('xvi-hidden-orig');
      state.pillBtn.textContent = settings.showLangBadge !== false && hasKnownLang ? langMeta.shortLabel : 'Gốc';
      state.pillBtn.title = `${langHintText}Bấm để xem bản gốc (${engLabel})`;
      state.pillBtn.classList.remove('is-orig');
    } else {
      hostEl.classList.remove('xvi-hidden-orig');
      state.pillBtn.textContent = hasKnownLang && settings.showLangBadge !== false
        ? langMeta.shortLabel
        : engLabel;
      state.pillBtn.title = `${langHintText}Đang hiện song song (Gốc + Tiếng Việt · ${engLabel})`;
      state.pillBtn.classList.remove('is-orig');
    }
  }

  function showPendingIndicator(el, state) {
    if (state.pendingEl && state.pendingEl.isConnected) return;
    const dot = document.createElement('span');
    dot.className = 'xvi-pending-dot';
    dot.textContent = '⏳';
    dot.title = 'Đang phát hiện ngôn ngữ & dịch...';
    state.pendingEl = dot;
    el.insertAdjacentElement('afterend', dot);
  }

  function isNearViewport(el) {
    const rect = el.getBoundingClientRect();
    if (rect.width === 0 && rect.height === 0) return false;
    return rect.bottom >= -260 && rect.top <= (window.innerHeight || 900) + 260;
  }

  function enqueueElement(el, kind) {
    if (!settings.enabled) return;
    if (isElementInsideIgnoredContainer(el, kind)) return;

    syncActiveChatIdentity();
    const { chatId } = resolveElementChatContext(el);

    if (chatProfiler.isMuted(chatId)) {
      const existingMuted = elementStates.get(el);
      if (existingMuted) renderElementState(el, existingMuted);
      return;
    }

    const extracted = Tokenizer.extractTokenizedContent(el, { noRichLinks: false });
    if (!extracted.tokenizedText) return;

    const existing = elementStates.get(el);
    if (existing && existing.plainSignature === extracted.plainSignature) {
      if (existing.translatedText) {
        renderElementState(el, existing);
      }
      return;
    }

    const isSharedHomeFeed = chatId === 'feed:home';
    const profile = isSharedHomeFeed ? null : chatProfiler.getProfile(chatId);
    const analyzeOpts = {
      smartPerChatSkipVi: isSharedHomeFeed ? false : settings.smartPerChatSkipVi !== false,
    };

    const analysis = Tokenizer.analyzeForTranslation(
      extracted.tokenizedText,
      kind,
      settings.autoDetectLanguage !== false ? profile : null,
      analyzeOpts
    );

    if (!isSharedHomeFeed && settings.autoDetectLanguage !== false && analysis.detection) {
      const weightMult = kind === 'dm' ? 1.0 : 0.7;
      chatProfiler.observe(chatId, extracted.plainSignature, analysis.detection, weightMult);
      scheduleSaveProfiles(false);
      updateFloatingBarUI();
      studio?.syncContext();
    }

    if (analysis.skip) {
      if (kind === 'dm') {
        const isSent = Boolean(el.closest('[data-message-content-column="sent"]'));
        recordChatSnippet(chatId, extracted.plainSignature, isSent ? 'me' : 'them');
      }
      return;
    }

    const isSentMsg = kind === 'dm' && Boolean(el.closest('[data-message-content-column="sent"]'));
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

    if (kind === 'dm') {
      recordChatSnippet(chatId, extracted.plainSignature, role);
    }

    const pronounMode = isSharedHomeFeed ? 'auto' : (profile?.pronounMode || 'auto');
    const glossaryKey = settings.customGlossary || '';
    const cacheKey = `${pronounMode}:${glossaryKey}:${state.detectedLang}:${kind}:${extracted.tokenizedText}`;
    state.cacheKey = cacheKey;
    if (localCache.has(cacheKey)) {
      const cached = localCache.get(cacheKey);
      state.translatedText = cached.vi;
      state.detectedLang = cached.lang || state.detectedLang;
      state.engineUsed = cached.engine;
      renderElementState(el, state);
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

        const isSharedHomeFeed = chunkChatId === 'feed:home';
        const chatContext = isSharedHomeFeed ? null : chatProfiler.getProfile(chunkChatId);
        const snippets = isSharedHomeFeed ? [] : (recentChatSnippets.get(chunkChatId) || []).slice(-6);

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
                const pMode = item.chatId === 'feed:home' ? 'auto' : chatProfiler.getPronounMode(item.chatId);
                localCache.set(`${pMode}:${settings.customGlossary || ''}:${st.detectedLang}:${item.kind}:${item.text}`, {
                  vi: res.vi,
                  lang: st.detectedLang,
                  engine: st.engineUsed,
                });
              }

              if (item.chatId !== 'feed:home' && settings.autoDetectLanguage !== false && verifiedLang && verifiedLang !== 'auto') {
                chatProfiler.recordFeedback(item.chatId, verifiedLang, 1.15);
                profileUpdated = true;
              }
              renderElementState(item.el, st);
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
        const kind = el.dataset.xviKind || 'tweet';
        enqueueElement(el, kind);
      }
    },
    { root: null, rootMargin: '260px 0px', threshold: 0.01 }
  );

  function registerTarget(el, kind) {
    if (!el) return;
    if (isElementInsideIgnoredContainer(el, kind)) return;

    el.dataset.xviKind = kind;
    const existing = elementStates.get(el);
    if (existing) {
      const extracted = Tokenizer.extractTokenizedContent(el, { noRichLinks: false });
      if (extracted.plainSignature && extracted.plainSignature !== existing.plainSignature) {
        enqueueElement(el, kind);
      } else if (existing.translatedText && !existing.rootEl?.isConnected) {
        renderElementState(el, existing);
      }
      return;
    }

    if (kind === 'dm' || isNearViewport(el)) {
      enqueueElement(el, kind);
    } else {
      intersectionObserver.observe(el);
    }
  }

  function scanDom() {
    discoverShadowRoots();
    syncActiveChatIdentity();
    if (!settings.enabled || chatProfiler.isMuted(activeChatId)) return;

    if (settings.translateDMs !== false) {
      for (const host of shadowHosts) {
        if (!host.isConnected || !host.shadowRoot) continue;
        host.shadowRoot.querySelectorAll('span[data-message-text]').forEach((el) => {
          registerTarget(el, 'dm');
        });
      }
      if (window.location.pathname.startsWith('/messages')) {
        document.querySelectorAll('[data-testid="messageEntry"] [data-testid="tweetText"]').forEach((el) => {
          registerTarget(el, 'dm');
        });
      }
    }

    if (settings.translateTweets !== false) {
      document.querySelectorAll('[data-testid="tweetText"]').forEach((el) => {
        if (el.closest('[data-testid="messageEntry"]')) return;
        registerTarget(el, 'tweet');
      });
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
      if (st) renderElementState(el, st);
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
        renderElementState(el, st);
      }
      elementStates.delete(el);
      trackedElements.delete(el);
    }
  }

  function retranslateSingleElement(el) {
    if (!el || !el.isConnected) return;
    const st = elementStates.get(el);
    if (!st) return;
    const kind = st.kind || 'dm';
    if (st.cacheKey) localCache.delete(st.cacheKey);
    st.translatedText = null;
    st.renderedForText = null;
    renderElementState(el, st);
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
      renderElementState(el, st);
      elementStates.delete(el);
      trackedElements.delete(el);
    }
    if (settings.enabled) scanDom();
  }

  function updateFloatingBarUI() {
    if (!floatingBar) return;
    const dot = floatingBar.querySelector('.xvi-status-dot');
    const titleEl = floatingBar.querySelector('.xvi-bar-title');
    const dragHandle = floatingBar.querySelector('.xvi-bar-drag');
    const enterBtn = floatingBar.querySelector('[data-action="toggle-enter-auto"]');

    const profile = chatProfiler.getProfile(activeChatId);
    const isMuted = Boolean(profile.muted);

    let engineLabel = 'Google Free';
    if (effectiveEngine === 'gemini') engineLabel = 'Gemini AI';
    else if (effectiveEngine === 'groq') engineLabel = 'Groq AI';

    dot.classList.remove('is-paused', 'is-warn', 'is-muted');
    let shortCode = 'AUTO';
    let tip = `X-ViTrans · ${engineLabel}`;

    if (!settings.enabled) {
      dot.classList.add('is-paused');
      shortCode = 'TẮT';
      tip = 'X-ViTrans đang tạm dừng · Mở menu (⋯) để bật lại';
    } else if (isMuted) {
      dot.classList.add('is-muted');
      shortCode = 'TẮT CHAT';
      tip = 'Đoạn chat này đang tạm tắt dịch · Mở menu (⋯) để bật lại';
    } else {
      if (lastStatusNote === 'rate_limited' || lastStatusNote === 'invalid_key') {
        dot.classList.add('is-warn');
        tip =
          lastStatusNote === 'invalid_key'
            ? 'API Key lỗi (đang dùng Google Dịch)'
            : 'AI đang bận giới hạn lượt (đang dùng Google Dịch)';
      }
      if (activeChatId === 'feed:home') {
        shortCode = 'FEED';
        tip += ' · Tự nhận diện từng bài trên Bảng tin';
      } else if (profile.dominantLang && profile.dominantLang !== 'auto') {
        const domMeta = Detector.getLangMeta(profile.dominantLang);
        shortCode = domMeta.shortLabel;
        tip += ` · Ngôn ngữ: ${domMeta.viName} (${Math.round(profile.dominantConfidence * 100)}%)`;
      } else {
        shortCode = 'AUTO';
        tip += ' · Đang nhận diện ngôn ngữ';
      }
    }

    titleEl.textContent = shortCode;
    if (dragHandle) dragHandle.title = `${tip} · Kéo để di chuyển`;

    if (enterBtn) {
      const enterOn = settings.inlineEnterAutoTranslate === true;
      enterBtn.classList.toggle('is-enter-on', enterOn);
      enterBtn.textContent = '⚡ Việt→Gửi';
      enterBtn.title = enterOn
        ? 'Đang BẬT: Gõ tiếng Việt trong ô chat rồi bấm Enter để tự dịch & gửi'
        : 'Đang TẮT: Bấm để bật chế độ gõ tiếng Việt + Enter tự dịch & gửi';
    }

    if (dockMenu && !dockMenu.classList.contains('is-hidden')) {
      syncDockMenuUI();
    }
    studio?.syncContext();
  }

  function syncDockMenuUI() {
    if (!dockMenu) return;
    const profile = chatProfiler.getProfile(activeChatId);
    const isMuted = Boolean(profile.muted);

    const enabledBadge = dockMenu.querySelector('[data-menu="toggle-enabled"] .vi-menu-badge');
    if (enabledBadge) {
      enabledBadge.textContent = settings.enabled ? 'BẬT' : 'TẮT';
      enabledBadge.classList.toggle('is-on', settings.enabled);
    }

    const origBadge = dockMenu.querySelector('[data-menu="toggle-orig"] .vi-menu-badge');
    if (origBadge) {
      origBadge.textContent = globalShowOriginal ? 'BẬT' : 'TẮT';
      origBadge.classList.toggle('is-on', globalShowOriginal);
    }

    const muteBadge = dockMenu.querySelector('[data-menu="toggle-chat-mute"] .vi-menu-badge');
    if (muteBadge) {
      muteBadge.textContent = isMuted ? 'ĐANG TẮT' : 'ĐANG BẬT';
      muteBadge.classList.toggle('is-warn', isMuted);
      muteBadge.classList.toggle('is-on', !isMuted);
    }

    const pronounRow = dockMenu.querySelector('.vi-menu-pronoun');
    const pronounSel = dockMenu.querySelector(`#xvi-menu-pronoun`);
    if (pronounRow && pronounSel) {
      pronounRow.style.display = activeChatId === 'feed:home' ? 'none' : '';
      pronounSel.value = profile.pronounMode || 'auto';
    }

    const collapseBtn = dockMenu.querySelector('[data-menu="collapse"]');
    if (collapseBtn && floatingBar) {
      collapseBtn.textContent = floatingBar.classList.contains('is-collapsed')
        ? 'Mở rộng thanh công cụ'
        : 'Thu gọn thanh công cụ';
    }
  }

  function ensureDockMenu() {
    if (dockMenu && dockMenu.isConnected) return dockMenu;
    const menu = document.createElement('div');
    menu.id = 'xvi-dock-menu';
    menu.className = 'vi-dock-menu is-hidden';
    menu.innerHTML = `
      <button type="button" class="vi-menu-item" data-menu="toggle-enabled">
        <span>Tự động dịch</span>
        <span class="vi-menu-badge is-on">BẬT</span>
      </button>
      <button type="button" class="vi-menu-item" data-menu="toggle-orig">
        <span>Xem toàn bộ gốc</span>
        <span class="vi-menu-badge">TẮT</span>
      </button>
      <button type="button" class="vi-menu-item" data-menu="toggle-chat-mute">
        <span>Dịch riêng chat này</span>
        <span class="vi-menu-badge is-on">ĐANG BẬT</span>
      </button>
      <div class="vi-menu-sep"></div>
      <div class="vi-menu-pronoun">
        <label for="xvi-menu-pronoun">Xưng hô đoạn chat này</label>
        <select class="vi-studio-select" id="xvi-menu-pronoun">
          <option value="auto">Tự động</option>
          <option value="minh_ban">Mình – Bạn</option>
          <option value="anh_em">Anh – Em (Họ là em)</option>
          <option value="em_anh">Em – Anh (Họ là anh)</option>
          <option value="to_cau">Tớ – Cậu</option>
          <option value="toi_ban">Tôi – Bạn</option>
          <option value="bro">Anh em / Bro</option>
        </select>
      </div>
      <div class="vi-menu-sep"></div>
      <button type="button" class="vi-menu-item" data-menu="collapse">Thu gọn thanh công cụ</button>
    `;
    document.body.appendChild(menu);
    dockMenu = menu;

    menu.querySelector('#xvi-menu-pronoun').addEventListener('change', (e) => {
      if (activeChatId === 'feed:home') return;
      chatProfiler.setPronounMode(activeChatId, e.target.value);
      scheduleSaveProfiles(true);
      retranslateChatMessages(activeChatId);
      studio?.syncContext();
    });

    menu.addEventListener('click', async (e) => {
      const btn = e.target.closest('button[data-menu]');
      if (!btn) return;
      const act = btn.dataset.menu;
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
      } else if (act === 'collapse' && floatingBar) {
        floatingBar.classList.toggle('is-collapsed');
        menu.classList.add('is-hidden');
      }
      syncDockMenuUI();
    });

    document.addEventListener('click', (e) => {
      if (!dockMenu || dockMenu.classList.contains('is-hidden')) return;
      if (dockMenu.contains(e.target) || floatingBar?.contains(e.target)) return;
      dockMenu.classList.add('is-hidden');
    });

    return menu;
  }

  function setReactTextareaValue(ta, text) {
    ta.focus();
    const nativeSetter = Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, 'value')?.set;
    if (nativeSetter) {
      nativeSetter.call(ta, text);
    } else {
      ta.value = text;
    }
    ta.dispatchEvent(new Event('input', { bubbles: true }));
    ta.dispatchEvent(new Event('change', { bubbles: true }));
    try {
      ta.selectionStart = text.length;
      ta.selectionEnd = text.length;
    } catch (_) {
      // Ignore selection error
    }
    return true;
  }

  function insertIntoContentEditable(input, text) {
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

  function matchComposerElement(target) {
    if (!target || target.nodeType !== 1) return null;
    const xchatTa = target.closest?.('textarea[data-testid="dm-composer-textarea"]');
    if (xchatTa) {
      return { el: xchatTa, kind: 'dm', text: xchatTa.value || '' };
    }
    const classicDm = target.closest?.('[data-testid="dmComposerTextInput"]');
    if (classicDm) {
      return { el: classicDm, kind: 'dm', text: (classicDm.innerText ?? classicDm.textContent ?? '').replace(/\u00a0/g, ' ') };
    }
    const tweetBox = target.closest?.('[data-testid="tweetTextarea_0"]');
    if (tweetBox) {
      return { el: tweetBox, kind: 'tweet', text: (tweetBox.innerText ?? tweetBox.textContent ?? '').replace(/\u00a0/g, ' ') };
    }
    return null;
  }

  function insertIntoXComposer(text, targetEl) {
    discoverShadowRoots();

    if (targetEl && targetEl.isConnected) {
      if (targetEl.tagName === 'TEXTAREA') {
        return setReactTextareaValue(targetEl, text);
      }
      return insertIntoContentEditable(targetEl, text);
    }

    // Priority 1: XChat React-controlled <textarea> inside Shadow DOM
    for (const host of shadowHosts) {
      if (!host.isConnected || !host.shadowRoot) continue;
      const ta = host.shadowRoot.querySelector('textarea[data-testid="dm-composer-textarea"]');
      if (ta) {
        return setReactTextareaValue(ta, text);
      }
    }

    // Priority 2: Classic X DM or Tweet DraftJS composer in main document
    const draftInput =
      document.querySelector('[data-testid="dmComposerTextInput"]') ||
      document.querySelector('[data-testid="tweetTextarea_0"]');
    if (draftInput) {
      return insertIntoContentEditable(draftInput, text);
    }

    return false;
  }

  async function triggerXSend(targetEl) {
    discoverShadowRoots();
    await new Promise((r) => setTimeout(r, 75));

    if (targetEl && targetEl.closest?.('[data-testid="tweetTextarea_0"]')) {
      return { sent: false, reason: 'public_tweet' };
    }

    // XChat Shadow DOM send
    for (const host of shadowHosts) {
      if (!host.isConnected || !host.shadowRoot) continue;
      const sr = host.shadowRoot;
      const ta = sr.querySelector('textarea[data-testid="dm-composer-textarea"]');
      if (!ta) continue;
      if (targetEl && !sr.contains(targetEl) && targetEl !== ta) continue;

      const sendBtn =
        sr.querySelector('[data-testid="dm-composer-send-button"]:not([disabled])') ||
        sr.querySelector('form[data-testid="dm-composer-form"] button[type="submit"]:not([disabled])') ||
        sr.querySelector('[data-testid="dm-composer-container"] button[aria-label*="Gửi"]:not([disabled]), [data-testid="dm-composer-container"] button[aria-label*="Send"]:not([disabled])');
      if (sendBtn) {
        sendBtn.click();
        return { sent: true };
      }

      const form = sr.querySelector('form[data-testid="dm-composer-form"]');
      if (form && typeof form.requestSubmit === 'function') {
        try {
          form.requestSubmit();
          return { sent: true };
        } catch (_) {
          // Fallback to Enter key
        }
      }

      ta.dispatchEvent(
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

    // Classic DM send button
    const classicBtn = document.querySelector('[data-testid="dmComposerSendButton"]:not([aria-disabled="true"])');
    if (classicBtn) {
      classicBtn.click();
      return { sent: true };
    }

    if (document.querySelector('[data-testid="tweetTextarea_0"]')) {
      return { sent: false, reason: 'public_tweet' };
    }

    return { sent: false, reason: 'no_send_button' };
  }

  studio = Studio.createStudio({
    prefix: 'xvi',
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
    getActiveChat: () => {
      const isHomeFeed = activeChatId === 'feed:home';
      const chatProfile = isHomeFeed ? null : chatProfiler.getProfile(activeChatId);
      const outgoingMeta = isHomeFeed
        ? Detector.getLangMeta('en')
        : chatProfiler.resolveOutgoingLang(activeChatId, 'English');
      return {
        chatId: activeChatId,
        chatTitle: activeChatTitle,
        chatProfile,
        outgoingMeta,
        isHomeFeed,
      };
    },
    getRecentMessages: (chatId) => (recentChatSnippets.get(chatId) || []).slice(-8),
    setPronounMode: (mode) => {
      if (activeChatId === 'feed:home') return;
      chatProfiler.setPronounMode(activeChatId, mode);
      scheduleSaveProfiles(true);
      retranslateChatMessages(activeChatId);
    },
    matchComposerElement,
    setComposerText: insertIntoXComposer,
    triggerSend: triggerXSend,
  });

  function createFloatingBar() {
    if (floatingBar) return;
    const bar = document.createElement('div');
    bar.id = 'xvi-floating-bar';
    bar.innerHTML = `
      <span class="xvi-bar-drag" title="Kéo để di chuyển thanh công cụ">
        <span class="xvi-status-dot"></span>
        <span class="xvi-bar-title">AUTO</span>
      </span>
      <button type="button" class="xvi-bar-btn xvi-bar-item" data-action="toggle-enter-auto" title="Bật để gõ tiếng Việt thẳng trong ô chat rồi bấm Enter tự dịch & gửi">⚡ Việt→Gửi</button>
      <button type="button" class="xvi-bar-btn xvi-bar-compose xvi-bar-item" data-action="outgoing" title="Mở khung soạn tiếng Việt → xem trước bản dịch chuẩn & nghĩa dịch ngược (Ctrl+Shift+Y)">✍️ Soạn &amp; Dịch</button>
      <button type="button" class="xvi-bar-btn xvi-bar-more xvi-bar-item" data-action="menu" title="Tùy chọn nhanh">⋯</button>
    `;
    document.body.appendChild(bar);
    floatingBar = bar;

    chrome.storage.local.get(BAR_POS_STORAGE_KEY, (data) => {
      const pos = data?.[BAR_POS_STORAGE_KEY];
      if (pos && typeof pos.left === 'number' && typeof pos.top === 'number') {
        bar.style.left = `${Math.max(8, Math.min(window.innerWidth - 260, pos.left))}px`;
        bar.style.top = `${Math.max(8, Math.min(window.innerHeight - 44, pos.top))}px`;
        bar.style.right = 'auto';
      }
    });

    const dragHandle = bar.querySelector('.xvi-bar-drag');
    let dragging = false;
    let didDrag = false;
    let startX = 0;
    let startY = 0;
    let origLeft = 0;
    let origTop = 0;

    dragHandle.addEventListener('mousedown', (e) => {
      dragging = true;
      didDrag = false;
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
        didDrag = true;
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
      if (didDrag) {
        const rect = bar.getBoundingClientRect();
        chrome.storage.local.set({ [BAR_POS_STORAGE_KEY]: { left: rect.left, top: rect.top } });
      }
    });

    dragHandle.addEventListener('click', () => {
      if (!didDrag && bar.classList.contains('is-collapsed')) {
        bar.classList.remove('is-collapsed');
      }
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
      } else if (action === 'menu') {
        const menu = ensureDockMenu();
        const willOpen = menu.classList.contains('is-hidden');
        if (willOpen) {
          syncDockMenuUI();
          const rect = bar.getBoundingClientRect();
          menu.style.left = `${Math.max(8, Math.min(window.innerWidth - 240, rect.right - 232))}px`;
          menu.style.top = `${Math.min(window.innerHeight - 220, rect.bottom + 6)}px`;
          menu.classList.remove('is-hidden');
        } else {
          menu.classList.add('is-hidden');
        }
      }
    });

    updateFloatingBarUI();
  }

  function handleNavSwitch() {
    lastKnownPathname = window.location.pathname;
    syncActiveChatIdentity();
    if (settings.enabled) {
      scanDom();
      setTimeout(() => scanDom(), 200);
    }
  }

  function initObservers() {
    const mutObserver = new MutationObserver((mutations) => {
      if (!settings.enabled) return;
      for (const m of mutations) {
        if (!mutationTouchesOnlyExtension(m)) {
          scheduleScan();
          return;
        }
      }
    });

    mutObserver.observe(document.body, {
      childList: true,
      subtree: true,
      characterData: true,
    });

    window.addEventListener('popstate', handleNavSwitch);
    window.addEventListener('hashchange', handleNavSwitch);

    setInterval(() => {
      if (window.location.pathname !== lastKnownPathname) {
        handleNavSwitch();
      } else {
        discoverShadowRoots();
      }
    }, 600);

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

    discoverShadowRoots();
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
