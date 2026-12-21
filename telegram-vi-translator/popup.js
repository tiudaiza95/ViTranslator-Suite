(function () {
  'use strict';

  const DEFAULT_MODEL = 'qwen/qwen3.8-27b';
  const DEFAULT_GEMINI_MODEL = 'gemini-flash-lite-latest';
  const PRESET_MODELS = [
    'qwen/qwen3.8-27b',
    'openai/gpt-oss-120b',
    'openai/gpt-oss-20b',
    'llama-3.3-70b-versatile',
  ];
  const PRESET_GEMINI_MODELS = [
    'gemini-flash-lite-latest',
    'gemini-3.5-flash-lite',
    'gemini-3.5-flash',
    'gemini-3-flash-preview',
    'gemini-flash-latest',
  ];

  const LEGACY_OUTGOING_MAP = {
    English: 'en',
    'Chinese (Simplified)': 'zh-CN',
    'Chinese (Traditional)': 'zh-TW',
    Russian: 'ru',
    Japanese: 'ja',
    Korean: 'ko',
    Indonesian: 'id',
    Thai: 'th',
    Spanish: 'es',
    French: 'fr',
    German: 'de',
    Turkish: 'tr',
  };

  const els = {
    enabled: document.getElementById('enabled'),
    engineStatus: document.getElementById('engineStatus'),
    groqApiKey: document.getElementById('groqApiKey'),
    toggleKeyVis: document.getElementById('toggleKeyVis'),
    testGroqBtn: document.getElementById('testGroqBtn'),
    testResult: document.getElementById('testResult'),
    engine: document.getElementById('engine'),
    tone: document.getElementById('tone'),
    groqModel: document.getElementById('groqModel'),
    customModel: document.getElementById('customModel'),
    geminiApiKey: document.getElementById('geminiApiKey'),
    toggleGeminiKeyVis: document.getElementById('toggleGeminiKeyVis'),
    testGeminiBtn: document.getElementById('testGeminiBtn'),
    geminiTestResult: document.getElementById('geminiTestResult'),
    geminiModel: document.getElementById('geminiModel'),
    customGeminiModel: document.getElementById('customGeminiModel'),
    displayMode: document.getElementById('displayMode'),
    showLangBadge: document.getElementById('showLangBadge'),
    smartPerChatSkipVi: document.getElementById('smartPerChatSkipVi'),
    fallbackToGoogle: document.getElementById('fallbackToGoogle'),
    translateButtons: document.getElementById('translateButtons'),
    translateQuotes: document.getElementById('translateQuotes'),
    translateOwnMessages: document.getElementById('translateOwnMessages'),
    inlineEnterAutoTranslate: document.getElementById('inlineEnterAutoTranslate'),
    studioPinned: document.getElementById('studioPinned'),
    studioLiveTranslate: document.getElementById('studioLiveTranslate'),
    showExplainButton: document.getElementById('showExplainButton'),
    mirrorPartnerStyle: document.getElementById('mirrorPartnerStyle'),
    customGlossary: document.getElementById('customGlossary'),
    outgoingTargetLang: document.getElementById('outgoingTargetLang'),
    outgoingVibe: document.getElementById('outgoingVibe'),
    saveBtn: document.getElementById('saveBtn'),
    clearCacheBtn: document.getElementById('clearCacheBtn'),
    cacheSize: document.getElementById('cacheSize'),
    clearProfilesBtn: document.getElementById('clearProfilesBtn'),
    profileCount: document.getElementById('profileCount'),
    saveToast: document.getElementById('saveToast'),
  };

  function sendMsg(payload) {
    return new Promise((resolve) => {
      chrome.runtime.sendMessage(payload, (resp) => {
        if (chrome.runtime.lastError) {
          resolve({ ok: false, error: chrome.runtime.lastError.message });
          return;
        }
        resolve(resp || { ok: false });
      });
    });
  }

  function updateEngineStatus(effectiveEngine, enabled, hasGroq, hasGemini) {
    if (!enabled) {
      els.engineStatus.textContent = 'Đang tạm dừng dịch';
      return;
    }
    if (hasGroq && hasGemini) {
      els.engineStatus.textContent =
        effectiveEngine === 'gemini'
          ? 'Đang dùng Gemini + Groq · Tự nhận diện từng nhóm'
          : 'Đang dùng Groq + Gemini · Tự nhận diện từng nhóm';
    } else if (effectiveEngine === 'gemini') {
      els.engineStatus.textContent = 'Đang dùng Google Gemini AI · Tự nhận diện nhóm';
    } else if (effectiveEngine === 'groq') {
      els.engineStatus.textContent = 'Đang dùng Groq AI · Tự nhận diện từng nhóm';
    } else if (effectiveEngine === 'google') {
      els.engineStatus.textContent = 'Đang dùng Google Dịch · Tự nhận diện từng nhóm';
    } else {
      els.engineStatus.textContent = 'Chưa có Groq / Gemini Key';
    }
  }

  function setSelectWithCustom(selectEl, customEl, modelId) {
    const existingOpt = Array.from(selectEl.options).find((o) => o.value === modelId);
    if (existingOpt && modelId !== '__custom__') {
      selectEl.value = modelId;
      customEl.classList.add('hidden');
    } else if (modelId) {
      selectEl.value = '__custom__';
      customEl.value = modelId;
      customEl.classList.remove('hidden');
    }
  }

  function getSelectedModel() {
    if (els.groqModel.value === '__custom__') {
      return els.customModel.value.trim() || DEFAULT_MODEL;
    }
    return els.groqModel.value;
  }

  function getSelectedGeminiModel() {
    if (els.geminiModel.value === '__custom__') {
      return els.customGeminiModel.value.trim() || DEFAULT_GEMINI_MODEL;
    }
    return els.geminiModel.value;
  }

  function collectSettings() {
    return {
      enabled: els.enabled.checked,
      groqApiKey: els.groqApiKey.value.trim(),
      geminiApiKey: els.geminiApiKey.value.trim(),
      engine: els.engine.value,
      tone: els.tone.value,
      groqModel: getSelectedModel(),
      geminiModel: getSelectedGeminiModel(),
      displayMode: els.displayMode.value,
      showLangBadge: els.showLangBadge.checked,
      smartPerChatSkipVi: els.smartPerChatSkipVi.checked,
      fallbackToGoogle: els.fallbackToGoogle.checked,
      translateButtons: els.translateButtons.checked,
      translateQuotes: els.translateQuotes.checked,
      translateOwnMessages: els.translateOwnMessages.checked,
      inlineEnterAutoTranslate: els.inlineEnterAutoTranslate.checked,
      studioPinned: els.studioPinned.checked,
      studioLiveTranslate: els.studioLiveTranslate.checked,
      showExplainButton: els.showExplainButton.checked,
      mirrorPartnerStyle: els.mirrorPartnerStyle.checked,
      customGlossary: els.customGlossary.value.trim(),
      outgoingTargetLang: els.outgoingTargetLang.value,
      outgoingVibe: els.outgoingVibe.value,
    };
  }

  function showToast(text) {
    els.saveToast.textContent = text;
    els.saveToast.classList.remove('hidden');
    setTimeout(() => els.saveToast.classList.add('hidden'), 1800);
  }

  async function saveAll(toastText = 'Đã lưu cấu hình!') {
    const resp = await sendMsg({ type: 'SAVE_SETTINGS', settings: collectSettings() });
    if (resp && resp.ok) {
      updateEngineStatus(resp.effectiveEngine, resp.settings.enabled, resp.hasGroq, resp.hasGemini);
      showToast(toastText);
    }
  }

  function populateModelOptions(models, currentModel) {
    const sourceList = Array.isArray(models) && models.length > 0 ? models : PRESET_MODELS;
    const ordered = Array.from(new Set([DEFAULT_MODEL, ...sourceList])).filter((id) =>
      sourceList.includes(id)
    );
    els.groqModel.innerHTML = '';
    for (const id of ordered) {
      const opt = document.createElement('option');
      opt.value = id;
      opt.textContent = id === DEFAULT_MODEL ? `${id} (Mặc định - Chuẩn tiếng Việt)` : id;
      els.groqModel.appendChild(opt);
    }
    const customOpt = document.createElement('option');
    customOpt.value = '__custom__';
    customOpt.textContent = 'Nhập tên model khác...';
    els.groqModel.appendChild(customOpt);
    setSelectWithCustom(els.groqModel, els.customModel, currentModel);
  }

  function populateGeminiModelOptions(models, currentModel) {
    const sourceList = Array.isArray(models) && models.length > 0 ? models : PRESET_GEMINI_MODELS;
    const ordered = Array.from(new Set([...PRESET_GEMINI_MODELS, ...sourceList])).filter((id) =>
      sourceList.includes(id)
    );
    els.geminiModel.innerHTML = '';
    for (const id of ordered) {
      const opt = document.createElement('option');
      opt.value = id;
      opt.textContent =
        id === DEFAULT_GEMINI_MODEL ? `${id} (Mặc định - Nhanh & Thông minh)` : id;
      els.geminiModel.appendChild(opt);
    }
    const customOpt = document.createElement('option');
    customOpt.value = '__custom__';
    customOpt.textContent = 'Nhập tên model Gemini khác...';
    els.geminiModel.appendChild(customOpt);
    setSelectWithCustom(els.geminiModel, els.customGeminiModel, currentModel);
  }

  async function init() {
    const [resp, profResp] = await Promise.all([
      sendMsg({ type: 'GET_SETTINGS' }),
      sendMsg({ type: 'GET_CHAT_PROFILES_STATS' }),
    ]);

    if (resp && resp.ok && resp.settings) {
      const s = resp.settings;
      els.enabled.checked = Boolean(s.enabled);
      els.groqApiKey.value = s.groqApiKey || '';
      els.geminiApiKey.value = s.geminiApiKey || '';
      els.engine.value = s.engine || 'auto';
      els.tone.value = s.tone || 'auto';
      setSelectWithCustom(els.groqModel, els.customModel, s.groqModel || DEFAULT_MODEL);
      setSelectWithCustom(els.geminiModel, els.customGeminiModel, s.geminiModel || DEFAULT_GEMINI_MODEL);
      els.displayMode.value = s.displayMode || 'replace';
      els.showLangBadge.checked = s.showLangBadge !== false;
      els.smartPerChatSkipVi.checked = s.smartPerChatSkipVi !== false;
      els.fallbackToGoogle.checked = s.fallbackToGoogle !== false;
      els.translateButtons.checked = s.translateButtons !== false;
      els.translateQuotes.checked = s.translateQuotes !== false;
      els.translateOwnMessages.checked = s.translateOwnMessages !== false;
      els.inlineEnterAutoTranslate.checked = s.inlineEnterAutoTranslate === true;
      els.studioPinned.checked = s.studioPinned !== false;
      els.studioLiveTranslate.checked = s.studioLiveTranslate === true;
      els.showExplainButton.checked = s.showExplainButton !== false;
      els.mirrorPartnerStyle.checked = s.mirrorPartnerStyle !== false;
      els.customGlossary.value = s.customGlossary || '';
      els.outgoingVibe.value = s.outgoingVibe || 'casual';

      const rawOut = s.outgoingTargetLang || 'auto';
      const mappedOut = LEGACY_OUTGOING_MAP[rawOut] || rawOut;
      if (els.outgoingTargetLang.querySelector(`option[value="${mappedOut}"]`)) {
        els.outgoingTargetLang.value = mappedOut;
      } else {
        els.outgoingTargetLang.value = 'auto';
      }

      els.cacheSize.textContent = String(resp.cacheSize || 0);
      updateEngineStatus(resp.effectiveEngine, s.enabled, resp.hasGroq, resp.hasGemini);
    }

    if (profResp && profResp.ok) {
      els.profileCount.textContent = String(profResp.count || 0);
    }

    els.toggleKeyVis.addEventListener('click', () => {
      els.groqApiKey.type = els.groqApiKey.type === 'password' ? 'text' : 'password';
    });

    els.toggleGeminiKeyVis.addEventListener('click', () => {
      els.geminiApiKey.type = els.geminiApiKey.type === 'password' ? 'text' : 'password';
    });

    els.groqModel.addEventListener('change', () => {
      if (els.groqModel.value === '__custom__') {
        els.customModel.classList.remove('hidden');
        els.customModel.focus();
      } else {
        els.customModel.classList.add('hidden');
      }
    });

    els.geminiModel.addEventListener('change', () => {
      if (els.geminiModel.value === '__custom__') {
        els.customGeminiModel.classList.remove('hidden');
        els.customGeminiModel.focus();
      } else {
        els.customGeminiModel.classList.add('hidden');
      }
    });

    els.enabled.addEventListener('change', () => saveAll(els.enabled.checked ? 'Đã bật dịch!' : 'Đã tạm dừng dịch'));
    els.saveBtn.addEventListener('click', () => saveAll('Đã lưu & áp dụng ngay!'));

    els.testGroqBtn.addEventListener('click', async () => {
      const key = els.groqApiKey.value.trim();
      els.testResult.className = 'status-msg';
      els.testResult.textContent = 'Đang kiểm tra...';
      els.testGroqBtn.disabled = true;

      const res = await sendMsg({ type: 'TEST_GROQ_KEY', groqApiKey: key });
      els.testGroqBtn.disabled = false;

      if (res && res.ok) {
        els.testResult.className = 'status-msg ok';
        const kc = res.keyCount > 1 ? ` · ${res.keyCount} key` : '';
        els.testResult.textContent = `OK! (${res.models.length} model${kc})`;
        populateModelOptions(res.models, getSelectedModel());
        await saveAll('Key Groq hợp lệ & đã lưu!');
      } else {
        els.testResult.className = 'status-msg err';
        els.testResult.textContent = res?.error || 'Key không hợp lệ';
      }
    });

    els.testGeminiBtn.addEventListener('click', async () => {
      const key = els.geminiApiKey.value.trim();
      els.geminiTestResult.className = 'status-msg';
      els.geminiTestResult.textContent = 'Đang kiểm tra...';
      els.testGeminiBtn.disabled = true;

      const res = await sendMsg({ type: 'TEST_GEMINI_KEY', geminiApiKey: key });
      els.testGeminiBtn.disabled = false;

      if (res && res.ok) {
        els.geminiTestResult.className = 'status-msg ok';
        const kc = res.keyCount > 1 ? ` · ${res.keyCount} key` : '';
        els.geminiTestResult.textContent = `OK! (${res.models.length} model${kc})`;
        populateGeminiModelOptions(res.models, getSelectedGeminiModel());
        await saveAll('Key Gemini hợp lệ & đã lưu!');
      } else {
        els.geminiTestResult.className = 'status-msg err';
        els.geminiTestResult.textContent = res?.error || 'Key Gemini không hợp lệ';
      }
    });

    els.clearCacheBtn.addEventListener('click', async () => {
      await sendMsg({ type: 'CLEAR_CACHE' });
      els.cacheSize.textContent = '0';
      showToast('Đã xóa bộ nhớ đệm!');
    });

    els.clearProfilesBtn.addEventListener('click', async () => {
      await sendMsg({ type: 'CLEAR_CHAT_PROFILES' });
      els.profileCount.textContent = '0';
      showToast('Đã đặt lại trí nhớ ngôn ngữ nhóm!');
    });
  }

  document.addEventListener('DOMContentLoaded', init);
})();
